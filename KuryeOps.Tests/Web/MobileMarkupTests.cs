using System.Text.RegularExpressions;
using KuryeOps.Tests.Freight;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Tests.Screens;

/// <summary>
/// Mobil yerleşimin işaretleme sözleşmesi (Playwright yok): alt çekmece kancaları, ikincil sekmeye giden paneller,
/// hat şemasında yalnızca geçerli/sonraki/sınır etiketleri, CSS'te 390 px kuralları. Görsel doğrulama docs/ekranlar/.
/// </summary>
public class MobileMarkupTests
{
    private static async Task<string> Html(string mode, string path, params string[] done)
    {
        var host = await FreightWebHost.StartAsync();
        var svc = FreightTestDb.Service(host.Db);
        var req = mode switch { "sea" => FreightTestDb.SeaRequest(), "air" => FreightTestDb.AirRequest(), _ => FreightTestDb.RailRequest() };
        var s = await svc.CreateAsync(req, 1);
        foreach (var c in done) await svc.RecordMilestoneAsync(s.ShipmentId, c, MilestoneSource.Manual, Roles.Dispatcher, "u", null, null);
        return (await host.GetAsync(path, Roles.Dispatcher)).Html;
    }

    [Theory]
    [InlineData("sea", "/Deniz", "freight-list")]
    [InlineData("air", "/Hava", "air-board")]
    [InlineData("rail", "/Demiryolu", "rail-wagons")]
    public async Task Every_mode_has_bottom_sheet_hooks_and_secondary_tab(string mode, string path, string secondary)
    {
        var html = await Html(mode, path);
        Assert.Contains("name=\"viewport\" content=\"width=device-width, initial-scale=1.0\"", html);
        Assert.Contains("/js/bottom-sheet.js", html);
        Assert.Contains("data-sheet-main", html);                                         // çekmecenin ana paneli
        Assert.Matches(new Regex($"class=\"[^\"]*{secondary}[^\"]*\"[^>]*data-sheet-alt"), html);   // ikincil sekme
        Assert.Contains("data-sheet-badge", html);                                        // rozet çekmece başlığına kopyalanır
    }

    [Fact]
    public async Task Rail_line_marks_only_current_next_and_border_labels_for_mobile()
    {
        var html = await Html("rail", "/Demiryolu", "CNT", "WGN", "DEP");
        Assert.Single(Regex.Matches(html, "class=\"node[^\"]*is-current"));
        Assert.Single(Regex.Matches(html, "class=\"node[^\"]*is-next"));
        Assert.Contains("data-border", html);
        Assert.Contains("rail-scroll", html);                                              // yatay kaydırma kabı
    }

    [Fact]
    public void Css_keeps_map_visible_at_390px()
    {
        var css = File.ReadAllText(Path.Combine(SeedTests.RepoRoot(), "KuryeOps.Web", "wwwroot", "css", "modes.css"));
        var mobile = css[css.IndexOf("/* ---------- Mobil: alt çekmece", StringComparison.Ordinal)..];
        Assert.Contains("--sheet-closed: 96px", mobile);
        Assert.Contains("--sheet-half: 45", mobile);
        Assert.Contains("--sheet-full: 85", mobile);
        Assert.Contains(".mode-brand { display: none; }", css);
        Assert.Contains(".leaflet-control-zoom { display: none; }", mobile);
    }
}
