using KuryeOps.Web.Services.Site;

namespace KuryeOps.Web.Models.ViewModels;

/// <summary>Açılış sitesi: metinler, paket tablosu, takip kutusu ve teklif formu durumu.</summary>
public sealed class LandingViewModel
{
    public required SiteContent Text { get; init; }
    public required PlanTable Plans { get; init; }
    public IReadOnlyList<string> HeroClips { get; init; } = [];
    public string? TrackingNo { get; init; }
    public bool TrackingNotFound { get; init; }
    public QuoteInput Quote { get; init; } = new();
    public IReadOnlyDictionary<string, string> QuoteErrors { get; init; } = new Dictionary<string, string>();
    public string? AccountUrl { get; init; }
}

/// <summary>Teklif formu kısmi görünümü: metinler, girilen değerler, alan hataları.</summary>
public sealed record QuoteFormModel(SiteContent Text, QuoteInput Input, IReadOnlyDictionary<string, string> Errors);

/// <summary>Ayrı herkese açık sayfalar (/hizmetler, /gonderi-takibi, /paketler, /destek).</summary>
public sealed class SitePageViewModel
{
    public required SiteContent Site { get; init; }
    public required PagesContent Pages { get; init; }
    public required string Clip { get; init; }
    public string? Mode { get; init; }
    public PlanTable? Plans { get; init; }
    public QuoteInput Quote { get; init; } = new();
    public IReadOnlyDictionary<string, string> QuoteErrors { get; init; } = new Dictionary<string, string>();
}

/// <summary>Teslimatı yeniden planla adımları: number → verify → form → done.</summary>
public sealed record RescheduleViewModel
{
    public required SiteContent Site { get; init; }
    public required PagesContent Pages { get; init; }
    public required string Clip { get; init; }
    public required string Step { get; init; }
    public required DateOnly Today { get; init; }
    public string? Number { get; init; }
    public string? Error { get; init; }
    public DateOnly? Date { get; init; }
    public string? Window { get; init; }
    public string? Reason { get; init; }
    public string? Note { get; init; }
    public string? TrackingToken { get; init; }
}

public sealed class AccountPageViewModel
{
    public required KuryeOps.Web.Services.Account.AccountProfile Profile { get; init; }
    public required string PanelUrl { get; init; }
    public required IReadOnlyList<(string Mode, string Label, string Url)> Modes { get; init; }
    public KuryeOps.Web.Models.Entities.Merchant? Company { get; init; }
    public KuryeOps.Web.Services.Billing.PlanInfo? Plan { get; init; }
    public IReadOnlyList<KuryeOps.Web.Models.Entities.ApiKey> ApiKeys { get; init; } = [];
    public string? KeysUrl { get; init; }
    public IReadOnlyDictionary<string, string> Errors { get; init; } = new Dictionary<string, string>();
    public string? Flash { get; init; }
}
