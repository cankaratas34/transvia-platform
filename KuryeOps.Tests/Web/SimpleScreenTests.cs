using System.Net;
using System.Text.RegularExpressions;
using KuryeOps.Tests.Freight;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Tests.Screens;

/// <summary>Kullanıcı dostu ilk ekran: üstte 3 özet sayı, yan panelde liste, ileri seçenekler "Daha fazla" altında, boş durumda ne yapılacağı.</summary>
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
        Assert.True(stats.Success, "özet sayılar yok");
        Assert.Equal(3, Regex.Matches(stats.Groups[1].Value, "<dd").Count);
        Assert.Contains("<details class=\"m-more\"", html);
        Assert.Contains("Daha fazla", html);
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
}
