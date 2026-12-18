using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Controllers;
using KuryeOps.Web.Data;
using KuryeOps.Web.Infrastructure;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services;
using KuryeOps.Web.Services.Demo;
using KuryeOps.Web.Services.Notifications;
using KuryeOps.Web.Services.Orders;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace KuryeOps.Tests;

public class IncidentSimulatorTests
{
    private static DateTime Ten => new(2026, 12, 9, 10, 0, 0);

    private sealed class Links : ITrackingLinks
    {
        public string For(string token) => "http://test/t/" + token;
    }

    private static (IncidentSimulator Sim, TrafficService Traffic, TrafficCongestions Congestions) Create(KuryeOpsDbContext db, FixedTime clock)
    {
        var congestions = new TrafficCongestions(clock);
        var traffic = new TrafficService(db, new MemoryCache(new MemoryCacheOptions()), congestions);
        var sim = new IncidentSimulator(db, new CourierAssignmentService(db, clock), new NotificationService(db, new Links(), clock),
            congestions, new SimulatedBreakdowns(), new CourierSimulationOptions(), new DemoDataService(db, clock, NullLogger<DemoDataService>.Instance),
            clock, NullLogger<IncidentSimulator>.Instance);
        return (sim, traffic, congestions);
    }

    [Fact]
    public async Task Congestion_Raises_Eta_Then_Expires()
    {
        var clock = new FixedTime(Ten);
        using var db = TestDb.Create();
        db.Zones.Add(new Zone { ZoneId = 1, ZoneName = "Kadıköy", City = "İstanbul", IsActive = true, TrafficFactor = 1.2m });
        db.SaveChanges();
        var (sim, traffic, _) = Create(db, clock);
        var hour = Ten.TimeOfDay.TotalHours;

        var before = traffic.Estimate(6, 30, await traffic.GetFactorAsync(1, hour));
        var started = await sim.StartCongestionAsync(1);
        var during = traffic.Estimate(6, 30, await traffic.GetFactorAsync(1, hour));
        var otherHour = await traffic.GetFactorAsync(1, 18);          // saat kaydırıcısıyla bakılan başka saat etkilenmez
        clock.Advance(TimeSpan.FromMinutes(11));
        var after = traffic.Estimate(6, 30, await traffic.GetFactorAsync(1, Ten.AddMinutes(11).TimeOfDay.TotalHours));

        Assert.NotNull(started);
        Assert.Equal(Ten.AddMinutes(10), started!.ExpiresAt);
        Assert.Equal(1.2m, before.Factor);
        Assert.Equal(2.16m, during.Factor);                          // 1,2 × 1,8
        Assert.True(during.TotalMinutes > before.TotalMinutes);
        Assert.Equal(1.2m, otherHour);
        Assert.Equal(before.TotalMinutes, after.TotalMinutes);       // süre dolunca eski hali
        Assert.Null(await sim.StartCongestionAsync(42));             // olmayan bölge
    }

    /// <summary>
    /// SQL Server'daki CK_Deliveries_Courier ve CK_Deliveries_Times kısıtları bellek içi veritabanında yoktur; burada taklit edilir:
    /// kuryesiz teslimat yalnızca Created/Preparing/Packed/Cancelled durumunda olabilir; teslim alma ve teslim, atamadan önce olamaz.
    /// </summary>
    private sealed class CourierCheckConstraint : Microsoft.EntityFrameworkCore.Diagnostics.SaveChangesInterceptor
    {
        private static readonly string[] Unassigned = ["Created", "Preparing", "Packed", "Cancelled"];

        public override ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int>> SavingChangesAsync(
            Microsoft.EntityFrameworkCore.Diagnostics.DbContextEventData eventData,
            Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            foreach (var e in eventData.Context!.ChangeTracker.Entries<Delivery>())
                if (e.State is Microsoft.EntityFrameworkCore.EntityState.Added or Microsoft.EntityFrameworkCore.EntityState.Modified
                    && e.Entity.CourierId is null && !Unassigned.Contains(e.Entity.Status))
                    throw new InvalidOperationException($"CK_Deliveries_Courier: {e.Entity.Status} durumundaki teslimat kuryesiz kaydedilemez.");
            foreach (var e in eventData.Context!.ChangeTracker.Entries<Delivery>())
                if (e.Entity is { AssignedAt: { } assigned } d && (d.PickedUpAt < assigned || d.DeliveredAt < assigned))
                    throw new InvalidOperationException("CK_Deliveries_Times: teslim alma/teslim zamanı atama zamanından önce olamaz.");
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    private static KuryeOpsDbContext CheckedDb()
    {
        var options = new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<KuryeOpsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"), o => o.EnableNullChecks(false))
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .AddInterceptors(new CourierCheckConstraint())
            .Options;
        return new KuryeOpsDbContext(options);
    }

    /// <summary>KO-1 (Kuryeye atandı) ve KO-2 (Yolda) arızalanacak kurye 10'da. İstenirse kurye 11 aday.</summary>
    private static KuryeOpsDbContext Seeded(FixedTime clock, bool withCandidate)
    {
        var db = CheckedDb();
        TestDb.SeedOrderScenario(db, "Assigned");
        db.Shifts.Add(new Shift { ShiftId = 1, ShiftName = "Sabah", StartTime = new TimeOnly(8, 0), EndTime = new TimeOnly(16, 0) });
        db.Orders.Add(new Order
        {
            OrderId = 2, OrderNo = "KO-2", CustomerId = 1, MerchantId = 1, DeliveryAddressId = 1, PackageTypeId = 1, SlaPolicyId = 1,
            OrderStatusId = TestDb.StatusId(db, "OnTheWay"), WeightKg = 1, CreatedAt = Ten.AddMinutes(-20), PromisedAt = Ten.AddMinutes(10),
            TrackingToken = new string('b', 64), RowVersion = new byte[8]
        });
        db.SaveChanges();
        AddCourier(db, clock, 10, "Emre Kaya", "Busy");
        if (withCandidate) AddCourier(db, clock, 11, "Seda Tunç", "Available");
        db.Deliveries.Add(new Delivery { DeliveryId = 1, OrderId = 1, CourierId = 10, Status = "Assigned", AssignedAt = Ten.AddMinutes(-5) });
        db.Deliveries.Add(new Delivery { DeliveryId = 2, OrderId = 2, CourierId = 10, Status = "OnTheWay", AssignedAt = Ten.AddMinutes(-15), PickedUpAt = Ten.AddMinutes(-10) });
        db.SaveChanges();
        return db;
    }

    private static void AddCourier(KuryeOpsDbContext db, FixedTime clock, int id, string name, string status)
    {
        var courier = new Courier { CourierId = id, FullName = name, Phone = "0532" + id, MaxActiveOrders = 4, Status = status, IsActive = true, HireDate = new DateOnly(2025, 1, 1) };
        courier.Zones.Add(db.Zones.Find(1)!);
        db.Couriers.Add(courier);
        db.CourierShifts.Add(new CourierShift { CourierId = id, ShiftId = 1, ShiftDate = DateOnly.FromDateTime(clock.GetLocalNow().DateTime) });
        db.SaveChanges();
    }

    private static string StatusOf(KuryeOpsDbContext db, int orderId) =>
        db.Orders.Where(o => o.OrderId == orderId).Select(o => o.OrderStatus.Code).Single();

    [Fact]
    public async Task Breakdown_Reassigns_Active_Deliveries()
    {
        var clock = new FixedTime(Ten);
        using var db = Seeded(clock, withCandidate: true);
        var (sim, _, _) = Create(db, clock);

        var result = await sim.BreakdownAsync(10, "Demo: admin");

        Assert.NotNull(result);
        Assert.Equal(2, result!.Reassigned);
        Assert.Equal(0, result.Stranded);
        Assert.Equal("Offline", db.Couriers.Find(10)!.Status);
        Assert.All(db.Deliveries.Where(d => d.DeliveryId <= 2).ToList(), d => Assert.Equal(11, d.CourierId));
        Assert.Equal("Assigned", StatusOf(db, 1));                    // aşama değişmez, yalnızca kurye
        Assert.Equal("OnTheWay", StatusOf(db, 2));
        var events = db.DeliveryEvents.Where(e => e.Note!.StartsWith("Kurye değişti")).ToList();
        Assert.Equal(2, events.Count);
        Assert.Contains("Emre Kaya → Seda Tunç", events[0].Note);
        var sms = db.Notifications.Where(n => n.Title == NotificationService.CourierChangedTitle).ToList();
        Assert.Equal(2, sms.Count);                                   // müşteriye her sipariş için bildirim
        Assert.Contains("Seda", sms[0].Body);
        Assert.Empty(db.Incidents);
    }

    [Fact]
    public async Task Breakdown_With_No_Candidate_Opens_Incident_And_Keeps_Orders()
    {
        var clock = new FixedTime(Ten);
        using var db = Seeded(clock, withCandidate: false);
        var (sim, _, _) = Create(db, clock);
        var ordersBefore = db.Orders.Count();

        var result = await sim.BreakdownAsync(10, "Demo: admin");

        Assert.Equal(2, result!.Stranded);
        Assert.Equal(ordersBefore, db.Orders.Count());               // sipariş kaybolmaz
        Assert.Equal("Packed", StatusOf(db, 1));
        Assert.Equal("Packed", StatusOf(db, 2));
        Assert.All(db.Deliveries.Where(d => d.DeliveryId <= 2).ToList(), d => { Assert.Null(d.CourierId); Assert.Equal("Packed", d.Status); });
        var incidents = db.Incidents.ToList();
        Assert.Equal(2, incidents.Count);
        Assert.All(incidents, i => { Assert.Equal("Open", i.Status); Assert.Equal(10, i.CourierId); });
        Assert.Equal(IncidentSimulator.BreakdownCode, db.IncidentTypes.Find(incidents[0].IncidentTypeId)!.Code);
        Assert.Empty(db.Notifications.Where(n => n.Title == NotificationService.CourierChangedTitle));

        // Bekleyen sipariş, yeni kurye gelince her zamanki atama turunda alınır.
        AddCourier(db, clock, 12, "Okan Polat", "Available");
        Assert.Equal(12, await new CourierAssignmentService(db, clock).AssignAsync(1));
    }

    [Fact]
    public async Task Reset_Restores_Broken_Couriers_And_Clears_Congestion()
    {
        var clock = new FixedTime(Ten);
        using var db = Seeded(clock, withCandidate: true);
        db.Couriers.Add(new Courier { CourierId = 20, FullName = "Okan Polat", Phone = "053220", MaxActiveOrders = 4, Status = "Offline", IsActive = true, HireDate = new DateOnly(2025, 1, 1) });
        db.SaveChanges();
        var (sim, _, congestions) = Create(db, clock);
        await sim.StartCongestionAsync(1);
        await sim.BreakdownAsync(10, "Demo: admin");
        Assert.True((await sim.OverviewAsync()).Couriers.Single(c => c.CourierId == 10).Broken);

        await sim.ResetAsync();

        Assert.Empty(congestions.Active());
        Assert.NotEqual("Offline", db.Couriers.Find(10)!.Status);      // arızalı kurye geri döner
        Assert.Equal("Offline", db.Couriers.Find(20)!.Status);         // örnek veride zaten çevrimdışı olana dokunulmaz
        Assert.DoesNotContain((await sim.OverviewAsync()).Couriers, c => c.Broken);
    }

    [Fact]
    public async Task Speed_Accepts_Only_1_4_8()
    {
        var clock = new FixedTime(Ten);
        using var db = TestDb.Create();
        var options = new CourierSimulationOptions();
        var sim = new IncidentSimulator(db, new CourierAssignmentService(db, clock), new NullNotificationService(), new TrafficCongestions(clock),
            new SimulatedBreakdowns(), options, new DemoDataService(db, clock, NullLogger<DemoDataService>.Instance), clock, NullLogger<IncidentSimulator>.Instance);

        Assert.True(sim.SetSpeed(4));
        Assert.Equal(4, options.SpeedFactor);
        Assert.False(sim.SetSpeed(100));
        Assert.Equal(4, options.SpeedFactor);
        await Task.CompletedTask;
    }

    // ---------------------------------------------------------------- uç noktalar

    private sealed class AdminAuth(IOptionsMonitor<AuthenticationSchemeOptions> o, ILoggerFactory l, UrlEncoder e)
        : AuthenticationHandler<AuthenticationSchemeOptions>(o, l, e)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (Request.Headers["X-Test-Role"].ToString() is not { Length: > 0 } role) return Task.FromResult(AuthenticateResult.NoResult());
            var id = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "u1"), new Claim(ClaimTypes.Role, role)], "Test");
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(id), "Test")));
        }
    }

    private sealed class ThrowingSimulator : IIncidentSimulator
    {
        public Task<DemoControlOverview> OverviewAsync(CancellationToken ct = default) => throw new InvalidOperationException("çağrılmamalı");
        public Task<TrafficCongestions.Congestion?> StartCongestionAsync(int zoneId, CancellationToken ct = default) => throw new InvalidOperationException("çağrılmamalı");
        public Task<BreakdownResult?> BreakdownAsync(int courierId, string actor, CancellationToken ct = default) => throw new InvalidOperationException("çağrılmamalı");
        public bool SetSpeed(double factor) => throw new InvalidOperationException("çağrılmamalı");
        public Task ResetAsync(CancellationToken ct = default) => throw new InvalidOperationException("çağrılmamalı");
    }

    private static async Task<HttpClient> Client(string environment)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Services.AddAuthentication("Test").AddScheme<AuthenticationSchemeOptions, AdminAuth>("Test", null);
        builder.Services.AddAuthorization();
        builder.Services.AddKuryeOpsDevelopmentOnly(builder.Environment);
        builder.Services.AddControllersWithViews().AddApplicationPart(typeof(DemoControlController).Assembly);
        builder.Services.AddSingleton<IIncidentSimulator, ThrowingSimulator>();
        var app = builder.Build();
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
        await app.StartAsync();
        return app.GetTestClient();
    }

    public static TheoryData<string, string> Endpoints => new()
    {
        { "GET", "/DemoKontrol" },
        { "POST", "/DemoKontrol/trafik" },
        { "POST", "/DemoKontrol/ariza" },
        { "POST", "/DemoKontrol/hiz" },
        { "POST", "/DemoKontrol/sifirla" },
        { "POST", "/DemoKontrol/seed-yukle" },
        { "POST", "/Demo/Refresh" }
    };

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Endpoints_Are_404_In_Production(string method, string path)
    {
        var client = await Client("Production");
        foreach (var role in new[] { "", Roles.Admin })
        {
            var request = new HttpRequestMessage(new HttpMethod(method), path);
            if (role.Length > 0) request.Headers.Add("X-Test-Role", role);
            var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }
    }

    [Theory]
    [MemberData(nameof(Endpoints))]
    public async Task Endpoints_Exist_In_Development_For_Admin_Only(string method, string path)
    {
        var client = await Client("Development");

        var anonymous = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path));
        var dispatcher = new HttpRequestMessage(new HttpMethod(method), path);
        dispatcher.Headers.Add("X-Test-Role", Roles.Dispatcher);
        var forbidden = await client.SendAsync(dispatcher);

        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        if (method == "POST")
        {
            var admin = new HttpRequestMessage(HttpMethod.Post, path);
            admin.Headers.Add("X-Test-Role", Roles.Admin);
            Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(admin)).StatusCode);   // antiforgery'siz
        }
    }
}
