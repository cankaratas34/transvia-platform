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
}
