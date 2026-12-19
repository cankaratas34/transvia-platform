using System.Net;
using System.Text.RegularExpressions;
using KuryeOps.Tests.Freight;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Tests.Screens;

/// <summary>KullanÄ±cÄ± dostu ilk ekran: Ã¼stte 3 Ã¶zet sayÄ±, yan panelde liste, ileri seÃ§enekler "Daha fazla" altÄ±nda, boÅŸ durumda ne yapÄ±lacaÄŸÄ±.</summary>
public class SimpleScreenTests
{
    [Theory]
    [InlineData("/Deniz", Roles.SeaOperator)]
    [InlineData("/Hava", Roles.AirOperator)]
    [InlineData("/Demiryolu", Roles.RailOperator)]
    public async Task Each_mode_shows_three_summary_numbers_and_more_options(string path, string role)
    {
        var host = await FreightWebHost.StartAsync();
        var (status, html, _) = await host.GetAsync(path, role);
        Assert.Equal(HttpStatusCode.OK, status);
        var stats = Regex.Match(html, "<dl class=\"mode-stats\"[^>]*>(.*?)</dl>", RegexOptions.Singleline);
        Assert.True(stats.Success, "Ã¶zet sayÄ±lar yok");
        Assert.Equal(3, Regex.Matches(stats.Groups[1].Value, "<dd").Count);
        // Tur 3 madde 12: demiryolunda tek seçenekli "Daha fazla" menüsü yerine doğrudan düğme; havada havalimanı seçici doğrudan görünür
        // (madde 9); denizde liman paneli menüde kalır.
        if (path == "/Demiryolu")
        {
            Assert.DoesNotContain("<details class=\"m-more\"", html);
            Assert.Contains("class=\"m-toggle m-sm\"><input type=\"checkbox\" data-rail-net", html);
        }
        else if (path == "/Hava")
        {
            Assert.DoesNotContain("<details class=\"m-more\"", html);
            Assert.Contains("data-airport-select", html);
            Assert.Contains("data-airport-hint", html);
            Assert.Contains("class=\"apt-list", html);
            Assert.Contains("href=\"/Hava/Yeni\"", html);
        }
        else
        {
            Assert.Contains("<details class=\"m-more\"", html);
            Assert.Contains("Daha fazla", html);
        }
    }

    [Theory]
    [InlineData("/Deniz", Roles.SeaOperator, "Yeni booking")]
    [InlineData("/Hava", Roles.AirOperator, "Yeni AWB")]
    [InlineData("/Demiryolu", Roles.RailOperator, "Yeni")]
    public async Task Empty_state_says_what_to_do(string path, string role, string action)
    {
        var host = await FreightWebHost.StartAsync();
        var (_, html, _) = await host.GetAsync(path, role);
        Assert.Contains("data-empty", html);
        var empty = Regex.Match(html, "data-empty[^>]*>(.*?)</", RegexOptions.Singleline).Groups[1].Value;
        Assert.Contains(action, empty);
    }

    [Fact]
    public async Task Summary_counts_reflect_shipments()
    {
        var host = await FreightWebHost.StartAsync();
        var svc = FreightTestDb.Service(host.Db, clock: host.Clock);
        var a = await svc.CreateAsync(FreightTestDb.SeaRequest("S-A"), 1);
        await svc.CreateAsync(FreightTestDb.SeaRequest("S-B"), 1);
        foreach (var c in new[] { "BKG", "EMP", "GTI", "LOD", "DEP" })
            await svc.RecordMilestoneAsync(a.ShipmentId, c, MilestoneSource.Manual, Roles.Admin, "u", null, null);
        var (_, html, _) = await host.GetAsync("/Deniz", Roles.SeaOperator);
        Assert.Matches("<dt>Aktif</dt><dd>2</dd>", html);
        Assert.Matches("<dt>Yolda</dt><dd>1</dd>", html);
    }

    [Fact]
    public async Task Rail_strip_hides_crowded_station_labels_but_keeps_key_ones()
    {
        var host = await FreightWebHost.StartAsync();
        var created = await FreightTestDb.Service(host.Db, clock: host.Clock).CreateAsync(FreightTestDb.RailRequest(), 1);
        var (status, html, _) = await host.GetAsync($"/yuk/rail/{Uri.EscapeDataString(created.ReferenceNo)}/panel", Roles.RailOperator);
        Assert.Equal(System.Net.HttpStatusCode.OK, status);
        var nodes = System.Text.RegularExpressions.Regex.Matches(html, "<span class=\"node([^\"]*)\" style=\"left:([0-9.]+)%\" title=\"([^\"]+)\"")
            .Select(m => (Css: m.Groups[1].Value, Left: double.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture), Name: m.Groups[3].Value)).ToList();
        Assert.True(nodes.Count > 10, "hat ÅŸemasÄ±nda dÃ¼ÄŸÃ¼m yok: " + nodes.Count);
        Assert.Contains(nodes, n => n.Css.Contains("nolabel"));
        Assert.DoesNotContain("nolabel", nodes[0].Css);
        Assert.DoesNotContain("nolabel", nodes[^1].Css);
        var plain = nodes.Where((n, i) => !n.Css.Contains("nolabel") && i > 0 && i < nodes.Count - 1 && !n.Css.Contains("is-current") && !n.Css.Contains("is-next")).ToList();
        var shown = nodes.Where(n => !n.Css.Contains("nolabel")).ToList();
        foreach (var a in plain)
            Assert.All(shown.Where(b => !ReferenceEquals(a.Name, b.Name) && b.Name != a.Name), b => Assert.True(Math.Abs(a.Left - b.Left) >= 6 - 0.01, $"{a.Name} ile {b.Name} Ã§akÄ±ÅŸÄ±yor"));
    }
}

