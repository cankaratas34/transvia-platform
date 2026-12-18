using System.Text.RegularExpressions;
using KuryeOps.Tests.Screens;

namespace KuryeOps.Tests.Site;

/// <summary>A8: önizlemede beş sekme, hızlı bulma kartları ilgili sekmeyi seçer, iç menü de sekme değiştirir.</summary>
public class PanelPreviewTests
{
    private static readonly string[] Tabs = ["kurye", "kargo", "deniz", "hava", "demiryolu"];

    private static async Task<string> HomeAsync(string lang = "tr")
    {
        var host = await FreightWebHost.StartAsync();
        if (lang != "tr") await host.GetAsync($"/dil/{lang}?r=/", "");
        return (await host.GetAsync("/", "")).Html;
    }

    [Theory, InlineData("tr"), InlineData("en")]
    public async Task Preview_has_five_tabs(string lang)
    {
        var html = await HomeAsync(lang);
        var tabs = Regex.Matches(html, "role=\"tab\"[^>]*data-tab=\"([a-z]+)\"").Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(Tabs, tabs);
        foreach (var t in Tabs) Assert.Contains($"id=\"shot-{t}\"", html);
    }

    [Fact]
    public async Task Tiles_target_tabs()
    {
        var html = await HomeAsync();
        Assert.Matches("<a class=\"tile\" href=\"#panel\"[^>]*data-tab=\"kargo\"[^>]*><b>Kargo Dağıtım</b>", html);
        Assert.Matches("<a class=\"tile\" href=\"#panel\"[^>]*data-tab=\"deniz\"[^>]*><b>Liman ve Havalimanı Operasyonları</b>", html);
        // Diğer kartlar değişmedi.
        Assert.Matches("<a class=\"tile\" href=\"#takip\"", html);
        Assert.Matches("<a class=\"tile\" href=\"#teklif\"", html);
    }

    [Fact]
    public async Task Inner_menu_buttons_switch_tabs()
    {
        var html = await HomeAsync();
        var bar = Regex.Match(html, "<div class=\"frame-bar\">.*?</div>", RegexOptions.Singleline).Value;
        foreach (var t in Tabs) Assert.Matches($"<button[^>]*data-tab=\"{t}\"", bar);
        var js = SiteFiles.Read("wwwroot/js/transvia.js");
        Assert.Contains("transvia:tab", js);
    }

    [Fact]
    public async Task Every_tab_has_an_existing_image()
    {
        var html = await HomeAsync();
        foreach (var t in Tabs)
        {
            var src = Regex.Match(html, $"id=\"shot-{t}\"[^>]*src=\"([^\"]+)\"").Groups[1].Value;
            Assert.False(string.IsNullOrEmpty(src), t);
            Assert.True(File.Exists(Path.Combine(SiteFiles.Root, "wwwroot", src.TrimStart('/').Split('?')[0])), src);
        }
    }

    /// <summary>C3: Kurye ve Kargo sekmeleri de yer tutucu değil gerçek ekran görüntüsü (1440×900 JPEG) gösterir.</summary>
    [Fact]
    public async Task Preview_images_exist()
    {
        var html = await HomeAsync();
        foreach (var t in Tabs)
        {
            Assert.Matches($"id=\"shot-{t}\"[^>]*src=\"/img/panel/{t}\\.jpg\"", html);
            var bytes = File.ReadAllBytes(Path.Combine(SiteFiles.Root, "wwwroot", "img", "panel", t + ".jpg"));
            Assert.True(bytes is [0xFF, 0xD8, ..], t);                     // JPEG imzası
            var (w, h) = JpegSize(bytes);
            Assert.Equal((1440, 900), (w, h));
        }
    }

    /// <summary>JPEG SOF işaretçisinden genişlik ve yükseklik.</summary>
    private static (int W, int H) JpegSize(byte[] b)
    {
        for (var i = 2; i + 9 < b.Length;)
        {
            if (b[i] != 0xFF) { i++; continue; }
            var marker = b[i + 1];
            var len = (b[i + 2] << 8) | b[i + 3];
            if (marker is >= 0xC0 and <= 0xC3) return ((b[i + 7] << 8) | b[i + 8], (b[i + 5] << 8) | b[i + 6]);
            i += 2 + len;
        }
        return (0, 0);
    }
}
