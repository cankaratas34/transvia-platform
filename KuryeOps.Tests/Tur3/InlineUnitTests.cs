using System.Net;
using System.Text.Json;
using KuryeOps.Tests.Freight;
using KuryeOps.Tests.Screens;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Freight;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Tests.Tur3;

/// <summary>Madde 11: formdan satır içi taşıt ekleme. Taşıt firmaya aittir, yalnızca o firmanın listesinde görünür; "Sonra atanacak" kalır.</summary>
public class InlineUnitTests
{
    [Fact]
    public async Task Staff_adds_hired_unit_that_only_their_company_sees()
    {
        var host = await FreightWebHost.StartAsync();
        var (status, html, resp) = await host.PostFormAsync("/Deniz/Yeni", "/yuk/sea/tasit/yeni", Roles.MerchantStaff, 1,
            new() { ["Name"] = "Ege Yıldızı", ["Ref"] = "imo9900001", ["Hired"] = "true", ["MerchantId"] = "2" });
        Assert.Equal(HttpStatusCode.OK, status);
        var json = JsonDocument.Parse(html).RootElement;
        Assert.Equal("IMO9900001", json.GetProperty("value").GetString());
        Assert.Contains("kiralık", json.GetProperty("text").GetString());

        var unit = await host.Db.TransportUnits.AsNoTracking().SingleAsync(u => u.Ref == "IMO9900001");
        Assert.Equal(1, unit.MerchantId);                       // gönderilen MerchantId yok sayılır
        Assert.True(unit.IsHired);
        Assert.Equal("Vessel", unit.Kind);

        (_, html, _) = await host.GetAsync("/Deniz/Yeni", Roles.MerchantStaff, 1);
        Assert.Contains("value=\"IMO9900001\"", html);
        Assert.Contains("Sonra atanacak", html);
        (_, html, _) = await host.GetAsync("/Deniz/Yeni", Roles.MerchantStaff, 2);
        Assert.DoesNotContain("IMO9900001", html);
    }

    [Fact]
    public async Task Duplicate_code_is_rejected_with_reason()
    {
        var host = await FreightWebHost.StartAsync();
        var form = new Dictionary<string, string> { ["Name"] = "Tren A", ["Ref"] = "TR-77" };
        Assert.Equal(HttpStatusCode.OK, (await host.PostFormAsync("/Demiryolu/Yeni", "/yuk/rail/tasit/yeni", Roles.MerchantStaff, 1, form)).Status);
        var (status, html, _) = await host.PostFormAsync("/Demiryolu/Yeni", "/yuk/rail/tasit/yeni", Roles.MerchantStaff, 1, form);
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Contains("Bu kodla kayıtlı bir taşıt var.", html);
    }

    [Fact]
    public async Task Other_company_cannot_book_with_foreign_unit()
    {
        using var db = FreightTestDb.Create();
        db.TransportUnits.Add(new KuryeOps.Web.Models.Entities.TransportUnit { Mode = "sea", Kind = "Vessel", Ref = "IMO1110001", UnitName = "Firma 1 gemisi", MerchantId = 1 });
        db.SaveChanges();
        var svc = FreightTestDb.Service(db);
        var ex = await Assert.ThrowsAsync<FreightValidationException>(() =>
            svc.CreateAsync(FreightTestDb.SeaRequest() with { TransportUnitRef = "IMO1110001" }, 2));
        Assert.Contains("Taşıt bulunamadı", ex.Message);
        var ok = await svc.CreateAsync(FreightTestDb.SeaRequest() with { TransportUnitRef = "IMO1110001" }, 1);
        Assert.NotNull(ok);
    }
}
