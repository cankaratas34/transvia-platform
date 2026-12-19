using System.Text.Json;

namespace KuryeOps.Web.Services.Site;

/// <summary>
/// Herkese açık ayrı sayfaların metinleri (/hizmetler, /hizmetler/{mod}, /gonderi-takibi, /paketler, /destek).
/// Resources/Site/pages.{tr|en}.json, gömülü kaynak. Ana sayfa metinleri <see cref="SiteContent"/>'te kalır.
/// </summary>
public sealed class PagesContent
{
    public sealed record Labels(string How, string Number, string Plan, string Example, string Quote, string More, string All);
    public sealed record Mode(string Name, string Title, string Intro, IReadOnlyList<string> Steps, string Number, string Plan, IReadOnlyList<string> Example);
    public sealed record Format(string T, string V);

    public sealed class ServicesText
    {
        public string Title { get; init; } = "";
        public string Lead { get; init; } = "";
        public string StoryH { get; init; } = "";
        public IReadOnlyList<string> Story { get; init; } = [];
    }

    public sealed class TrackingText
    {
        public string Title { get; init; } = "";
        public string Lead { get; init; } = "";
        public string HowH { get; init; } = "";
        public IReadOnlyList<string> How { get; init; } = [];
        public string FormatsH { get; init; } = "";
        public IReadOnlyList<Format> Formats { get; init; } = [];
        public string RescheduleH { get; init; } = "";
        public string RescheduleP { get; init; } = "";
        public string RescheduleB { get; init; } = "";
    }

    public sealed class SupportText
    {
        public string Title { get; init; } = "";
        public string Lead { get; init; } = "";
        public string FaqH { get; init; } = "";
        public string ContactH { get; init; } = "";
        public string StatusH { get; init; } = "";
        public string StatusP { get; init; } = "";
        public string StatusB { get; init; } = "";
    }

    public sealed class RescheduleText
    {
        public string Title { get; init; } = ""; public string Lead { get; init; } = "";
        public string NoLabel { get; init; } = ""; public string NoRequired { get; init; } = ""; public string NotFound { get; init; } = "";
        public string NotEligible { get; init; } = ""; public string Next { get; init; } = "";
        public string VerifyH { get; init; } = ""; public string VerifyP { get; init; } = ""; public string Last4Label { get; init; } = "";
        public string Mismatch { get; init; } = ""; public string Locked { get; init; } = "";
        public string FormH { get; init; } = ""; public string DateLabel { get; init; } = ""; public string DateHelp { get; init; } = "";
        public string WindowLabel { get; init; } = ""; public string ReasonLabel { get; init; } = "";
        public IReadOnlyDictionary<string, string> Reasons { get; init; } = new Dictionary<string, string>();
        public string NoteLabel { get; init; } = ""; public string Submit { get; init; } = "";
        public string InvalidDate { get; init; } = ""; public string InvalidWindow { get; init; } = ""; public string InvalidReason { get; init; } = "";
        public string AlreadyPending { get; init; } = ""; public string FormExpired { get; init; } = "";
        public string DoneH { get; init; } = ""; public string DoneP { get; init; } = ""; public string DoneB { get; init; } = "";
        public string StartOver { get; init; } = "";
    }

    public string Back { get; init; } = "";
    public RescheduleText Reschedule { get; init; } = new();
    public Labels Label { get; init; } = new("", "", "", "", "", "", "");
    public ServicesText Services { get; init; } = new();
    public IReadOnlyDictionary<string, Mode> Modes { get; init; } = new Dictionary<string, Mode>();
    public TrackingText Tracking { get; init; } = new();
    public ServicesText Plans { get; init; } = new();
    public SupportText Support { get; init; } = new();
}

public static class SitePageModes
{
    /// <summary>Hizmet sayfası adresleri (ana sayfadaki hizmet kartlarının kimlikleriyle aynı), sırası menüdeki sıra.</summary>
    public static readonly string[] Slugs = ["kurye", "kargo", "deniz", "hava", "demiryolu"];

    /// <summary>Sayfanın arka plan videosu (wwwroot/video). Yeni dosya yok: ana sayfadaki klipler yeniden kullanılır.</summary>
    public static string ClipFor(string? slug) => slug switch
    {
        "deniz" => "gemi", "hava" => "ucak", "demiryolu" => "tren", _ => "kamyon"
    };
}

public interface ISitePages
{
    PagesContent For(string lang);
}

public sealed class SitePages : ISitePages
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };
    private readonly Dictionary<string, PagesContent> byLang = SiteLanguage.Supported.ToDictionary(l => l, Load);

    public PagesContent For(string lang) => byLang[SiteLanguage.Normalize(lang)];

    private sealed class Raw
    {
        public string Back { get; init; } = "";
        public PagesContent.Labels? Labels { get; init; }
        public PagesContent.ServicesText? Services { get; init; }
        public Dictionary<string, PagesContent.Mode>? Modes { get; init; }
        public PagesContent.TrackingText? Tracking { get; init; }
        public PagesContent.ServicesText? Plans { get; init; }
        public PagesContent.SupportText? Support { get; init; }
        public PagesContent.RescheduleText? Reschedule { get; init; }
    }

    private static PagesContent Load(string lang)
    {
        var asm = typeof(SitePages).Assembly;
        var name = asm.GetManifestResourceNames().Single(n => n.EndsWith($"pages.{lang}.json", StringComparison.Ordinal));
        using var stream = asm.GetManifestResourceStream(name)!;
        var raw = JsonSerializer.Deserialize<Raw>(stream, Options) ?? throw new InvalidOperationException("Sayfa metni okunamadı: " + lang);
        return new PagesContent
        {
            Back = raw.Back, Label = raw.Labels!, Services = raw.Services!, Modes = raw.Modes!, Tracking = raw.Tracking!,
            Plans = raw.Plans!, Support = raw.Support!, Reschedule = raw.Reschedule!
        };
    }
}
