using System.Globalization;
using System.Text.Json;

namespace KuryeOps.Web.Services.Site;

/// <summary>
/// Panel metinleri (TR/EN). Kaynak: Resources/Panel/panel.{tr|en}.json, düz anahtar → metin. Dil, sitedeki /dil çerezinden gelir.
/// Bulunmayan anahtar anahtarın kendisini döndürür; iki dosyanın aynı anahtarlara sahip olduğu testte sınanır.
/// </summary>
public interface IPanelText
{
    PanelStrings For(string lang);
    PanelStrings For(HttpContext http) => For(SiteLanguage.Current(http));
}

public sealed class PanelStrings(string lang, IReadOnlyDictionary<string, string> map)
{
    public string Lang { get; } = lang;
    public CultureInfo Culture { get; } = CultureInfo.GetCultureInfo(lang == "en" ? "en-GB" : "tr-TR");
    public IReadOnlyDictionary<string, string> Map { get; } = map;

    public string this[string key] => map.TryGetValue(key, out var v) ? v : key;

    /// <summary>{0}, {1} yer tutuculu metin; sayılar dilin kültürüyle biçimlenir.</summary>
    public string F(string key, params object?[] args) => string.Format(Culture, this[key], args);
}

public sealed class PanelText : IPanelText
{
    private readonly Dictionary<string, PanelStrings> byLang =
        SiteLanguage.Supported.ToDictionary(l => l, l => new PanelStrings(l, Load(l)));

    public PanelStrings For(string lang) => byLang[SiteLanguage.Normalize(lang)];

    public static IReadOnlyDictionary<string, string> Load(string lang)
    {
        var asm = typeof(PanelText).Assembly;
        var name = asm.GetManifestResourceNames().Single(n => n.EndsWith($"panel.{lang}.json", StringComparison.Ordinal));
        using var stream = asm.GetManifestResourceStream(name)!;
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? throw new InvalidOperationException("Panel metni okunamadı: " + lang);
    }
}
