using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using KuryeOps.Tests.Freight;
using KuryeOps.Web.Api;
using KuryeOps.Web.Api.V1.Freight;
using KuryeOps.Web.Data;
using KuryeOps.Web.Infrastructure;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services;
using KuryeOps.Web.Services.Api;
using KuryeOps.Web.Services.Billing;
using KuryeOps.Web.Services.Freight;
using KuryeOps.Web.Services.Webhooks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;

namespace KuryeOps.Tests.Api;

public class ShipmentsApiTests
{
    private sealed class Links : ITrackingLinks
    {
        public string For(string token) => "http://test/t/" + token;
    }

    private sealed record Host(HttpClient Client, string DbName);

    private static async Task<Host> Start(string plan = "scale")
    {
        var name = Guid.NewGuid().ToString("N");
        using (var seed = TestDb.Create(name)) FreightTestDb.Seed(seed, plan);

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddControllers().AddApplicationPart(typeof(ShipmentsApiController).Assembly);
        builder.Services.AddDbContext<KuryeOpsDbContext>(o => o
            .UseInMemoryDatabase(name, x => x.EnableNullChecks(false))
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
        builder.Services.AddSingleton<TimeProvider>(new UtcFixedTime(FreightTestDb.Now));
        builder.Services.AddMemoryCache();
        builder.Services.AddScoped<IApiKeyService, ApiKeyService>();
        builder.Services.AddScoped<IPlanService, PlanService>();
        builder.Services.AddScoped<IFeatureGate, FeatureGate>();
        builder.Services.AddScoped<IQuotaService, QuotaService>();
        builder.Services.AddSingleton<MerchantRateLimiter>();
        builder.Services.AddScoped<PlanLimitFilter>();
        builder.Services.AddSingleton<ITrackingLinks, Links>();
        builder.Services.AddScoped<IWebhookDispatcher, NullWebhookDispatcher>();
        builder.Services.AddScoped<IShipmentService, ShipmentService>();
        builder.Services.AddScoped<IShipmentQueries, ShipmentQueries>();
        builder.Services.AddScoped<IPositionLookup, DbPositionLookup>();
        builder.Services.AddAuthentication()
            .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(ApiKeyAuthenticationHandler.SchemeName, null);
        builder.Services.AddAuthorization();
        var app = builder.Build();
        app.UseKuryeOpsStatusPages();
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();
        return new Host(app.GetTestClient(), name);
    }

    private static async Task<string> Key(Host h, int merchantId = 1, string? scopes = null)
    {
        using var db = TestDb.Create(h.DbName);
        var svc = new ApiKeyService(db, TimeProvider.System);
        var (_, raw) = scopes is null ? await svc.CreateAsync(merchantId, "test") : await svc.CreateAsync(merchantId, "test", ApiScopes.Parse(scopes));
        return raw;
    }

    private static HttpRequestMessage Req(HttpMethod m, string url, string key, object? body = null)
    {
        var r = new HttpRequestMessage(m, url);
        r.Headers.Add("X-Api-Key", key);
        if (body is not null) r.Content = JsonContent.Create(body);
        return r;
    }

    private static object SeaBody(string? reference = null) => new
    {
        mode = "sea", origin = "TRAMB", destination = "NLRTM", via = new[] { "GRPIR", "ESVLC" },
        shipper = "Moda Kitabevi A.Ş.", consignee = "Rotterdam Boekhandel", cargo = "Kitap", pieces = 22, weightKg = 14200, freeDays = 7,
        reference, equipment = new { kind = "Container40HC", number = "TCNU 4826157" }, transportRef = "IMO9811000",
        internalNote = "GİZLİ-NOT-123"
    };

    private static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    [Fact]
    public async Task Create_returns_201_with_tracking_url()
    {
        var h = await Start();
        var key = await Key(h);
        var r = await h.Client.SendAsync(Req(HttpMethod.Post, "/api/v1/shipments", key, SeaBody()));

        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        var body = await Json(r);
        Assert.StartsWith("http://test/t/", body.GetProperty("trackingUrl").GetString());
        Assert.Equal("sea", body.GetProperty("mode").GetString());
        Assert.Equal(11, body.GetProperty("milestones").GetArrayLength());
        Assert.Equal("BKG", body.GetProperty("nextMilestone").GetProperty("code").GetString());
        Assert.NotNull(r.Headers.Location);
    }

    [Fact]
    public async Task Growth_key_can_create_sea_but_Starter_key_gets_403_mode_not_in_plan()
    {
        var growth = await Start("growth");
        Assert.Equal(HttpStatusCode.Created, (await growth.Client.SendAsync(Req(HttpMethod.Post, "/api/v1/shipments", await Key(growth), SeaBody()))).StatusCode);

        var starter = await Start("starter");
        var r = await starter.Client.SendAsync(Req(HttpMethod.Post, "/api/v1/shipments", await Key(starter), SeaBody()));
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        Assert.Equal("application/problem+json", r.Content.Headers.ContentType?.MediaType);
        Assert.Equal("mode_not_in_plan", (await Json(r)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Get_for_mode_no_longer_in_plan_is_403()
    {
        var h = await Start("starter");     // paket düşürülmüş: eski deniz sevkiyatı duruyor
        using (var db = TestDb.Create(h.DbName))
        {
            db.Shipments.Add(new Shipment
            {
                ShipmentId = 50, MerchantId = 1, Mode = "sea", ReferenceNo = "BKG-OLD", TrackingToken = new string('c', 64),
                OriginLocationId = 1, DestinationLocationId = 4, Shipper = "a", Consignee = "b", CargoDescription = "c", Pieces = 1, WeightKg = 1,
                Status = "Booked", CreatedAt = FreightTestDb.Now, RowVersion = new byte[8]
            });
            db.SaveChanges();
        }
        var r = await h.Client.SendAsync(Req(HttpMethod.Get, "/api/v1/shipments/BKG-OLD", await Key(h)));
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        Assert.Equal("mode_not_in_plan", (await Json(r)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Milestone_post_twice_second_is_409()
    {
        var h = await Start();
        var key = await Key(h);
        await h.Client.SendAsync(Req(HttpMethod.Post, "/api/v1/shipments", key, SeaBody("BKG-T-2")));

        var first = await h.Client.SendAsync(Req(HttpMethod.Post, "/api/v1/shipments/BKG-T-2/milestones", key, new { code = "BKG", note = "ok" }));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(1, (await Json(first)).GetProperty("currentMilestoneSeq").GetInt32());

        var second = await h.Client.SendAsync(Req(HttpMethod.Post, "/api/v1/shipments/BKG-T-2/milestones", key, new { code = "BKG" }));
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal("milestone_conflict", (await Json(second)).GetProperty("code").GetString());

        var skip = await h.Client.SendAsync(Req(HttpMethod.Post, "/api/v1/shipments/BKG-T-2/milestones", key, new { code = "LOD" }));
        Assert.Equal(HttpStatusCode.Conflict, skip.StatusCode);

        using var db = TestDb.Create(h.DbName);
        Assert.Equal(1, db.ShipmentMilestones.Count(m => m.Shipment.ReferenceNo == "BKG-T-2" && m.Status == "Actual"));
        Assert.Equal("Api", db.ShipmentMilestones.Single(m => m.Shipment.ReferenceNo == "BKG-T-2" && m.Status == "Actual").Source);
    }

    [Fact]
    public async Task Missing_scope_gets_403()
    {
        var h = await Start();
        var readOnly = await Key(h, scopes: "shipments:read");
        var r = await h.Client.SendAsync(Req(HttpMethod.Post, "/api/v1/shipments", readOnly, SeaBody()));
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        Assert.Equal("scope_missing", (await Json(r)).GetProperty("code").GetString());

        var writer = await Key(h, scopes: "shipments:read shipments:write");
        await h.Client.SendAsync(Req(HttpMethod.Post, "/api/v1/shipments", writer, SeaBody("BKG-T-3")));
        var ms = await h.Client.SendAsync(Req(HttpMethod.Post, "/api/v1/shipments/BKG-T-3/milestones", writer, new { code = "BKG" }));
        Assert.Equal(HttpStatusCode.Forbidden, ms.StatusCode);
        Assert.Equal("scope_missing", (await Json(ms)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Legacy_key_without_scopes_cannot_use_shipments()
    {
        var h = await Start();
        var key = await Key(h);
        using (var db = TestDb.Create(h.DbName))
        {
            db.ApiKeys.Single().Scopes = null;   // gece-2 öncesi anahtar
            db.SaveChanges();
        }
        var r = await h.Client.SendAsync(Req(HttpMethod.Get, "/api/v1/shipments/YOK", key));
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);
        Assert.Equal("scope_missing", (await Json(r)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Other_merchants_shipment_gets_404()
    {
        var h = await Start();
        await h.Client.SendAsync(Req(HttpMethod.Post, "/api/v1/shipments", await Key(h, 1), SeaBody("BKG-T-4")));

        var other = await Key(h, 2);
        var r = await h.Client.SendAsync(Req(HttpMethod.Get, "/api/v1/shipments/BKG-T-4", other));
        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
        var none = await h.Client.SendAsync(Req(HttpMethod.Get, "/api/v1/shipments/BKG-YOK", other));
        Assert.Equal((await none.Content.ReadAsStringAsync()).Replace("BKG-YOK", ""), (await r.Content.ReadAsStringAsync()).Replace("BKG-T-4", ""));
        var ms = await h.Client.SendAsync(Req(HttpMethod.Post, "/api/v1/shipments/BKG-T-4/milestones", other, new { code = "BKG" }));
        Assert.Equal(HttpStatusCode.NotFound, ms.StatusCode);
    }

    [Fact]
    public async Task Validation_errors_are_422_in_turkish()
    {
        var h = await Start();
        var r = await h.Client.SendAsync(Req(HttpMethod.Post, "/api/v1/shipments", await Key(h), new { mode = "sea", origin = "TRAMB", destination = "XXXXX", shipper = "a", consignee = "b", cargo = "c", pieces = 1, weightKg = 1 }));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.StatusCode);
        Assert.Contains("Bilinmeyen konum kodu", (await Json(r)).GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Get_never_exposes_internal_note_or_charges()
    {
        var h = await Start();
        var key = await Key(h);
        await h.Client.SendAsync(Req(HttpMethod.Post, "/api/v1/shipments", key, SeaBody("BKG-T-5")));
        var text = await (await h.Client.SendAsync(Req(HttpMethod.Get, "/api/v1/shipments/BKG-T-5", key))).Content.ReadAsStringAsync();
        Assert.DoesNotContain("GİZLİ-NOT-123", text);
        Assert.DoesNotContain("internalNote", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("charge", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Position_endpoint_returns_latest_snapshot_with_source_badge()
    {
        var h = await Start();
        var key = await Key(h);
        await h.Client.SendAsync(Req(HttpMethod.Post, "/api/v1/shipments", key, SeaBody("BKG-T-6")));
        using (var db = TestDb.Create(h.DbName))
        {
            db.PositionSnapshots.Add(new PositionSnapshot { PositionSnapshotId = 1, TransportUnitId = 1, Lat = 38.1m, Lon = 25.2m, SpeedKmh = 30, Heading = 250, RecordedAt = FreightTestDb.Now, Source = "Sim" });
            db.SaveChanges();
        }
        var body = await Json(await h.Client.SendAsync(Req(HttpMethod.Get, "/api/v1/shipments/BKG-T-6/position", key)));
        Assert.Equal(38.1, body.GetProperty("lat").GetDouble(), 3);
        Assert.Equal("SİMÜLASYON", body.GetProperty("badge").GetString());
    }
}
