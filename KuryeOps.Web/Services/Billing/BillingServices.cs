using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading.RateLimiting;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace KuryeOps.Web.Services.Billing;

public sealed class PlanService(KuryeOpsDbContext db, IMemoryCache cache) : IPlanService
{
    private static string Key(int merchantId) => "plan:" + merchantId;

    public async Task<PlanInfo?> GetPlanAsync(int merchantId, CancellationToken ct = default)
    {
        if (cache.TryGetValue(Key(merchantId), out PlanInfo? cached)) return cached;
        var plan = await db.Subscriptions.AsNoTracking()
            .Where(s => s.MerchantId == merchantId && s.Status == "Active")
            .OrderByDescending(s => s.SubscriptionId)
            .Select(s => s.Plan).FirstOrDefaultAsync(ct);
        var info = plan is null ? null : ToInfo(plan);
        cache.Set(Key(merchantId), info, TimeSpan.FromMinutes(1));
        return info;
    }

    public async Task<IReadOnlyList<PlanInfo>> AllAsync(CancellationToken ct = default) =>
        (await db.Plans.AsNoTracking().Where(p => p.IsActive).OrderBy(p => p.MonthlyPriceUsd).ToListAsync(ct)).Select(ToInfo).ToList();

    public void Invalidate(int merchantId) => cache.Remove(Key(merchantId));

    public static PlanInfo ToInfo(Plan p) => new(p.PlanId, p.Code, p.PlanName, p.MonthlyPriceUsd, p.MonthlyOrderQuota, p.RequestsPerMinute,
        p.OverageUsdPerOrder, ParseFeatures(p.FeaturesJson));

    /// <summary>Bozuk ya da eksik JSON güvenli tarafta kalır: bilinmeyen özellik kapalı sayılır.</summary>
    public static IReadOnlyDictionary<string, bool> ParseFeatures(string? json)
    {
        try
        {
            var raw = JsonSerializer.Deserialize<Dictionary<string, bool>>(json ?? "{}") ?? [];
            return Features.All.Where(f => f != Features.AiAssistant).ToDictionary(f => f, f => raw.GetValueOrDefault(f));
        }
        catch (JsonException)
        {
            return Features.All.Where(f => f != Features.AiAssistant).ToDictionary(f => f, _ => false);
        }
    }
}

/// <summary>
/// Özellik kapısı yalnızca mağaza tarafında (API anahtarı, MerchantStaff, mağazaya ait ayarlar) kullanılır;
/// platform işletmecisi (Admin, Dispatcher) kendi ekranlarında kapıdan muaftır.
/// </summary>
public sealed class FeatureGate(KuryeOpsDbContext db, IPlanService plans) : IFeatureGate
{
    public async Task<bool> IsEnabledAsync(int merchantId, string featureCode, CancellationToken ct = default)
    {
        if (featureCode == Features.AiAssistant)
            return await db.MerchantAddOns.AsNoTracking().AnyAsync(a => a.MerchantId == merchantId && a.AddOnCode == AddOnCatalog.AiAssistant && a.IsEnabled, ct);
        return await plans.GetPlanAsync(merchantId, ct) is { } plan && plan.Features.GetValueOrDefault(featureCode);
    }

    public static string UpgradeMessage(string featureCode) => featureCode switch
    {
        Features.PriorityAssignment => "Bu özellik Scale paketinde kullanılabilir.",
        Features.ModeRail => "Demiryolu taşımacılığı Scale paketinde kullanılabilir.",
        Features.ModeSea => "Deniz yükü Growth paketinden itibaren kullanılabilir.",
        Features.ModeAir => "Hava kargo Growth paketinden itibaren kullanılabilir.",
        Features.ModeCargo => "Kargo modülü Growth paketinden itibaren kullanılabilir.",
        Features.AiAssistant => $"Yapay zeka asistanı ek pakettir (+${AddOnCatalog.AiAssistantMonthlyUsd:0}/ay).",
        _ => "Bu özellik Growth paketinden itibaren kullanılabilir."
    };
}

/// <summary>
/// Aylık kullanım sayacı (UsageCounters, mağaza + ayın 1'i). Aynı anda iki ilk istek satırı birlikte açmaya çalışırsa
/// tekil indeks ikincisini reddeder; o istek satırı yeniden okuyup artırır.
/// </summary>
public sealed class QuotaService(KuryeOpsDbContext db, IPlanService plans, TimeProvider clock) : IQuotaService
{
    public static DateOnly PeriodOf(DateTime at) => new(at.Year, at.Month, 1);

    public async Task<QuotaDecision> CountOrderAsync(int merchantId, CancellationToken ct = default)
    {
        var limit = (await plans.GetPlanAsync(merchantId, ct))?.MonthlyOrderQuota ?? int.MaxValue;
        var counter = await IncrementAsync(merchantId, c =>
        {
            c.OrderCount++;
            if (c.OrderCount > limit) c.OverageOrders++;
        }, ct);
        return new QuotaDecision(true, counter.OrderCount > limit, counter.OrderCount, limit);
    }

    public Task CountApiCallAsync(int merchantId, CancellationToken ct = default) => IncrementAsync(merchantId, c => c.ApiCalls++, ct);

    public Task CountAiCallAsync(int merchantId, CancellationToken ct = default) => IncrementAsync(merchantId, c => c.AiCalls++, ct);

    private async Task<UsageCounter> IncrementAsync(int merchantId, Action<UsageCounter> change, CancellationToken ct)
    {
        var period = PeriodOf(clock.GetLocalNow().DateTime);
        for (var attempt = 0; ; attempt++)
        {
            var counter = await db.UsageCounters.FirstOrDefaultAsync(c => c.MerchantId == merchantId && c.PeriodStart == period, ct);
            if (counter is null)
            {
                counter = new UsageCounter { MerchantId = merchantId, PeriodStart = period };
                db.UsageCounters.Add(counter);
            }
            change(counter);
            try
            {
                await db.SaveChangesAsync(ct);
                return counter;
            }
            catch (DbUpdateException) when (attempt == 0)
            {
                db.Entry(counter).State = EntityState.Detached;
            }
        }
    }
}

public sealed class BillingService(KuryeOpsDbContext db, IPlanService plans, TimeProvider clock) : IBillingService
{
    public async Task<int> GenerateMonthlyInvoiceAsync(int merchantId, DateOnly periodStart, CancellationToken ct = default)
    {
        var period = new DateOnly(periodStart.Year, periodStart.Month, 1);
        var existing = await db.Invoices.Where(i => i.MerchantId == merchantId && i.PeriodStart == period).Select(i => (int?)i.InvoiceId).FirstOrDefaultAsync(ct);
        if (existing is int id) return id;

        var plan = await plans.GetPlanAsync(merchantId, ct) ?? throw new InvalidOperationException("Mağazanın aktif aboneliği yok.");
        var overage = await db.UsageCounters.Where(c => c.MerchantId == merchantId && c.PeriodStart == period).Select(c => c.OverageOrders).FirstOrDefaultAsync(ct);
        var ai = await db.MerchantAddOns.AnyAsync(a => a.MerchantId == merchantId && a.AddOnCode == AddOnCatalog.AiAssistant && a.IsEnabled, ct);

        var subtotal = plan.MonthlyPriceUsd + overage * plan.OverageUsdPerOrder + (ai ? AddOnCatalog.AiAssistantMonthlyUsd : 0m);
        var invoice = new Invoice
        {
            MerchantId = merchantId, PeriodStart = period, Currency = "USD",
            InvoiceNo = $"ABN-{period:yyyyMM}-{merchantId:000}",
            IssueDate = DateOnly.FromDateTime(clock.GetLocalNow().DateTime),
            // Yurt dışı hizmet ihracatı varsayımıyla vergi 0; gerçek faturalamada muhasebe kuralına bağlanır.
            Subtotal = Math.Round(subtotal, 2), TaxAmount = 0, Total = Math.Round(subtotal, 2)
        };
        db.Invoices.Add(invoice);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Aynı anda iki tıklama: tekil indeks (mağaza, dönem) ikincisini reddeder; var olan fatura döner.
            db.Entry(invoice).State = EntityState.Detached;
            return await db.Invoices.Where(i => i.MerchantId == merchantId && i.PeriodStart == period).Select(i => i.InvoiceId).FirstAsync(ct);
        }
        return invoice.InvoiceId;
    }
}

/// <summary>
/// Mağaza API'sinin paket bazlı dakikalık sınırı. Bölüm anahtarı (mağaza, paket rpm): paket değişince yeni sınır hemen geçerli olur.
/// Singleton; API anahtarı kimliği yetkilendirmede çözüldüğü için ASP.NET hız sınırlayıcısı yerine eylem filtresinden çağrılır.
/// </summary>
public sealed class MerchantRateLimiter : IDisposable
{
    private readonly PartitionedRateLimiter<(int Merchant, int Rpm)> limiter = PartitionedRateLimiter.Create<(int Merchant, int Rpm), (int, int)>(key =>
        RateLimitPartition.GetFixedWindowLimiter(key, k => new FixedWindowRateLimiterOptions
        {
            PermitLimit = k.Item2,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));

    public bool TryAcquire(int merchantId, int requestsPerMinute)
    {
        using var lease = limiter.AttemptAcquire((merchantId, Math.Max(1, requestsPerMinute)));
        return lease.IsAcquired;
    }

    public void Dispose() => limiter.Dispose();
}
