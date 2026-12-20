using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace KuryeOps.Web.Services.Site;

/// <summary>
/// Açılış sitesinin metinleri (docs/site-icerik.md'den birebir; Resources/Site/site.{tr|en}.json, gömülü kaynak).
/// "x_" ile başlayanlar site-icerik.md'de olmayan, yalnızca işlev için gereken kısa metinlerdir (bulunamadı, teşekkür, doğrulama).
/// </summary>
public sealed class SiteContent
{
    /// <summary>Bağlantı: metin, adres; B = yeni sekmede aç (üst menüdeki ayrı sayfalar, "Destek al").</summary>
    public sealed record Link(string T, string H, bool B = false);
    /// <summary>Hızlı bulma kartı; Tab doluysa panel önizlemesinde o sekmeyi seçer (kurye, kargo, deniz, hava, demiryolu).</summary>
    public sealed record Tile(string T, string L, string H, string? Tab = null);
    public sealed record Service(string Id, string T, string P);
    public sealed record PlanColumn(string N, string S, string B);
    public sealed record PlanRow(string N, string A, string B, string C, string Tip, string? Feature = null)
    {
        public bool IsGroup => Tip.Length == 0;
    }
    public sealed record QuoteLabels(string N, string C, string E, string P, string M, string V, string X, string S, string K);
    public sealed record Qa(string Q, string A);
    public sealed record Contact(string T, string V, string H);
    public sealed record FooterColumn(string T, IReadOnlyList<Link> L);

    public string Lang { get; init; } = "tr";
    public string Announce { get; init; } = "";
    public string Hotline { get; init; } = "";
    public string Notices { get; init; } = "";
    public string About { get; init; } = "";
    public IReadOnlyList<Link> Nav { get; init; } = [];
    public string Signin { get; init; } = "";
    public string H0 { get; init; } = "";
    public string S0 { get; init; } = "";
    public string H1 { get; init; } = "";
    public string Sub { get; init; } = "";
    public string Ph { get; init; } = "";
    public string Track { get; init; } = "";
    public IReadOnlyList<Link> Hl { get; init; } = [];
    public string C1t { get; init; } = "";
    public string C1p { get; init; } = "";
    public string C1b { get; init; } = "";
    public string C2t { get; init; } = "";
    public string C2p { get; init; } = "";
    public string C2b { get; init; } = "";
    public string Qh { get; init; } = "";
    public IReadOnlyList<Tile> Tiles { get; init; } = [];
    public string Sh { get; init; } = "";
    public IReadOnlyList<Service> Svc { get; init; } = [];
    public string Ph2 { get; init; } = "";
    public string Pp { get; init; } = "";
    public IReadOnlyList<string> Pl { get; init; } = [];
    public string Pb { get; init; } = "";
    public string Cap { get; init; } = "";
    public IReadOnlyList<string> Tabs { get; init; } = [];
    public string Plh { get; init; } = "";
    public string Pls { get; init; } = "";
    public IReadOnlyList<PlanColumn> Plcols { get; init; } = [];
    public IReadOnlyList<PlanRow> Rows { get; init; } = [];
    public string Plb { get; init; } = "";
    public string Qth { get; init; } = "";
    public string Qtp { get; init; } = "";
    public QuoteLabels F { get; init; } = new("", "", "", "", "", "", "", "", "");
    public IReadOnlyList<string> Modes { get; init; } = [];
    public string Dh { get; init; } = "";
    public IReadOnlyList<Qa> Faq { get; init; } = [];
    public IReadOnlyList<Contact> Ct { get; init; } = [];
    public string Abh { get; init; } = "";
    public string Abp { get; init; } = "";
    public string Lh { get; init; } = "";
    public IReadOnlyList<Qa> Legal { get; init; } = [];
    public IReadOnlyList<FooterColumn> Fc { get; init; } = [];
    public string Copy { get; init; } = "";

    [JsonPropertyName("x_notfound")] public string NotFound { get; init; } = "";
    [JsonPropertyName("x_account")] public string Account { get; init; } = "";
    [JsonPropertyName("x_thanks_h")] public string ThanksTitle { get; init; } = "";
    [JsonPropertyName("x_thanks_p")] public string ThanksText { get; init; } = "";
    [JsonPropertyName("x_home")] public string BackHome { get; init; } = "";
    [JsonPropertyName("x_required")] public string Required { get; init; } = "";
    [JsonPropertyName("x_email")] public string InvalidEmail { get; init; } = "";
    [JsonPropertyName("x_toolong")] public string TooLong { get; init; } = "";
    [JsonPropertyName("x_toomany")] public string TooMany { get; init; } = "";
    [JsonPropertyName("x_menu")] public string Menu { get; init; } = "";
    [JsonPropertyName("x_lang")] public string Language { get; init; } = "";
    [JsonPropertyName("x_hero_video")] public string HeroVideo { get; init; } = "";
    [JsonPropertyName("x_plan")] public string PlanLabel { get; init; } = "";
    [JsonPropertyName("x_plan_undecided")] public string PlanUndecided { get; init; } = "";
    [JsonPropertyName("x_sending")] public string Sending { get; init; } = "";

    public StatusText Status { get; init; } = new();

    /// <summary>Servis Durumu sayfası metinleri (site-icerik.md "Servis Durumu sayfası" ve tasarım dosyası).</summary>
    public sealed class StatusText
    {
        public sealed record Svc(string Id, string N, string D);
        public string Crumb { get; init; } = "";
        public string H1 { get; init; } = "";
        public string Sub { get; init; } = "";
        public string Upd { get; init; } = "";
        public string Nodata { get; init; } = "";
        /// <summary>24 saatlik grafikte henüz örnek yokken gösterilen açıklama.</summary>
        public string Collecting { get; init; } = "";
        [JsonPropertyName("ok_t")] public string OkTitle { get; init; } = "";
        [JsonPropertyName("ok_p")] public string OkText { get; init; } = "";
        [JsonPropertyName("warn_t")] public string WarnTitle { get; init; } = "";
        [JsonPropertyName("warn_p")] public string WarnText { get; init; } = "";
        [JsonPropertyName("down_t")] public string DownTitle { get; init; } = "";
        [JsonPropertyName("down_p")] public string DownText { get; init; } = "";
        [JsonPropertyName("lab_ok")] public string LabelOk { get; init; } = "";
        [JsonPropertyName("lab_warn")] public string LabelWarn { get; init; } = "";
        [JsonPropertyName("lab_down")] public string LabelDown { get; init; } = "";
        public IReadOnlyList<string> Tiles { get; init; } = [];
        public string Svch { get; init; } = "";
        [JsonPropertyName("svc")] public IReadOnlyList<Svc> Services { get; init; } = [];
        public string Ms { get; init; } = "";
        public string Up { get; init; } = "";
        public string D90 { get; init; } = "";
        public string Dnow { get; init; } = "";
        public string Cht { get; init; } = "";
        public IReadOnlyList<string> Cl { get; init; } = [];
        [JsonPropertyName("inc_h")] public string IncidentHead { get; init; } = "";
        [JsonPropertyName("mn_h")] public string MaintenanceHead { get; init; } = "";
        [JsonPropertyName("mn_p")] public string MaintenanceText { get; init; } = "";
        [JsonPropertyName("hist_h")] public string HistoryHead { get; init; } = "";
        public string Resolved { get; init; } = "";
        [JsonPropertyName("ist")] public IReadOnlyDictionary<string, string> IncidentStatus { get; init; } = new Dictionary<string, string>();
        public string Auto { get; init; } = "";
        [JsonPropertyName("hp_h")] public string HelpHead { get; init; } = "";
        [JsonPropertyName("hp_p")] public string HelpText { get; init; } = "";
        [JsonPropertyName("hp_b")] public string HelpButton { get; init; } = "";
        [JsonPropertyName("x_nohist")] public string NoHistory { get; init; } = "";

        public string Label(string? status) => status switch
        {
            "Operational" => LabelOk, "Degraded" => LabelWarn, "Outage" => LabelDown, _ => "—"
        };

        public string NameOf(string service) => Services.FirstOrDefault(x => x.Id == service)?.N ?? service;
    }

    /// <summary>Teklif formundaki mod kutuları: kod → etiket (Modes listesiyle aynı sıra).</summary>
    public IEnumerable<(string Code, string Label)> ModeOptions => Modes.Select((m, i) => (SiteLanguage.ModeCodes[i], m));
}

public static class SiteLanguage
{
    public const string CookieName = "Transvia.Lang";
    public static readonly string[] Supported = ["tr", "en"];
    public static readonly string[] ModeCodes = ["courier", "cargo", "sea", "air", "rail"];

    /// <summary>
    /// Uygulama yalnızca Türkçe: dil değiştirme kaldırıldı. Her değer "tr" olur; İngilizce kaynak dosyalar ve altyapı
    /// (Supported, EN json) korunur, ileride dil seçimi geri açılırsa yalnızca bu iki yöntem değişir.
    /// </summary>
    public static string Normalize(string? lang) => "tr";

    /// <summary>Her zaman "tr"; tarayıcıda eskiden kaydedilmiş İngilizce dil çerezi (<see cref="CookieName"/>) yok sayılır.</summary>
    public static string Current(HttpContext http) => "tr";
}

public interface ISiteText
{
    SiteContent For(string lang);
}

/// <summary>Gömülü JSON'dan bir kez okunur (tekil).</summary>
public sealed class SiteText : ISiteText
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };
    private readonly Dictionary<string, SiteContent> byLang = SiteLanguage.Supported.ToDictionary(l => l, Load);

    public SiteContent For(string lang) => byLang[SiteLanguage.Normalize(lang)];

    /// <summary>Kaynak dosyadan doğrudan okur (dil seçimi kapalı olsa da EN içerik doğrulanabilsin).</summary>
    public static SiteContent Load(string lang)
    {
        var asm = typeof(SiteText).Assembly;
        var name = asm.GetManifestResourceNames().Single(n => n.EndsWith($"site.{lang}.json", StringComparison.Ordinal));
        using var stream = asm.GetManifestResourceStream(name)!;
        return JsonSerializer.Deserialize<SiteContent>(stream, Options) ?? throw new InvalidOperationException("Site metni okunamadı: " + lang);
    }
}
