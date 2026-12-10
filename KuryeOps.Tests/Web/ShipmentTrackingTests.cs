using System.Net;
using KuryeOps.Tests.Freight;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Freight;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Tests.Screens;

public class ShipmentTrackingTests
{
    private const string Anonymous = "";

    private static async Task<(FreightWebHost Host, Shipment Shipment, Shipment Other)> Setup()
    {
        var host = await FreightWebHost.StartAsync();
        var svc = FreightTestDb.Service(host.Db);
        var s = await svc.CreateAsync(FreightTestDb.SeaRequest() with { InternalNote = "GIZLI-IC-NOT", ExternalRef = "SIP-GIZLI-99" }, 1);
        foreach (var c in new[] { "BKG", "EMP", "GTI", "LOD", "DEP" })
            await svc.RecordMilestoneAsync(s.ShipmentId, c, MilestoneSource.Manual, Roles.Dispatcher, "operator@kuryeops.local", c == "LOD" ? "TASIT-NOTU-GIZLI" : null, null);
        host.Db.ShipmentCharges.Add(new ShipmentCharge { ShipmentId = s.ShipmentId, Kind = "Demurrage", Amount = 987654m, Currency = "USD", AccruedAt = FreightTestDb.Now });
        await host.Db.SaveChangesAsync();
        var other = await svc.CreateAsync(FreightTestDb.AirRequest(), 2);
        return (host, s, other);
    }

    [Fact]
    public async Task Token_resolves_shipment_and_shows_milestones()
    {
        var (host, s, _) = await Setup();
        var (status, html, res) = await host.GetAsync($"/t/{s.TrackingToken}", Anonymous);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("data-mode=\"sea\"", html);
        Assert.Contains(s.ReferenceNo, html);
        Assert.Contains("MV Marmara Star", html);
        Assert.Contains("data-ms=\"DEP\" data-status=\"Actual\"", html);
        Assert.Contains("Pire limanı çağrısı", html);
        Assert.Contains("SİMÜLASYON", html);
        Assert.Contains("data-sheet-main", html);                    // mobilde alt çekmece
        Assert.DoesNotContain("href=\"/Deniz\"", html);              // müşteriye panel gezinmesi yok
        Assert.Contains("noindex", res.Headers.GetValues("X-Robots-Tag").Single());

        var (dataStatus, json, _) = await host.GetAsync($"/t/{s.TrackingToken}/data", Anonymous);
        Assert.Equal(HttpStatusCode.OK, dataStatus);
        Assert.Contains("\"route\"", json);
        Assert.Contains("\"progress\"", json);
    }

    [Fact]
    public async Task Page_never_contains_charges_internal_notes_or_other_shipments()
    {
        var (host, s, other) = await Setup();
        foreach (var path in new[] { $"/t/{s.TrackingToken}", $"/t/{s.TrackingToken}/data" })
        {
            var (_, body, _) = await host.GetAsync(path, Anonymous);
            foreach (var secret in new[] { "GIZLI-IC-NOT", "SIP-GIZLI-99", "TASIT-NOTU-GIZLI", "987654", "987.654", "USD", "emuraj",
                         "operator@kuryeops.local", other.ReferenceNo, other.TrackingToken, "Moda Kitabevi", "Rotterdam Boekhandel", "Kitap", "KO-2641-0093" })
                Assert.DoesNotContain(secret, body);
            Assert.DoesNotContain("data-mark", body);
            Assert.DoesNotContain("/yuk/", body);
        }
    }

    [Fact]
    public async Task Unknown_token_gets_404_with_generic_message()
    {
        var (host, s, _) = await Setup();
        var unknown = new string('a', 64);
        var (status, html, _) = await host.GetAsync($"/t/{unknown}", Anonymous);
        Assert.Equal(HttpStatusCode.NotFound, status);
        Assert.Contains("Takip bağlantısı bulunamadı", html);
        var (badStatus, badHtml, _) = await host.GetAsync("/t/bozuk-token", Anonymous);
        Assert.Equal(HttpStatusCode.NotFound, badStatus);
        Assert.Equal(html, badHtml);                                  // bozuk ve bilinmeyen aynı yanıt

        host.Db.Shipments.Single(x => x.ShipmentId == s.ShipmentId).Status = ShipmentStatuses.Cancelled;
        await host.Db.SaveChangesAsync();
        (status, _, _) = await host.GetAsync($"/t/{s.TrackingToken}", Anonymous);
        Assert.Equal(HttpStatusCode.NotFound, status);
    }
}
