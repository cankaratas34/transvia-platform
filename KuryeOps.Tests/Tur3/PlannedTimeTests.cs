using System.Net;
using KuryeOps.Tests.Freight;
using KuryeOps.Tests.Screens;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Tests.Tur3;

/// <summary>Madde 7: planlı zaman alanları İstanbul saatine göre geçmişi kabul etmez.</summary>
public class PlannedTimeTests
{
    // 10 Aralık 2026 09:00 UTC = 12:00 İstanbul.
    private static readonly TimeProvider Clock = new UtcFixedTime(new DateTime(2026, 12, 10, 9, 0, 0, DateTimeKind.Utc));

    [Fact]
    public void Past_Is_Rejected_Current_Minute_And_Future_Accepted()
    {
        Assert.False(PlannedTime.IsValid(new DateTime(2026, 12, 9, 12, 0, 0), Clock));
        Assert.False(PlannedTime.IsValid(new DateTime(2026, 12, 10, 11, 59, 0), Clock));
        Assert.True(PlannedTime.IsValid(new DateTime(2026, 12, 10, 12, 0, 0), Clock));
        Assert.True(PlannedTime.IsValid(new DateTime(2026, 12, 11, 8, 0, 0), Clock));
        Assert.True(PlannedTime.IsValid(null, Clock));
        Assert.Equal("2026-12-10T12:00", PlannedTime.Min(Clock));
    }

    private static Dictionary<string, string> Form(string departure) => new()
    {
        ["MerchantId"] = "2", ["Origin"] = "TRMRS", ["Destination"] = "AZBAK", ["Shipper"] = "A", ["Consignee"] = "B", ["Cargo"] = "Koli",
        ["Pieces"] = "1", ["WeightKg"] = "100", ["FreeDays"] = "2", ["EquipmentKind"] = "Wagon", ["Wagons"] = "W-1",
        ["PlannedDeparture"] = departure
    };

    [Fact]
    public async Task Rail_Form_With_Yesterday_Shows_Error_And_Saves_Nothing()
    {
        var host = await FreightWebHost.StartAsync("scale");
        var before = host.Db.Shipments.Count();

        var (status, html, _) = await host.PostFormAsync("/Demiryolu/Yeni", "/Demiryolu/Yeni", "Admin", null, Form("2026-12-09T10:00"));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Planlı zaman geçmişte olamaz.", html);
        Assert.Equal(before, host.Db.Shipments.Count());
    }

    [Fact]
    public async Task Rail_Form_Has_Min_And_Accepts_Future()
    {
        var host = await FreightWebHost.StartAsync("scale");
        var (_, page, _) = await host.GetAsync("/Demiryolu/Yeni", "Admin");
        Assert.Contains("name=\"PlannedDeparture\" type=\"datetime-local\" min=\"2026-12-10T12:00\"", page);

        var (status, _, res) = await host.PostFormAsync("/Demiryolu/Yeni", "/Demiryolu/Yeni", "Admin", null, Form("2026-12-12T10:00"));

        Assert.Equal(HttpStatusCode.Redirect, status);
        Assert.StartsWith("/Demiryolu?ref=", res.Headers.Location!.OriginalString);
    }
}
