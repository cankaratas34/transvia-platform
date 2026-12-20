using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using KuryeOps.Tests.Screens;

namespace KuryeOps.Tests.Site;

/// <summary>A5/A6/A9: dört ayrı sayfa, beş hizmet sayfası, yeni sekmede menü, ölü bağlantısız alt bar, hero kartları.</summary>
public class SitePagesTests
{
    public static readonly string[] Pages =
        ["/hizmetler", "/hizmetler/kurye", "/hizmetler/kargo", "/hizmetler/deniz", "/hizmetler/hava", "/hizmetler/demiryolu",
         "/gonderi-takibi", "/paketler", "/destek"];

    public static TheoryData<string, string> PagesByLang()
    {
        var data = new TheoryData<string, string>();
        foreach (var p in Pages) { data.Add(p, "tr"); data.Add(p, "en"); }
        return data;
    }

    [Theory, MemberData(nameof(PagesByLang))]
    public async Task Pages_return_200_with_layout_backdrop_and_home_link(string path, string lang)
    {
        var host = await FreightWebHost.StartAsync();
        if (lang == "en") await host.GetAsync("/dil/en?r=/", "");
        var (status, html, _) = await host.GetAsync(path, "");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("<html lang=\"tr\"", html);   // dil seçimi kaldırıldı: "en" isteği ve çerezi yok sayılır
        Assert.DoesNotContain("/dil/", html);
        Assert.Contains("<title>Transvia", html);
        Assert.Contains("class=\"page-backdrop\"", html);
        Assert.Matches("<video[^>]*muted[^>]*loop[^>]*playsinline[^>]*poster=\"/video/[a-z]+\\.jpg\"", html);
        Assert.Contains("class=\"back-home\" href=\"/\"", html);
        Assert.Contains("class=\"site-foot\"", html);
        Assert.DoesNotContain("KuryeOps", html);
    }

    [Fact]
    public async Task Unknown_service_is_404()
    {
        var host = await FreightWebHost.StartAsync();
        var (status, _, _) = await host.GetAsync("/hizmetler/uzay", "");
        Assert.Equal(HttpStatusCode.NotFound, status);
    }

    [Fact]
    public async Task Nav_opens_four_pages_in_new_tab()
    {
        var host = await FreightWebHost.StartAsync();
        var (_, html, _) = await host.GetAsync("/", "");
        var nav = Regex.Match(html, "<nav class=\"site-nav\".*?</nav>", RegexOptions.Singleline).Value;
        foreach (var p in new[] { "/hizmetler", "/gonderi-takibi", "/paketler", "/destek" })
            Assert.Matches($"<a href=\"{p}\"[^>]*target=\"_blank\"[^>]*rel=\"noopener\"", nav);
        Assert.Matches("<a href=\"#panel\"[^>]*data-scroll", nav);
    }

    [Fact]
    public async Task Footer_has_no_dead_links()
    {
        var host = await FreightWebHost.StartAsync();
        var (_, home, _) = await host.GetAsync("/", "");
        foreach (var page in new[] { "/", "/destek" })
        {
            var (_, html, _) = await host.GetAsync(page, "");
            var foot = Regex.Match(html, "<footer class=\"site-foot\">.*?</footer>", RegexOptions.Singleline).Value;
            Assert.NotEmpty(foot);
            foreach (Match a in Regex.Matches(foot, "<a\\b[^>]*href=\"([^\"]*)\"[^>]*>"))
            {
                var href = a.Groups[1].Value;
                Assert.False(href is "" or "#", "ölü bağlantı: " + a.Value);
                var hash = Regex.Match(href, "^/?#(.+)$");
                if (hash.Success)
                {
                    Assert.Contains("data-scroll", a.Value);
                    Assert.Contains($"id=\"{hash.Groups[1].Value}\"", home);
                }
                else if (href.StartsWith('/'))
                {
                    var (status, _, _) = await host.GetAsync(href, "");
                    Assert.True(status == HttpStatusCode.OK, $"{href}: {status}");
                }
            }
        }
    }

    [Fact]
    public async Task Hero_has_no_alert_link_and_support_opens_in_new_tab()
    {
        var host = await FreightWebHost.StartAsync();
        var (_, html, _) = await host.GetAsync("/", "");
        var quick = Regex.Match(html, "<div class=\"quick\">.*?</div>", RegexOptions.Singleline).Value;
        Assert.DoesNotContain("Bildirim kur", quick);
        Assert.Matches("<a href=\"/destek\"[^>]*target=\"_blank\"[^>]*rel=\"noopener\"", quick);
        Assert.Contains("href=\"/yeniden-planla\"", quick);
        await host.GetAsync("/dil/en?r=/", "");
        (_, html, _) = await host.GetAsync("/", "");
        Assert.DoesNotContain("Set up alerts", html);
    }

    [Fact]
    public async Task Rail_page_route_goes_via_malatya_and_erzurum()
    {
        var host = await FreightWebHost.StartAsync();
        foreach (var lang in new[] { "tr", "en" })
        {
            await host.GetAsync($"/dil/{lang}?r=/", "");
            var (_, html, _) = await host.GetAsync("/hizmetler/demiryolu", "");
            Assert.Contains("Malatya", html);
            Assert.Contains("Erzurum", html);
            Assert.DoesNotContain("Konya", html);
            Assert.DoesNotContain("Ankara", html);
        }
    }

    [Fact]
    public async Task Air_page_lists_cargo_imp_codes()
    {
        var host = await FreightWebHost.StartAsync();
        var (_, html, _) = await host.GetAsync("/hizmetler/hava", "");
        foreach (var code in new[] { "FWB", "RCS", "MAN", "DEP", "ARR", "RCF", "NFD", "DLV" }) Assert.Contains(code, html);
    }

    [Fact]
    public void Pages_tr_and_en_have_the_same_keys()
    {
        static IEnumerable<string> Paths(JsonElement e, string at) => e.ValueKind switch
        {
            JsonValueKind.Object => e.EnumerateObject().SelectMany(p => Paths(p.Value, at + "." + p.Name)).Prepend(at),
            JsonValueKind.Array => e.EnumerateArray().SelectMany((x, i) => Paths(x, $"{at}[{i}]")).Prepend(at),
            _ => [at]
        };
        var dir = Path.Combine(SiteFiles.Root, "Resources", "Site");
        using var tr = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "pages.tr.json")));
        using var en = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "pages.en.json")));
        Assert.Equal(Paths(tr.RootElement, "").Order(), Paths(en.RootElement, "").Order());
    }
}
