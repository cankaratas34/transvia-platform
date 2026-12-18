using System.Text.RegularExpressions;
using KuryeOps.Tests.Screens;

namespace KuryeOps.Tests.Site;

/// <summary>A1/A2: sayfa içi bağlantılar ortak yavaş kaydırmayı kullanır; SSS düğmeli akordeondur.</summary>
public class SlowScrollMarkupTests
{
    [Fact]
    public async Task Landing_has_no_bare_hash_links()
    {
        var host = await FreightWebHost.StartAsync();
        var (_, html, _) = await host.GetAsync("/", "");
        foreach (Match a in Regex.Matches(html, "<a\\b[^>]*href=\"/?#[^\"]+\"[^>]*>"))
        {
            if (a.Value.Contains("class=\"skip\"")) continue;
            Assert.True(a.Value.Contains("data-scroll"), "yavaş kaydırmasız sayfa içi bağlantı: " + a.Value);
        }
    }

    [Fact]
    public async Task Layout_loads_slow_scroll_script()
    {
        var host = await FreightWebHost.StartAsync();
        var (_, html, _) = await host.GetAsync("/", "");
        Assert.Contains("/js/slow-scroll.js", html);
        var js = SiteFiles.Read("wwwroot/js/slow-scroll.js");
        Assert.Contains("slowScrollTo", js);
        Assert.Contains("prefers-reduced-motion", js);
        Assert.Contains("1100", js);
    }

    [Fact]
    public async Task Faq_uses_buttons_with_aria_expanded()
    {
        var host = await FreightWebHost.StartAsync();
        var (_, html, _) = await host.GetAsync("/", "");
        var faq = Regex.Match(html, "<div class=\"faq\">.*?</div>\\s*<div class=\"contacts\">", RegexOptions.Singleline).Value;
        Assert.NotEmpty(faq);
        Assert.DoesNotContain("<details", faq);
        var buttons = Regex.Matches(faq, "<button[^>]*aria-expanded=\"false\"[^>]*aria-controls=\"([^\"]+)\"");
        Assert.True(buttons.Count >= 5, "SSS düğmesi: " + buttons.Count);
        foreach (Match b in buttons) Assert.Contains($"id=\"{b.Groups[1].Value}\"", faq);
        var css = SiteFiles.Read("wwwroot/css/transvia.css");
        Assert.Contains("grid-template-rows", css);
        Assert.Contains("450ms", css.Replace(" ", ""));
    }

    [Fact]
    public void Js_has_no_scroll_into_view_outside_helper()
    {
        var dir = Path.Combine(SiteFiles.Root, "wwwroot", "js");
        var offenders = Directory.GetFiles(dir, "*.js", SearchOption.AllDirectories)
            .Where(f => !f.EndsWith("slow-scroll.js") && File.ReadAllText(f).Contains("scrollIntoView"))
            .Select(Path.GetFileName).ToList();
        Assert.True(offenders.Count == 0, string.Join(", ", offenders));
    }
}
