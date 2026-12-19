using System.Net;
using KuryeOps.Tests.Freight;
using KuryeOps.Tests.Screens;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Freight;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Tests.Tur3;

/// <summary>Madde 8: firma kullanıcısı kendi sevkiyatını ilerletir, son adımı geri alır, demiryolu durak zamanlarını düzenler; denetim kaydı; başka firma bulunamaz.</summary>
public class StaffAdvanceTests
{
    private static async Task<(FreightWebHost Host, string Ref, int Id)> SeaAsync()
    {
        var host = await FreightWebHost.StartAsync();
        var created = await FreightTestDb.Service(host.Db).CreateAsync(FreightTestDb.SeaRequest(), 1);
        return (host, created.ReferenceNo, created.ShipmentId);
    }

    [Fact]
    public async Task Staff_marks_next_step_and_audit_is_written()
    {
        var (host, reference, id) = await SeaAsync();
        var page = $"/Deniz?ref={Uri.EscapeDataString(reference)}";
        var (status, html, _) = await host.PostFormAsync(page, $"/yuk/sea/{Uri.EscapeDataString(reference)}/tas", Roles.MerchantStaff, 1, new() { ["Code"] = "BKG" });
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("data-ms=\"BKG\" data-status=\"Actual\"", html);
        Assert.Contains("data-undo", html);
        Assert.True(await host.Db.AuditLogs.AnyAsync(a => a.EntityName == "Shipment" && a.EntityId == reference && a.ActionName == "Kilometre taşı işaretlendi"));

        (status, _, _) = await host.PostFormAsync(page, $"/yuk/sea/{Uri.EscapeDataString(reference)}/tas", Roles.MerchantStaff, 2, new() { ["Code"] = "EMP" });
        Assert.Equal(HttpStatusCode.NotFound, status);                      // başka firma
        Assert.Equal(1, await host.Db.ShipmentMilestones.CountAsync(m => m.ShipmentId == id && m.Status == "Actual"));
    }

    [Fact]
    public async Task Undo_reverts_one_step_but_not_delivered()
    {
        var (host, reference, id) = await SeaAsync();
        var svc = FreightTestDb.Service(host.Db);
        foreach (var c in new[] { "BKG", "EMP", "GTI", "LOD", "DEP" })
            await svc.RecordMilestoneAsync(id, c, MilestoneSource.Manual, Roles.MerchantStaff, "u", null, null);
        var page = $"/Deniz?ref={Uri.EscapeDataString(reference)}";
        var undo = $"/yuk/sea/{Uri.EscapeDataString(reference)}/geri-al";
        var (status, html, _) = await host.PostFormAsync(page, undo, Roles.MerchantStaff, 1, []);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("data-ms=\"DEP\" data-status=\"Planned\"", html);
        host.Db.ChangeTracker.Clear();
        Assert.Equal(ShipmentStatuses.Booked, (await host.Db.Shipments.SingleAsync(s => s.ShipmentId == id)).Status);
        Assert.True(await host.Db.AuditLogs.AnyAsync(a => a.ActionName == "Kilometre taşı geri alındı" && a.EntityId == reference));
        (status, _, _) = await host.PostFormAsync(page, undo, Roles.MerchantStaff, 2, []);
        Assert.Equal(HttpStatusCode.NotFound, status);

        var s = await host.Db.Shipments.SingleAsync(x => x.ShipmentId == id);
        s.Status = ShipmentStatuses.Delivered;
        await host.Db.SaveChangesAsync();
        (status, _, _) = await host.PostFormAsync(page, undo, Roles.MerchantStaff, 1, []);
        Assert.Equal(HttpStatusCode.Forbidden, status);
    }

    [Fact]
    public async Task Rail_stop_times_are_editable_but_not_in_future()
    {
        var host = await FreightWebHost.StartAsync();
        var created = await FreightTestDb.Service(host.Db).CreateAsync(FreightTestDb.RailRequest(), 1);
        var reference = Uri.EscapeDataString(created.ReferenceNo);
        var legs = await host.Db.ShipmentLegs.Where(l => l.ShipmentId == created.ShipmentId).OrderBy(l => l.Seq).ToListAsync();
        Assert.True(legs.Count >= 2);
        var page = $"/Demiryolu?ref={reference}";
        var (status, _, _) = await host.PostFormAsync(page, $"/yuk/rail/{reference}/durak", Roles.MerchantStaff, 1,
            new() { ["Seq"] = "1", ["Arrival"] = "2026-12-10T08:00", ["Departure"] = "2026-12-10T09:30" });
        Assert.Equal(HttpStatusCode.OK, status);
        host.Db.ChangeTracker.Clear();
        var updated = await host.Db.ShipmentLegs.Where(l => l.ShipmentId == created.ShipmentId).OrderBy(l => l.Seq).ToListAsync();
        Assert.Equal(new DateTime(2026, 12, 10, 5, 0, 0), updated[0].ActualArrival);          // İstanbul 08:00 = 05:00 UTC
        Assert.Equal(new DateTime(2026, 12, 10, 6, 30, 0), updated[1].ActualDeparture);

        (status, _, _) = await host.PostFormAsync(page, $"/yuk/rail/{reference}/durak", Roles.MerchantStaff, 1,
            new() { ["Seq"] = "1", ["Arrival"] = "2026-12-11T08:00" });
        Assert.Equal(HttpStatusCode.BadRequest, status);
        (status, _, _) = await host.PostFormAsync(page, $"/yuk/rail/{reference}/durak", Roles.MerchantStaff, 2,
            new() { ["Seq"] = "1", ["Arrival"] = "2026-12-10T08:00" });
        Assert.Equal(HttpStatusCode.NotFound, status);
    }
}
