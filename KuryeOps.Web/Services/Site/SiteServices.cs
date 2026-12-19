using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Billing;
using Microsoft.EntityFrameworkCore;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services.Site;

/// <summary>Takip kutusu: sipariş no (KO-), sevkiyat referansı ya da kargo takip no (KG-) → takip token'ı.</summary>
public interface ITrackingLookup
{
    Task<string?> FindTokenAsync(string? number, CancellationToken ct = default);
}

public sealed class TrackingLookup(KuryeOpsDbContext db) : ITrackingLookup
{
    public const int MaxLength = 40;

    public async Task<string?> FindTokenAsync(string? number, CancellationToken ct = default)
    {
        var n = number?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(n) || n.Length > MaxLength) return null;
        return await db.Orders.AsNoTracking().Where(o => o.OrderNo == n).Select(o => o.TrackingToken).FirstOrDefaultAsync(ct)
            ?? await db.Shipments.AsNoTracking().Where(s => s.ReferenceNo == n).Select(s => s.TrackingToken).FirstOrDefaultAsync(ct)
            ?? await db.CargoShipments.AsNoTracking().Where(c => c.TrackingNo == n).Select(c => c.TrackingToken).FirstOrDefaultAsync(ct)
            // Yemek siparişi (YM-…): bağlı kurye siparişinin takip sayfası. Geçmiş seed siparişlerinin bağlı siparişi yoktur.
            ?? (n.StartsWith("YM-", StringComparison.Ordinal)
                ? await db.FoodOrders.AsNoTracking().Where(f => f.TrackingNo == n && f.Order != null).Select(f => f.Order!.TrackingToken).FirstOrDefaultAsync(ct)
                : null);
    }
}

/// <summary>Paket tablosundaki ✓/– değerleri: mod ve webhook satırları kodla aynı (Plans.FeaturesJson); diğer satırlar satış metni.</summary>
public sealed record PlanTable(IReadOnlyList<SiteContent.PlanColumn> Columns, IReadOnlyList<(SiteContent.PlanRow Row, string[] Cells)> Rows);

public static class PlanTableBuilder
{
    public static readonly string[] PlanOrder = ["starter", "growth", "scale"];

    public static PlanTable Build(SiteContent text, IReadOnlyList<PlanInfo> plans)
    {
        var rows = text.Rows.Select(r =>
        {
            string[] cells = [r.A, r.B, r.C];
            if (r.Feature is { } f)
                cells = PlanOrder.Select((code, i) =>
                {
                    if (f == "mode_courier") return "✓";
                    var plan = plans.FirstOrDefault(p => p.Code == code);
                    return plan is null ? cells[i] : plan.Features.GetValueOrDefault(f) ? "✓" : "–";
                }).ToArray();
            return (r, cells);
        }).ToList();
        return new PlanTable(text.Plcols, rows);
    }
}

public sealed record QuoteInput
{
    public string? FullName { get; init; }
    public string? Company { get; init; }
    public string? Email { get; init; }
    public string? Phone { get; init; }
    public List<string> Modes { get; init; } = [];
    public string? MonthlyVolume { get; init; }
    public string? Message { get; init; }
    /// <summary>Seçilen paket: starter | growth | scale | undecided (geçersiz değer "undecided" sayılır).</summary>
    public string? Plan { get; init; }
    /// <summary>Formun bulunduğu sayfa ("paketler" ise hata durumunda /paketler yeniden gösterilir).</summary>
    public string? Source { get; init; }
    /// <summary>Bal küpü: insanlar görmez (gizli alan); doluysa bot sayılır.</summary>
    public string? Website { get; init; }
}

public interface IQuoteService
{
    /// <summary>Doğrulama hataları (alan → mesaj); boşsa kaydedilir.</summary>
    Task<IReadOnlyDictionary<string, string>> CreateAsync(QuoteInput input, string lang, CancellationToken ct = default);
    Task<IReadOnlyList<QuoteRequest>> ListAsync(CancellationToken ct = default);
    Task<bool> SetStatusAsync(int id, string status, CancellationToken ct = default);
}

public sealed class QuoteService(KuryeOpsDbContext db, ISiteText texts, TimeProvider clock, Notifications.IUserDirectory users) : IQuoteService
{
    public static readonly string[] Statuses = ["New", "Contacted", "Closed"];
    public static readonly string[] PlanCodes = ["starter", "growth", "scale", "undecided"];

    /// <summary>Aynı e-posta + firma + mesaj bu süre içinde yeniden gelirse ikinci kayıt açılmaz (çift tık).</summary>
    public static readonly TimeSpan DuplicateWindow = TimeSpan.FromSeconds(60);

    public static string NormalizePlan(string? plan) => plan?.Trim().ToLowerInvariant() is { } p && PlanCodes.Contains(p) ? p : "undecided";

    public static string PlanLabel(string? code) => code switch
    {
        "starter" => "Starter", "growth" => "Growth", "scale" => "Scale", "undecided" => "Henüz karar vermedi", _ => "—"
    };

    public static string StatusLabel(string s) => s switch { "New" => "Yeni", "Contacted" => "İletişime geçildi", "Closed" => "Kapandı", _ => s };

    public async Task<IReadOnlyDictionary<string, string>> CreateAsync(QuoteInput input, string lang, CancellationToken ct = default)
    {
        var t = texts.For(lang);
        var errors = new Dictionary<string, string>();
        string? Clean(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
        void Check(string field, string? value, int max, bool required)
        {
            if (value is null) { if (required) errors[field] = t.Required; }
            else if (value.Length > max) errors[field] = t.TooLong;
        }
        var name = Clean(input.FullName); var company = Clean(input.Company); var email = Clean(input.Email);
        var phone = Clean(input.Phone); var volume = Clean(input.MonthlyVolume); var message = Clean(input.Message);
        Check(nameof(input.FullName), name, 120, true);
        Check(nameof(input.Company), company, 160, true);
        Check(nameof(input.Email), email, 256, true);
        if (email is not null && !errors.ContainsKey(nameof(input.Email)) && !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email))
            errors[nameof(input.Email)] = t.InvalidEmail;
        Check(nameof(input.Phone), phone, 40, false);
        Check(nameof(input.MonthlyVolume), volume, 60, false);
        Check(nameof(input.Message), message, 2000, false);
        if (errors.Count > 0) return errors;

        var now = clock.GetUtcNow().UtcDateTime;
        var since = now - DuplicateWindow;
        // Çift tık / yeniden gönderim: aynı içerik az önce kaydedildiyse yeni satır yok, kullanıcıya yine başarı.
        if (await db.QuoteRequests.AnyAsync(q => q.Email == email && q.Company == company && q.Message == message && q.CreatedAt >= since, ct))
            return errors;

        var modes = input.Modes.Where(m => SiteLanguage.ModeCodes.Contains(m)).Distinct().ToList();
        var plan = NormalizePlan(input.Plan);
        db.QuoteRequests.Add(new QuoteRequest
        {
            FullName = name!, Company = company!, Email = email!, Phone = phone, MonthlyVolume = volume, Message = message,
            Modes = modes.Count == 0 ? null : string.Join(',', modes), Language = SiteLanguage.Normalize(lang), Status = "New",
            PlanCode = plan, CreatedAt = now
        });
        // Yöneticilere panel içi bildirim (Bildirimler ekranı); e-posta gönderilmez.
        foreach (var admin in await users.UserIdsInRoleAsync(Constants.Roles.Admin, ct))
            db.Notifications.Add(new Notification
            {
                UserId = admin, Title = "Yeni teklif talebi", Body = $"{company} ({PlanLabel(plan)}): {name}, {email}",
                Channel = "InApp", Recipient = admin, DeliveryStatus = "Sent", IsRead = false, CreatedAt = TrTime.Now(clock)
            });
        await db.SaveChangesAsync(ct);
        return errors;
    }

    public async Task<IReadOnlyList<QuoteRequest>> ListAsync(CancellationToken ct = default) =>
        await db.QuoteRequests.AsNoTracking().OrderByDescending(q => q.CreatedAt).Take(500).ToListAsync(ct);

    public async Task<bool> SetStatusAsync(int id, string status, CancellationToken ct = default)
    {
        if (!Statuses.Contains(status)) return false;
        var q = await db.QuoteRequests.FirstOrDefaultAsync(x => x.QuoteRequestId == id, ct);
        if (q is null) return false;
        q.Status = status;
        await db.SaveChangesAsync(ct);
        return true;
    }
}
