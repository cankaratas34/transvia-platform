using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Sla;

namespace KuryeOps.Tests;

public class SlaEvaluatorTests
{
    private static readonly DateTime Created = new(2026, 12, 9, 10, 0, 0);
    private static readonly DateTime Promised = Created.AddMinutes(45);
    private const int Warn = 30;

    [Fact]
    public void Late_When_Eta_After_Promised() =>
        Assert.Equal(SlaLevel.Late, SlaEvaluator.Evaluate(Created.AddMinutes(20), Created, Promised, Promised.AddMinutes(1), Warn));

    [Fact]
    public void Late_When_Promised_Time_Already_Passed() =>
        Assert.Equal(SlaLevel.Late, SlaEvaluator.Evaluate(Promised.AddMinutes(1), Created, Promised, Promised.AddMinutes(-5), Warn));

    [Fact]
    public void Risk_When_Elapsed_Exceeds_Warn() =>
        // Varış söz verilen zamandan önce ama oluşturmadan varışa geçen süre uyarı eşiğini aşıyor.
        Assert.Equal(SlaLevel.Risk, SlaEvaluator.Evaluate(Created.AddMinutes(20), Created, Promised, Created.AddMinutes(40), Warn));

    [Fact]
    public void OnTime_Otherwise() =>
        Assert.Equal(SlaLevel.OnTime, SlaEvaluator.Evaluate(Created.AddMinutes(10), Created, Promised, Created.AddMinutes(25), Warn));

    [Fact]
    public void Delivered_Order_Is_Never_Late_Level() =>
        // Teslim edilmiş sipariş canlı izlemede risk taşımaz (geç teslim, raporda MetPromise ile ölçülür).
        Assert.Equal(SlaLevel.OnTime, SlaEvaluator.Evaluate(Promised.AddHours(3), Created, Promised, null, Warn, deliveredAt: Promised.AddMinutes(30)));

    [Fact]
    public void Midnight_Crossing_Promised_Time()
    {
        var created = new DateTime(2026, 12, 9, 23, 50, 0);
        var promised = created.AddMinutes(45);   // 00:35, ertesi gün
        Assert.Equal(SlaLevel.OnTime, SlaEvaluator.Evaluate(created.AddMinutes(15), created, promised, created.AddMinutes(25), Warn));
        Assert.Equal(SlaLevel.Late, SlaEvaluator.Evaluate(promised.AddMinutes(2), created, promised, null, Warn));
    }

    [Theory]
    [InlineData(10, SlaLevel.OnTime)]
    [InlineData(31, SlaLevel.Risk)]
    [InlineData(46, SlaLevel.Late)]
    public void Missing_Eta_Falls_Back_To_Elapsed(int minutes, SlaLevel expected) =>
        Assert.Equal(expected, SlaEvaluator.Evaluate(Created.AddMinutes(minutes), Created, Promised, null, Warn));

    [Theory]
    [InlineData(44, true)]
    [InlineData(45, true)]
    [InlineData(46, false)]
    public void MetPromise_Compares_Delivery_With_Promise(int minutes, bool met) =>
        Assert.Equal(met, SlaEvaluator.MetPromise(Created.AddMinutes(minutes), Promised));
}

public class SlaMonitorTests
{
    private static readonly DateTime Created = new(2026, 12, 9, 10, 0, 0);

    private static Web.Data.KuryeOpsDbContext Seed(string status = "OnTheWay")
    {
        var db = TestDb.Create();
        TestDb.SeedOrderScenario(db, status);   // SLA: hedef 30, uyarı 20 (express)
        var order = db.Orders.Single();
        order.CreatedAt = Created;
        order.PromisedAt = Created.AddMinutes(30);
        db.IncidentTypes.AddRange(
            new IncidentType { IncidentTypeId = 1, TypeName = "SLA riski", Code = "SLA_RISK" },
            new IncidentType { IncidentTypeId = 2, TypeName = "SLA gecikmesi", Code = "SLA_LATE" },
            new IncidentType { IncidentTypeId = 3, TypeName = "Hasar", Code = "DAMAGED" });
        db.Deliveries.Add(new Delivery { DeliveryId = 1, OrderId = 1, Status = status });
        db.SaveChanges();
        return db;
    }

    private static Task<SlaScanResult> Scan(Web.Data.KuryeOpsDbContext db, int minutesAfterCreate) =>
        new SlaMonitor(db, new FixedTime(Created.AddMinutes(minutesAfterCreate))).ScanAsync(default);

    [Fact]
    public async Task Monitor_Creates_One_Incident_Per_Level()
    {
        using var db = Seed();

        await Scan(db, 5);
        Assert.Empty(db.Incidents);

        var risk = await Scan(db, 25);
        await Scan(db, 26);
        Assert.Equal(1, risk.Opened);
        var only = Assert.Single(db.Incidents);
        Assert.Equal(("SLA_RISK", "Open", 1), (db.IncidentTypes.Find(only.IncidentTypeId)!.Code, only.Status, (int?)only.DeliveryId ?? 0));

        await Scan(db, 31);
        await Scan(db, 40);
        Assert.Equal(["SLA_LATE", "SLA_RISK"], db.Incidents.Select(i => i.IncidentType.Code).OrderBy(c => c));
        Assert.Equal("High", db.Incidents.Single(i => i.IncidentType.Code == "SLA_LATE").Severity);
    }

    [Fact]
    public async Task Monitor_Closes_Incidents_When_Delivered()
    {
        using var db = Seed();
        db.Incidents.Add(new Incident { OrderId = 1, IncidentTypeId = 3, Severity = "Low", Status = "Open", CreatedAt = Created });
        db.SaveChanges();
        await Scan(db, 35);
        Assert.Equal(2, db.Incidents.Count(i => i.Status == "Open"));

        db.Orders.Single().OrderStatusId = TestDb.StatusId(db, "Delivered");
        db.SaveChanges();
        var result = await Scan(db, 50);

        Assert.Equal(1, result.Closed);
        var sla = db.Incidents.Single(i => i.IncidentTypeId != 3);
        Assert.Equal("Resolved", sla.Status);
        Assert.Equal(Created.AddMinutes(50), sla.ResolvedAt);
        // SLA dışı olaylara dokunulmaz.
        Assert.Equal("Open", db.Incidents.Single(i => i.IncidentTypeId == 3).Status);
        Assert.Equal(0, await new SlaMonitor(db, new FixedTime(Created.AddMinutes(51))).OpenCountAsync(default));
    }

    [Fact]
    public async Task Monitor_Ignores_Orders_Not_Yet_Open_Or_Without_Sla_Types()
    {
        using var db = Seed("Cancelled");
        await Scan(db, 120);
        Assert.Empty(db.Incidents);
    }
}
