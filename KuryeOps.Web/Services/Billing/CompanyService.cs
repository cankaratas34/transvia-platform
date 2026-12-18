using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Admin;
using Microsoft.EntityFrameworkCore;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services.Billing;

public sealed record CompanyRow(int MerchantId, string Name, bool IsActive, string? PlanCode, string? PlanName, decimal PlanPriceUsd,
    int Orders, int Quota, int Overage, int ApiCalls, int AiCalls, bool AiEnabled, int ActiveKeys, string? InvoiceNo, decimal EstimatedUsd)
{
    /// <summary>Kota doluluğu (çubuk için, 0-100).</summary>
    public int QuotaPercent => Quota <= 0 ? 0 : (int)Math.Min(100, Math.Round(100.0 * Orders / Quota));
}

/// <summary>Admin "Firmalar" ekranı: paket değişikliği, yapay zeka ek paketi, bu ayki kullanım. Her değişiklik denetime yazılır.</summary>
public sealed class CompanyService(KuryeOpsDbContext db, IPlanService plans, IAuditService audit, TimeProvider clock)
{
    private DateTime Now => TrTime.Now(clock);

    public async Task<IReadOnlyList<CompanyRow>> ListAsync(CancellationToken ct)
    {
        var period = QuotaService.PeriodOf(Now);
        var rows = await db.Merchants.AsNoTracking().OrderBy(m => m.MerchantName)
            .Select(m => new
            {
                m.MerchantId, m.MerchantName, m.IsActive,
                Plan = m.Subscriptions.Where(s => s.Status == "Active").OrderByDescending(s => s.SubscriptionId).Select(s => s.Plan).FirstOrDefault(),
                Usage = m.UsageCounters.FirstOrDefault(u => u.PeriodStart == period),
                Ai = m.MerchantAddOns.Any(a => a.AddOnCode == AddOnCatalog.AiAssistant && a.IsEnabled),
                Keys = m.ApiKeys.Count(k => k.IsActive),
                Invoice = m.Invoices.Where(i => i.PeriodStart == period).Select(i => i.InvoiceNo).FirstOrDefault()
            }).ToListAsync(ct);

        return rows.Select(r =>
        {
            var overage = r.Usage?.OverageOrders ?? 0;
            var estimate = r.Plan is null ? 0m : r.Plan.MonthlyPriceUsd + overage * r.Plan.OverageUsdPerOrder + (r.Ai ? AddOnCatalog.AiAssistantMonthlyUsd : 0m);
            return new CompanyRow(r.MerchantId, r.MerchantName, r.IsActive, r.Plan?.Code, r.Plan?.PlanName, r.Plan?.MonthlyPriceUsd ?? 0,
                r.Usage?.OrderCount ?? 0, r.Plan?.MonthlyOrderQuota ?? 0, overage, r.Usage?.ApiCalls ?? 0, r.Usage?.AiCalls ?? 0,
                r.Ai, r.Keys, r.Invoice, estimate);
        }).ToList();
    }

    /// <summary>Paket değiştirir: eski abonelik "Cancelled", yeni "Active". Hata metni ya da null (başarılı).</summary>
    public async Task<string?> ChangePlanAsync(int merchantId, string planCode, string userId, CancellationToken ct)
    {
        var plan = await db.Plans.FirstOrDefaultAsync(p => p.Code == planCode && p.IsActive, ct);
        if (plan is null) return "Paket bulunamadı.";
        if (!await db.Merchants.AnyAsync(m => m.MerchantId == merchantId, ct)) return "Mağaza bulunamadı.";

        var current = await db.Subscriptions.Include(s => s.Plan).Where(s => s.MerchantId == merchantId && s.Status == "Active").ToListAsync(ct);
        if (current.Any(s => s.PlanId == plan.PlanId)) return "Bu mağaza zaten bu pakette.";

        foreach (var s in current) s.Status = "Cancelled";
        // Önce eskisi kapatılır: veritabanındaki "mağaza başına tek aktif abonelik" indeksi aynı anda iki aktif satıra izin vermez.
        await db.SaveChangesAsync(ct);
        db.Subscriptions.Add(new Subscription { MerchantId = merchantId, PlanId = plan.PlanId, StartedAt = Now, Status = "Active" });
        await db.SaveChangesAsync(ct);
        plans.Invalidate(merchantId);

        var from = current.FirstOrDefault()?.Plan.PlanName ?? "Paketsiz";
        await audit.LogAsync(userId, "Güncelle", "Subscription", merchantId.ToString(), $"Paket: {from} → {plan.PlanName}", ct);
        return null;
    }

    /// <summary>Yapay zeka ek paketini açar/kapatır; yeni durum, mağaza yoksa null.</summary>
    public async Task<bool?> ToggleAiAsync(int merchantId, string userId, CancellationToken ct)
    {
        if (!await db.Merchants.AnyAsync(m => m.MerchantId == merchantId, ct)) return null;
        var addOn = await db.MerchantAddOns.FirstOrDefaultAsync(a => a.MerchantId == merchantId && a.AddOnCode == AddOnCatalog.AiAssistant, ct);
        if (addOn is null)
        {
            addOn = new MerchantAddOn { MerchantId = merchantId, AddOnCode = AddOnCatalog.AiAssistant };
            db.MerchantAddOns.Add(addOn);
        }
        addOn.IsEnabled = !addOn.IsEnabled;
        addOn.ChangedBy = userId;
        addOn.ChangedAt = Now;
        await db.SaveChangesAsync(ct);
        await audit.LogAsync(userId, "Güncelle", "MerchantAddOn", merchantId.ToString(),
            $"Yapay zeka asistanı ek paketi {(addOn.IsEnabled ? "açıldı" : "kapatıldı")}", ct);
        return addOn.IsEnabled;
    }
}
