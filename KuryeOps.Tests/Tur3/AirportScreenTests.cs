using System.Net;
using KuryeOps.Tests.Screens;
using KuryeOps.Web.Constants;
using KuryeOps.Tests.Site;

namespace KuryeOps.Tests.Tur3;

/// <summary>Madde 9 ve 10: havalimanı paneli boş durumu, "Yeni AWB" kısayolu, seçimde haritanın uçması ve geri dönmesi.</summary>
public class AirportScreenTests
{
    [Fact]
    public async Task Empty_airport_panel_explains_and_offers_new_awb()
    {
        var host = await FreightWebHost.StartAsync();
        var (status, html, _) = await host.GetAsync("/yuk/air/havalimani/FRA", Roles.AirOperator);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Bu havalimanında AWB yok. Kalkışı ya da varışı bu havalimanı olan bir AWB açtığınızda burada görünür.", html);
        Assert.Contains("href=\"/Hava/Yeni\"", html);
    }

    [Fact]
    public void Selecting_airport_flies_map_and_clearing_restores_view()
    {
        var js = SiteFiles.Read("wwwroot/js/air.js");
        Assert.Contains("map.flyTo(map.unproject(pt.add([shift, 0]), zoom), zoom", js);
        Assert.Contains("before = { center: map.getCenter(), zoom: map.getZoom() }", js);
        Assert.Contains("map.flyTo(before.center, before.zoom", js);
        Assert.Contains("hint.hidden = !!code", js);
        Assert.Contains("radius: picked ? 8", js);                  // seçili işaretçi vurgulanır
        Assert.Contains("selectedApt = code || ''", js);
    }
}
