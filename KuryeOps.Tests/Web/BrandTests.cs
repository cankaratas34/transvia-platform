using System.Net;
using KuryeOps.Web.Constants;

namespace KuryeOps.Tests.Screens;

/// <summary>Arayüzde marka Transvia (kod ve ad alanları KuryeOps kalır). Sekme ikonu uygulama ikonu.</summary>
public class BrandTests
{
    [Theory]
    [InlineData("/Kargo", Roles.CargoOperator, null)]
    [InlineData("/Deniz", Roles.SeaOperator, null)]
    [InlineData("/Teklifler", Roles.Admin, null)]
    [InlineData("/Kargo/Kargocu", Roles.CargoCourier, null)]
    public async Task Panel_pages_show_transvia_and_the_app_icon(string path, string role, int? merchant)
    {
        var host = await FreightWebHost.StartAsync();
        host.User = "u-1";
        var (status, html, _) = await host.GetAsync(path, role, merchant);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Matches("<title>[^<]*Transvia</title>", html);
        Assert.Contains("rel=\"icon\" href=\"/img/transvia-uygulama-ikonu.svg\"", html);
        Assert.DoesNotContain(">KuryeOps<", html);
        Assert.DoesNotContain("· KuryeOps", html);
    }

    [Fact]
    public void Api_document_and_texts_use_transvia()
    {
        Assert.Equal("Transvia", Brand.Name);
        Assert.Equal("Transvia Mağaza API'si", Brand.ApiTitle);
    }
}
