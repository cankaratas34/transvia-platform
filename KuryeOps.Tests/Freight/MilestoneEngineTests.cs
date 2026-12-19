using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Freight;
using KuryeOps.Web.Services.Webhooks;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Tests.Freight;

public class MilestoneEngineTests
{
    private static async Task<(Web.Data.KuryeOpsDbContext Db, ShipmentService Svc, int Id)> SeaAsync(IWebhookDispatcher? hooks = null)
    {
        var db = FreightTestDb.Create();
        var svc = FreightTestDb.Service(db, hooks);
        var s = await svc.CreateAsync(FreightTestDb.SeaRequest(), merchantId: 1);
        return (db, svc, s.ShipmentId);
    }

    private static Task<MilestoneResult> Dispatcher(ShipmentService svc, int id, string code) =>
        svc.RecordMilestoneAsync(id, code, MilestoneSource.Manual, Roles.Dispatcher, "u-dispatch", null, null);

    [Fact]
    public async Task Create_builds_one_planned_row_per_template_and_tracking_token()
    {
        var (db, _, id) = await SeaAsync();
        var s = await db.Shipments.Include(x => x.ShipmentMilestones).Include(x => x.ShipmentLegs).SingleAsync(x => x.ShipmentId == id);
        Assert.Equal(11, s.ShipmentMilestones.Count);
        Assert.All(s.ShipmentMilestones, m => Assert.Equal("Planned", m.Status));
        Assert.Equal(64, s.TrackingToken.Length);
        Assert.Equal(3, s.ShipmentLegs.Count);      // Ambarlı → Pire → Valencia → Rotterdam
        Assert.StartsWith("BKG-", s.ReferenceNo);
        Assert.Equal("Booked", s.Status);
    }

    [Fact]
    public async Task Records_next_milestone_in_sequence()
    {
        var (db, svc, id) = await SeaAsync();
        Assert.Equal(MilestoneResult.Recorded, await Dispatcher(svc, id, "BKG"));
        Assert.Equal(MilestoneResult.Recorded, await Dispatcher(svc, id, "EMP"));

        var s = await db.Shipments.AsNoTracking().SingleAsync(x => x.ShipmentId == id);
        Assert.Equal(2, s.CurrentMilestoneSeq);
        var bkg = await db.ShipmentMilestones.AsNoTracking().SingleAsync(m => m.ShipmentId == id && m.MilestoneTemplate.Code == "BKG");
        Assert.Equal("Actual", bkg.Status);
        Assert.Equal("Manual", bkg.Source);
        Assert.Equal("u-dispatch", bkg.RecordedByUserId);
        Assert.Equal(FreightTestDb.Now, bkg.ActualAt);
    }

    [Fact]
    public async Task Rejects_out_of_order()
    {
        var (db, svc, id) = await SeaAsync();
        Assert.Equal(MilestoneResult.OutOfOrder, await Dispatcher(svc, id, "GTI"));   // BKG, EMP atlanamaz
        Assert.Equal(0, (await db.Shipments.AsNoTracking().SingleAsync(x => x.ShipmentId == id)).CurrentMilestoneSeq);
        Assert.Equal(0, await db.ShipmentMilestones.CountAsync(m => m.ShipmentId == id && m.Status == "Actual"));
    }

    [Fact]
    public async Task Second_identical_call_returns_AlreadyRecorded_without_duplicate_row()
    {
        var (db, svc, id) = await SeaAsync();
        Assert.Equal(MilestoneResult.Recorded, await Dispatcher(svc, id, "BKG"));
        Assert.Equal(MilestoneResult.AlreadyRecorded, await Dispatcher(svc, id, "BKG"));
        Assert.Equal(11, await db.ShipmentMilestones.CountAsync(m => m.ShipmentId == id));
        Assert.Equal(1, await db.ShipmentMilestones.CountAsync(m => m.ShipmentId == id && m.Status == "Actual"));
    }

    [Fact]
    public async Task Concurrent_tab_with_stale_state_gets_Conflict()
    {
        // İki sekme aynı anda: ikinci bağlam sevkiyatı ilk kayıttan ÖNCE okumuş gibi davranır.
        var name = Guid.NewGuid().ToString("N");
        var db1 = FreightTestDb.Create(name: name);
        var svc1 = FreightTestDb.Service(db1);
        var id = (await svc1.CreateAsync(FreightTestDb.SeaRequest(), 1)).ShipmentId;

        var db2 = TestDb.Create(name);
        // İkinci sekme sevkiyatı ve taşları ilk kayıttan önce okudu (izlenen nesneler eski kalır).
        await db2.Shipments.SingleAsync(x => x.ShipmentId == id);
        await db2.ShipmentMilestones.Include(m => m.MilestoneTemplate).Where(m => m.ShipmentId == id).ToListAsync();
        Assert.Equal(MilestoneResult.Recorded, await Dispatcher(svc1, id, "BKG"));

        var svc2 = FreightTestDb.Service(db2);
        Assert.Equal(MilestoneResult.Conflict, await Dispatcher(svc2, id, "BKG"));
        Assert.Equal(1, await TestDb.Create(name).ShipmentMilestones.CountAsync(m => m.ShipmentId == id && m.Status == "Actual"));
    }

    [Fact]
    public async Task Merchant_staff_can_record_in_order_only()
    {
        // TUR3 madde 8: firma kullanıcısı kendi sevkiyatını ilerletir; sıra atlanmaz.
        var (db, svc, id) = await SeaAsync();
        Assert.Equal(MilestoneResult.OutOfOrder,
            await svc.RecordMilestoneAsync(id, "GTI", MilestoneSource.Manual, Roles.MerchantStaff, "u-staff", null, null));
        Assert.Equal(MilestoneResult.Recorded,
            await svc.RecordMilestoneAsync(id, "BKG", MilestoneSource.Manual, Roles.MerchantStaff, "u-staff", null, null));
        Assert.Equal(1, await db.ShipmentMilestones.CountAsync(m => m.ShipmentId == id && m.Status == "Actual"));
    }

    [Fact]
    public async Task Auto_source_cannot_record_manual_milestone()
    {
        var (_, svc, id) = await SeaAsync();
        Assert.Equal(MilestoneResult.NotAllowed,
            await svc.RecordMilestoneAsync(id, "BKG", MilestoneSource.Auto, Roles.System, null, null, null));
    }

    [Fact]
    public async Task Unknown_code_and_missing_shipment()
    {
        var (_, svc, id) = await SeaAsync();
        Assert.Equal(MilestoneResult.UnknownCode, await Dispatcher(svc, id, "XYZ"));
        Assert.Equal(MilestoneResult.NotFound, await Dispatcher(svc, 9999, "BKG"));
    }

    [Fact]
    public async Task Recording_departure_marks_leg_ActualDeparture()
    {
        var (db, svc, id) = await SeaAsync();
        foreach (var c in new[] { "BKG", "EMP", "GTI", "LOD", "DEP" })
            Assert.Equal(MilestoneResult.Recorded, await Dispatcher(svc, id, c));

        var legs = await db.ShipmentLegs.AsNoTracking().Where(l => l.ShipmentId == id).OrderBy(l => l.Seq).ToListAsync();
        Assert.Equal(FreightTestDb.Now, legs[0].ActualDeparture);
        Assert.Null(legs[1].ActualDeparture);
        Assert.Equal("InTransit", (await db.Shipments.AsNoTracking().SingleAsync(x => x.ShipmentId == id)).Status);
    }

    [Fact]
    public async Task Port_call_not_on_route_is_skipped_at_creation()
    {
        var db = FreightTestDb.Create();
        var svc = FreightTestDb.Service(db);
        var req = FreightTestDb.SeaRequest() with { ViaCodes = ["GRPIR"] };    // Valencia yok
        var id = (await svc.CreateAsync(req, 1)).ShipmentId;
        var pc2 = await db.ShipmentMilestones.AsNoTracking().SingleAsync(m => m.ShipmentId == id && m.MilestoneTemplate.Code == "PC2");
        Assert.Equal("Skipped", pc2.Status);
    }

    [Fact]
    public async Task Recording_enqueues_shipment_webhook()
    {
        var hooks = new RecordingDispatcher();
        var (_, svc, id) = await SeaAsync(hooks);
        await Dispatcher(svc, id, "BKG");
        Assert.Contains((id, ShipmentService.MilestoneRecordedEvent, "BKG"), hooks.Shipments);
    }

    [Fact]
    public async Task Create_counts_quota_once()
    {
        var (db, svc, id) = await SeaAsync();
        await Dispatcher(svc, id, "BKG");
        Assert.Equal(1, (await db.UsageCounters.SingleAsync(c => c.MerchantId == 1)).OrderCount);
    }

    [Fact]
    public async Task Create_rejects_mode_not_in_plan()
    {
        var db = FreightTestDb.Create(plan: "growth");
        var svc = FreightTestDb.Service(db);
        var ex = await Assert.ThrowsAsync<FreightValidationException>(() => svc.CreateAsync(FreightTestDb.RailRequest(), 1));
        Assert.Equal(FreightErrors.ModeNotInPlan, ex.Code);
        Assert.Equal(0, await db.Shipments.CountAsync());
    }

    [Fact]
    public async Task Create_rejects_unknown_location_in_turkish()
    {
        var db = FreightTestDb.Create();
        var svc = FreightTestDb.Service(db);
        var ex = await Assert.ThrowsAsync<FreightValidationException>(() => svc.CreateAsync(FreightTestDb.SeaRequest() with { DestinationCode = "ZZZZZ" }, 1));
        Assert.Equal(FreightErrors.Validation, ex.Code);
        Assert.Contains("ZZZZZ", ex.Message);
    }

    [Fact]
    public async Task Rail_reconsignment_supersedes_cim_with_smgs()
    {
        var db = FreightTestDb.Create();
        var svc = FreightTestDb.Service(db);
        var id = (await svc.CreateAsync(FreightTestDb.RailRequest(), 1)).ShipmentId;
        foreach (var c in new[] { "CNT", "WGN", "DEP" })
            Assert.Equal(MilestoneResult.Recorded, await Dispatcher(svc, id, c));
        Assert.Equal(MilestoneResult.Recorded, await svc.RecordMilestoneAsync(id, "BRD", MilestoneSource.Auto, Roles.System, null, null, null));
        Assert.Equal(MilestoneResult.Recorded, await Dispatcher(svc, id, "RCN"));

        var docs = await db.ShipmentDocuments.AsNoTracking().Where(d => d.ShipmentId == id).ToListAsync();
        Assert.Equal(3, docs.Count(d => d.Kind == "CIM" && d.SupersededAt != null));
        Assert.Equal(3, docs.Count(d => d.Kind == "SMGS" && d.SupersededAt == null));
    }

    private sealed class RecordingDispatcher : IWebhookDispatcher
    {
        public List<(int, string, string?)> Shipments { get; } = [];
        public Task EnqueueAsync(int orderId, string eventType, CancellationToken ct) => Task.CompletedTask;
        public Task EnqueueShipmentAsync(int shipmentId, string eventType, string? milestoneCode, CancellationToken ct)
        {
            Shipments.Add((shipmentId, eventType, milestoneCode));
            return Task.CompletedTask;
        }
    }
}
