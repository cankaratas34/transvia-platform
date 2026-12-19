using System.Net;
using KuryeOps.Tests.Freight;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Freight;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Tests.Screens;

public class SeaPageTests
{
    private static async Task<(FreightWebHost Host, string Ref)> WithLoadedVessel()
    {
        var host = await FreightWebHost.StartAsync();
        var svc = FreightTestDb.Service(host.Db);
        var created = await svc.CreateAsync(FreightTestDb.SeaRequest(), 1);
        foreach (var c in new[] { "BKG", "EMP", "GTI", "LOD" })
            await svc.RecordMilestoneAsync(created.ShipmentId, c, MilestoneSource.Manual, Roles.Dispatcher, "u", null, null);
        return (host, created.ReferenceNo);
    }

    [Fact]
    public async Task Dispatcher_sees_milestone_buttons_MerchantStaff_does_not()
    {
        var (host, reference) = await WithLoadedVessel();
        var (status, ops, _) = await host.GetAsync($"/Deniz?ref={Uri.EscapeDataString(reference)}", Roles.SeaOperator);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains(reference, ops);
        Assert.Contains("data-mark=\"DEP\"", ops);
        Assert.Contains("Gemi kalktı", ops);
        Assert.Contains("TCNU 4826157", ops);          // konteyner no
        Assert.Contains("KO-2641-0093", ops);          // HBL

        var (_, staff, _) = await host.GetAsync($"/Deniz?ref={Uri.EscapeDataString(reference)}", Roles.MerchantStaff, 1);
        Assert.Contains(reference, staff);
        Assert.Contains("data-mark=\"DEP\"", staff);                    // TUR3 madde 8
        Assert.Contains("Gemiye bağla", staff);

        var (_, other, _) = await host.GetAsync($"/Deniz?ref={Uri.EscapeDataString(reference)}", Roles.MerchantStaff, 2);
        Assert.DoesNotContain(reference, other);       // başka firmanın sevkiyatı listede ve çekmecede yok
    }

    [Fact]
    public async Task Mark_departure_button_posts_and_returns_updated_state()
    {
        var (host, reference) = await WithLoadedVessel();
        var page = $"/Deniz?ref={Uri.EscapeDataString(reference)}";
        var post = $"/yuk/sea/{Uri.EscapeDataString(reference)}/tas";

        var (status, html, _) = await host.PostFormAsync(page, post, Roles.SeaOperator, null, new() { ["Code"] = "DEP" });
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("data-ms=\"DEP\" data-status=\"Actual\"", html);
        Assert.Contains("Pire", html);                  // sıradaki: otomatik liman çağrısı
        Assert.Contains("AIS", html);
        Assert.Equal(ShipmentStatuses.InTransit, (await host.Db.Shipments.AsNoTracking().SingleAsync(s => s.ReferenceNo == reference)).Status);

        (status, html, _) = await host.PostFormAsync(page, post, Roles.SeaOperator, null, new() { ["Code"] = "DEP" });
        Assert.Equal(HttpStatusCode.Conflict, status);
        Assert.Contains("zaten", html);

        // TUR3 madde 8: firma kullanıcısı ilerletebilir ama sıra atlayamaz (DIS sırada değil).
        (status, _, _) = await host.PostFormAsync(page, post, Roles.MerchantStaff, 1, new() { ["Code"] = "DIS" });
        Assert.Equal(HttpStatusCode.Conflict, status);
        (status, _, _) = await host.PostFormAsync(page, post, Roles.MerchantStaff, 2, new() { ["Code"] = "ARR" });
        Assert.Equal(HttpStatusCode.NotFound, status);
    }

    [Fact]
    public async Task New_booking_validates_required_fields_in_turkish()
    {
        var host = await FreightWebHost.StartAsync();
        var (status, html, _) = await host.PostFormAsync("/Deniz/Yeni", "/Deniz/Yeni", Roles.MerchantStaff, 1, new()
        {
            ["Origin"] = "TRAMB", ["Destination"] = "TRAMB", ["WeightKg"] = "0"
        });
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Gönderici zorunludur.", html);
        Assert.Contains("Alıcı zorunludur.", html);
        Assert.Contains("Yük tanımı zorunludur.", html);
        Assert.Contains("Ağırlık 0'dan büyük olmalıdır.", html);
        Assert.Contains("Yükleme ve boşaltma limanı farklı olmalıdır.", html);
        Assert.Equal(0, await host.Db.Shipments.CountAsync());

        var ok = await host.PostFormAsync("/Deniz/Yeni", "/Deniz/Yeni", Roles.MerchantStaff, 1, new()
        {
            ["Shipper"] = "Moda Kitabevi", ["Consignee"] = "Rotterdam Boekhandel", ["Cargo"] = "Kitap", ["Pieces"] = "10",
            ["WeightKg"] = "8000", ["Origin"] = "TRAMB", ["Destination"] = "NLRTM", ["EquipmentKind"] = "Container20",
            ["EquipmentNumber"] = "MSKU 1234565", ["DocumentNumber"] = "HBL-77", ["FreeDays"] = "5"
        });
        Assert.Equal(HttpStatusCode.Redirect, ok.Status);
        var s = await host.Db.Shipments.AsNoTracking().SingleAsync();
        Assert.Equal(1, s.MerchantId);
        Assert.StartsWith("/Deniz?ref=", ok.Response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task Ops_can_link_shipment_to_a_tracked_vessel()
    {
        var (host, reference) = await WithLoadedVessel();
        host.Cache.Upsert(new KuryeOps.Web.Services.Feeds.PositionUpdate("271044000", "sea", 40.9, 28.9, 20, 90, null, "GERCEK GEMI", host.Clock.Utc,
            KuryeOps.Web.Services.Feeds.FeedKind.Live));
        var page = $"/Deniz?ref={Uri.EscapeDataString(reference)}";
        var (_, list, _) = await host.GetAsync("/yuk/sea/tasitlar", Roles.SeaOperator);
        Assert.Contains("271044000", list);

        var (status, _, _) = await host.PostFormAsync(page, $"/yuk/sea/{Uri.EscapeDataString(reference)}/tasit", Roles.SeaOperator, null,
            new() { ["TrackId"] = "271044000" });
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("271044000", (await host.Db.TransportUnits.AsNoTracking().SingleAsync(u => u.TransportUnitId == 1)).ExternalTrackId);

        (status, _, _) = await host.PostFormAsync(page, $"/yuk/sea/{Uri.EscapeDataString(reference)}/tasit", Roles.MerchantStaff, 1,
            new() { ["TrackId"] = "271044000" });
        Assert.Equal(HttpStatusCode.OK, status);                           // TUR3 madde 8: kendi sevkiyatı
        (status, _, _) = await host.PostFormAsync(page, $"/yuk/sea/{Uri.EscapeDataString(reference)}/tasit", Roles.MerchantStaff, 2,
            new() { ["TrackId"] = "271044000" });
        Assert.Equal(HttpStatusCode.NotFound, status);                     // başka firmanın sevkiyatı
    }
}
