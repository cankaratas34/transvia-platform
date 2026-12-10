using System.Net;
using System.Text.Json;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Admin;
using KuryeOps.Web.Services.Api;
using KuryeOps.Web.Services.Billing;
using KuryeOps.Web.Services.MerchantPortal;
using KuryeOps.Web.Services.Webhooks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuryeOps.Tests;

/// <summary>Mağaza self-servis ekranı (Entegrasyonum): yalnızca kendi mağazası, yeniden gönderim, test olayı, paket sınırı.</summary>
public class MerchantPortalTests
{
    private static readonly DateTime Now = new(2026, 12, 10, 9, 0, 0);

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private static MerchantPortalService Service(KuryeOpsDbContext db) =>
        new(db, new ApiKeyService(db, new FixedTime(Now)), new FeatureGate(db, BillingTests.Plans(db)), BillingTests.Plans(db),
            new AuditService(db, new FixedTime(Now)), new FixedTime(Now));

    /// <summary>Mağaza 1 (Growth) ve mağaza 2 (Growth), her birinin bir webhook adresi ve birer başarısız gönderimi.</summary>
    private static KuryeOpsDbContext Seed(string plan = "growth")
    {
        var db = BillingTests.Seed(plan);
        db.Merchants.Add(new Merchant { MerchantId = 2, MerchantName = "Rakip Mağaza", ZoneId = 1, IsActive = true, SectorProfileId = 1 });
        db.Subscriptions.Add(new Subscription { MerchantId = 2, PlanId = 2, StartedAt = Now.AddMonths(-1), Status = "Active" });
        db.WebhookEndpoints.AddRange(
            new WebhookEndpoint { WebhookEndpointId = 1, MerchantId = 1, Url = "https://moda.test/hook", Secret = "sir-1", IsActive = true, CreatedAt = Now },
            new WebhookEndpoint { WebhookEndpointId = 2, MerchantId = 2, Url = "https://rakip.test/hook", Secret = "sir-2", IsActive = true, CreatedAt = Now });
        db.WebhookDeliveries.AddRange(
            new WebhookDelivery { WebhookDeliveryId = 10, WebhookEndpointId = 1, OrderId = 1, EventType = "order.status_changed",
                Payload = """{"eventId":"11111111-1111-1111-1111-111111111111","event":"order.status_changed","orderNo":"KO-1"}""",
                Attempts = 4, LastStatusCode = 500, LastError = "HTTP 500", CreatedAt = Now.AddHours(-1) },
            new WebhookDelivery { WebhookDeliveryId = 20, WebhookEndpointId = 2, OrderId = 1, EventType = "order.status_changed",
                Payload = """{"eventId":"22222222-2222-2222-2222-222222222222","event":"order.status_changed","orderNo":"KO-1"}""",
                Attempts = 4, LastStatusCode = 503, LastError = "HTTP 503", CreatedAt = Now.AddHours(-1) });
        db.SaveChanges();
        return db;
    }

    [Fact]
    public async Task Merchant_Sees_Only_Own_Deliveries()
    {
        using var db = Seed();
        var svc = Service(db);

        var mine = await svc.OverviewAsync(1);

        Assert.NotNull(mine);
        Assert.Equal([10L], mine.Deliveries.Select(d => d.Id));
        Assert.Equal(["https://moda.test/hook"], mine.Endpoints.Select(e => e.Url));
        Assert.Equal("11111111-1111-1111-1111-111111111111", mine.Deliveries[0].EventId);
        // Başka mağazanın gönderimi yeniden gönderilemez ve hiçbir şey yazılmaz.
        Assert.False(await svc.ResendAsync(1, 20));
        Assert.Equal(2, db.WebhookDeliveries.Count());
        // Başka mağazanın adresi devre dışı bırakılamaz.
        Assert.False(await svc.DeactivateWebhookAsync(1, 2));
        Assert.True(db.WebhookEndpoints.Find(2)!.IsActive);
    }

    [Fact]
    public async Task Resend_Creates_New_Attempt_With_Same_EventId()
    {
        using var db = Seed();

        Assert.True(await Service(db).ResendAsync(1, 10));

        var copy = db.WebhookDeliveries.Single(d => d.WebhookDeliveryId != 10 && d.WebhookDeliveryId != 20);
        var original = db.WebhookDeliveries.Find(10L)!;
        Assert.Equal(original.Payload, copy.Payload);                       // aynı eventId: mağaza tekrarı tanır
        Assert.Equal(original.WebhookEndpointId, copy.WebhookEndpointId);
        Assert.Equal(0, copy.Attempts);
        Assert.False(copy.Success);
        Assert.Equal(Now, copy.NextAttemptAt);                              // gönderici hemen dener
        Assert.Equal(4, original.Attempts);                                 // eski kayıt geçmiş olarak kalır
        Assert.Contains(db.AuditLogs, a => a.EntityName == "WebhookDelivery" && a.ActionName == "Resend");
    }

    [Fact]
    public async Task Test_Event_Is_Signed()
    {
        // Gönderici kendi kapsamında veritabanını yeniden açar: adlandırılmış InMemory veritabanı paylaşılır.
        var name = Guid.NewGuid().ToString("N");
        var services = new ServiceCollection();
        services.AddScoped(_ => TestDb.Create(name));
        var sp = services.BuildServiceProvider();
        using (var db = TestDb.Create(name))
        {
            TestDb.SeedOrderScenario(db);
            db.Plans.Add(new Plan { PlanId = 2, Code = "growth", PlanName = "Growth", MonthlyPriceUsd = 199, MonthlyOrderQuota = 10000, RequestsPerMinute = 120,
                OverageUsdPerOrder = 0.05m, FeaturesJson = """{"webhooks":true}""", IsActive = true });
            db.Subscriptions.Add(new Subscription { MerchantId = 1, PlanId = 2, StartedAt = Now.AddMonths(-1), Status = "Active" });
            db.WebhookEndpoints.Add(new WebhookEndpoint { WebhookEndpointId = 1, MerchantId = 1, Url = "https://moda.test/hook", Secret = "sir-1", IsActive = true, CreatedAt = Now });
            db.SaveChanges();
            Assert.Equal(1, await Service(db).SendTestEventAsync(1));
        }

        var handler = new FakeHttpHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
        await new WebhookSenderService(sp.GetRequiredService<IServiceScopeFactory>(), new Factory(handler), new FixedTime(Now), NullLogger<WebhookSenderService>.Instance)
            .RunOnceAsync(CancellationToken.None);

        var (request, body) = Assert.Single(handler.Calls);
        Assert.Equal(WebhookDispatcher.Sign("sir-1", body), request.Headers.GetValues(WebhookDispatcher.SignatureHeader).Single());
        Assert.Equal("order.test", request.Headers.GetValues("X-KuryeOps-Event").Single());
        using var json = JsonDocument.Parse(body);
        Assert.Equal("order.test", json.RootElement.GetProperty("event").GetString());
        Assert.True(Guid.TryParse(json.RootElement.GetProperty("eventId").GetString(), out _));
        using var check = TestDb.Create(name);
        var row = check.WebhookDeliveries.Single();
        Assert.Null(row.OrderId);                                           // gerçek sipariş yok
        Assert.True(row.Success);
    }

    [Fact]
    public async Task Starter_Cannot_Add_Webhook()
    {
        using var db = Seed("starter");

        var result = await Service(db).AddWebhookAsync(1, "https://moda.test/yeni", CancellationToken.None);

        Assert.False(result.Ok);
        Assert.Contains("Growth", result.Error);
        Assert.Null(result.Secret);
        Assert.DoesNotContain(db.WebhookEndpoints, e => e.Url == "https://moda.test/yeni");
    }

    [Fact]
    public async Task Growth_Adds_Webhook_And_Gets_Secret_Once()
    {
        using var db = Seed();

        var result = await Service(db).AddWebhookAsync(1, "https://moda.test/yeni", CancellationToken.None);

        Assert.True(result.Ok);
        Assert.StartsWith("whsec_", result.Secret);
        var endpoint = db.WebhookEndpoints.Single(e => e.Url == "https://moda.test/yeni");
        Assert.Equal(1, endpoint.MerchantId);
        var overview = await Service(db).OverviewAsync(1);
        Assert.DoesNotContain(overview!.Endpoints, e => e.Url.Contains("whsec_"));
    }

    [Fact]
    public async Task Created_Key_Belongs_To_Own_Merchant_And_Overview_Shows_Only_Prefix()
    {
        using var db = Seed();
        var svc = Service(db);

        var (id, raw) = await svc.CreateKeyAsync(1, "Canlı sunucu");

        Assert.StartsWith("ko_growth_", raw);
        Assert.Equal(1, db.ApiKeys.Find(id)!.MerchantId);
        var key = Assert.Single((await svc.OverviewAsync(1))!.Keys);
        Assert.NotEqual(raw, key.Prefix);
        Assert.True(raw.StartsWith(key.Prefix) && key.Prefix.Length < raw.Length);
        Assert.False(await svc.DeactivateKeyAsync(2, id));                  // başka mağaza iptal edemez
        Assert.True(await svc.DeactivateKeyAsync(1, id));
    }

    [Theory]
    [InlineData("ftp://moda.test/hook", true)]
    [InlineData("http://localhost:5100/webhooks/kuryeops", true)]
    [InlineData("http://169.254.169.254/latest", false)]
    [InlineData("https://moda.test/hook", true)]
    public void Webhook_Url_Policy_Blocks_Private_Addresses_In_Production(string url, bool allowedInDev)
    {
        Assert.Equal(allowedInDev && !url.StartsWith("ftp"), WebhookUrlPolicy.Validate(url, isDevelopment: true) is null);
        var prod = WebhookUrlPolicy.Validate(url, isDevelopment: false);
        Assert.Equal(url.StartsWith("https://moda"), prod is null);
    }

    [Fact]
    public async Task Key_created_with_selected_scopes_stores_and_lists_them()
    {
        using var db = Seed();
        var svc = Service(db);

        var (id, raw) = await svc.CreateKeyAsync(1, "Yalnızca sevkiyat okuma", [ApiScopes.ShipmentsRead]);

        Assert.Equal("shipments:read", db.ApiKeys.Single(k => k.ApiKeyId == id).Scopes);
        var key = (await svc.OverviewAsync(1))!.Keys.Single(k => k.Id == id);
        Assert.Equal([ApiScopes.ShipmentsRead], key.Scopes);
        Assert.Equal([ApiScopes.ShipmentsRead], (await new ApiKeyService(db, new FixedTime(Now)).ResolveAsync(raw))!.Scopes);
    }

    [Fact]
    public async Task Key_created_without_scope_choice_gets_all_scopes()
    {
        using var db = Seed();
        var (id, _) = await Service(db).CreateKeyAsync(1, "Tam yetkili");
        Assert.Equal(ApiScopes.All, ApiScopes.Effective(db.ApiKeys.Single(k => k.ApiKeyId == id).Scopes));
    }
}
