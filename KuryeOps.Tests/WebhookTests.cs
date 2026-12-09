using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services;
using KuryeOps.Web.Services.Notifications;
using KuryeOps.Web.Services.Webhooks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuryeOps.Tests;

public class WebhookTests
{
    private sealed class Links : ITrackingLinks
    {
        public string For(string token) => "http://test/t/" + token;
    }

    /// <summary>İstekleri kaydeden, sırayla verilen durum kodlarını dönen sahte HTTP.</summary>
    private sealed class FakeHandler(params HttpStatusCode[] codes) : HttpMessageHandler
    {
        private int i;
        public List<(HttpRequestMessage Request, string Body)> Calls { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls.Add((request, await request.Content!.ReadAsStringAsync(ct)));
            var code = codes[Math.Min(i++, codes.Length - 1)];
            if (code == 0) throw new HttpRequestException("bağlantı reddedildi");
            return new HttpResponseMessage(code);
        }
    }

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private static void SeedEndpoints(KuryeOpsDbContext db)
    {
        db.WebhookEndpoints.AddRange(
            new WebhookEndpoint { WebhookEndpointId = 1, MerchantId = 1, Url = "https://magaza.test/hook", Secret = "s1", IsActive = true },
            new WebhookEndpoint { WebhookEndpointId = 2, MerchantId = 1, Url = "https://yedek.test/hook", Secret = "s2", IsActive = true },
            new WebhookEndpoint { WebhookEndpointId = 3, MerchantId = 1, Url = "https://eski.test/hook", Secret = "s3", IsActive = false });
        db.SaveChanges();
    }

    [Fact]
    public void Sign_Is_Deterministic_HMAC_SHA256()
    {
        var expected = "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes("gizli"), Encoding.UTF8.GetBytes("{\"a\":1}")));

        Assert.Equal(expected, WebhookDispatcher.Sign("gizli", "{\"a\":1}"));
        Assert.Equal(WebhookDispatcher.Sign("gizli", "{\"a\":1}"), WebhookDispatcher.Sign("gizli", "{\"a\":1}"));
        Assert.NotEqual(WebhookDispatcher.Sign("gizli", "{\"a\":1}"), WebhookDispatcher.Sign("baska", "{\"a\":1}"));
    }

    [Fact]
    public async Task Enqueue_Creates_Delivery_Per_Active_Endpoint()
    {
        using var db = TestDb.Create();
        var s = TestDb.SeedOrderScenario(db);
        SeedEndpoints(db);
        var clock = new FixedTime(new DateTime(2026, 12, 9, 10, 0, 0));

        await new WebhookDispatcher(db, new Links(), clock).EnqueueAsync(s.OrderId, "order.status_changed", CancellationToken.None);

        var rows = db.WebhookDeliveries.OrderBy(d => d.WebhookEndpointId).ToList();
        Assert.Equal([1, 2], rows.Select(r => r.WebhookEndpointId));
        Assert.All(rows, r => Assert.Equal(clock.GetLocalNow().DateTime, r.NextAttemptAt));
        using var payload = JsonDocument.Parse(rows[0].Payload);
        var root = payload.RootElement;
        Assert.Equal("order.status_changed", root.GetProperty("event").GetString());
        Assert.Equal("KO-1", root.GetProperty("orderNo").GetString());
        Assert.Equal("Created", root.GetProperty("status").GetString());
        Assert.Equal("Alındı", root.GetProperty("statusLabel").GetString());
        Assert.Equal("http://test/t/" + new string('a', 64), root.GetProperty("trackingUrl").GetString());
        Assert.True(root.TryGetProperty("externalRef", out _));
        Assert.True(root.TryGetProperty("occurredAt", out _));
        // Her olayın kimliği: aynı olay iki uç noktaya aynı eventId ile gider, mağaza tekrarı ayırt eder.
        var eventId = Guid.Parse(root.GetProperty("eventId").GetString()!);
        using var second = JsonDocument.Parse(rows[1].Payload);
        Assert.Equal(eventId, Guid.Parse(second.RootElement.GetProperty("eventId").GetString()!));
    }

    [Fact]
    public async Task Failed_Delivery_Is_Retried_With_Backoff_And_Does_Not_Throw()
    {
        var name = Guid.NewGuid().ToString("N");
        var clock = new FixedTime(new DateTime(2026, 12, 9, 10, 0, 0));
        using (var db = TestDb.Create(name))
        {
            var s = TestDb.SeedOrderScenario(db);
            db.WebhookEndpoints.Add(new WebhookEndpoint { WebhookEndpointId = 1, MerchantId = 1, Url = "https://magaza.test/hook", Secret = "s1", IsActive = true });
            db.SaveChanges();
            await new WebhookDispatcher(db, new Links(), clock).EnqueueAsync(s.OrderId, "order.status_changed", CancellationToken.None);
        }

        var services = new ServiceCollection();
        services.AddScoped(_ => TestDb.Create(name));
        var sp = services.BuildServiceProvider();
        // Bağlantı hatası, 500, 503, 500: hepsi başarısız.
        var handler = new FakeHandler(0, HttpStatusCode.InternalServerError, HttpStatusCode.ServiceUnavailable, HttpStatusCode.InternalServerError);
        var sender = new WebhookSenderService(sp.GetRequiredService<IServiceScopeFactory>(), new Factory(handler), clock, NullLogger<WebhookSenderService>.Instance);

        WebhookDelivery Row() { using var db = TestDb.Create(name); return db.WebhookDeliveries.Single(); }

        await sender.RunOnceAsync(CancellationToken.None);                 // 1. deneme: hata
        Assert.Equal(1, Row().Attempts);
        Assert.Equal(clock.GetLocalNow().DateTime.AddSeconds(5), Row().NextAttemptAt);
        Assert.Contains("bağlantı", Row().LastError);

        await sender.RunOnceAsync(CancellationToken.None);                 // vakti gelmedi
        Assert.Single(handler.Calls);

        clock.Advance(TimeSpan.FromSeconds(5));
        await sender.RunOnceAsync(CancellationToken.None);                 // 2. deneme: 500
        Assert.Equal(500, Row().LastStatusCode);
        Assert.Equal(clock.GetLocalNow().DateTime.AddSeconds(30), Row().NextAttemptAt);

        clock.Advance(TimeSpan.FromSeconds(30));
        await sender.RunOnceAsync(CancellationToken.None);                 // 3. deneme: 503
        Assert.Equal(clock.GetLocalNow().DateTime.AddMinutes(2), Row().NextAttemptAt);

        clock.Advance(TimeSpan.FromMinutes(2));
        await sender.RunOnceAsync(CancellationToken.None);                 // 4. (son) deneme: 500 → pes
        var last = Row();
        Assert.Equal(4, last.Attempts);
        Assert.False(last.Success);
        Assert.Null(last.NextAttemptAt);

        clock.Advance(TimeSpan.FromHours(1));
        await sender.RunOnceAsync(CancellationToken.None);
        Assert.Equal(4, handler.Calls.Count);

        var (request, body) = handler.Calls[0];
        Assert.Equal(WebhookDispatcher.Sign("s1", body), request.Headers.GetValues("X-KuryeOps-Signature").Single());
        Assert.Equal(last.Payload, body);
    }

    [Fact]
    public async Task Successful_Delivery_Is_Marked_And_Not_Resent()
    {
        var name = Guid.NewGuid().ToString("N");
        var clock = new FixedTime(new DateTime(2026, 12, 9, 10, 0, 0));
        using (var db = TestDb.Create(name))
        {
            var s = TestDb.SeedOrderScenario(db);
            db.WebhookEndpoints.Add(new WebhookEndpoint { WebhookEndpointId = 1, MerchantId = 1, Url = "https://magaza.test/hook", Secret = "s1", IsActive = true });
            db.SaveChanges();
            await new WebhookDispatcher(db, new Links(), clock).EnqueueAsync(s.OrderId, "order.status_changed", CancellationToken.None);
        }
        var services = new ServiceCollection();
        services.AddScoped(_ => TestDb.Create(name));
        var handler = new FakeHandler(HttpStatusCode.OK);
        var sender = new WebhookSenderService(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), new Factory(handler), clock, NullLogger<WebhookSenderService>.Instance);

        await sender.RunOnceAsync(CancellationToken.None);
        clock.Advance(TimeSpan.FromMinutes(5));
        await sender.RunOnceAsync(CancellationToken.None);

        using var check = TestDb.Create(name);
        var row = check.WebhookDeliveries.Single();
        Assert.True(row.Success);
        Assert.Equal(200, row.LastStatusCode);
        Assert.Single(handler.Calls);
    }
}

public class NotificationTests
{
    private sealed class Links : ITrackingLinks
    {
        public string For(string token) => "http://test/t/" + token;
    }

    [Fact]
    public async Task OnTheWay_Writes_Simulated_Email_And_Sms_With_Link_And_Eta()
    {
        using var db = TestDb.Create();
        var s = TestDb.SeedOrderScenario(db, "OnTheWay");
        var order = db.Orders.Single();
        order.PromisedAt = new DateTime(2026, 12, 9, 10, 25, 0);
        db.Customers.Single().Email = "elif@ornek.com";
        db.SaveChanges();

        await new NotificationService(db, new Links(), new FixedTime(new DateTime(2026, 12, 9, 10, 0, 0)))
            .EnqueueStatusAsync(s.OrderId, "OnTheWay", CancellationToken.None);

        var rows = db.Notifications.OrderBy(n => n.Channel).ToList();
        Assert.Equal(["Email", "Sms"], rows.Select(r => r.Channel));
        Assert.All(rows, r =>
        {
            Assert.Equal("Simüle", r.DeliveryStatus);
            Assert.Equal(s.OrderId, r.OrderId);
            Assert.Contains("http://test/t/" + new string('a', 64), r.Body);
            Assert.Contains("10:25", r.Body);
        });
    }

    [Fact]
    public async Task Preparing_Writes_No_Notification()
    {
        using var db = TestDb.Create();
        var s = TestDb.SeedOrderScenario(db, "Preparing");

        await new NotificationService(db, new Links(), TimeProvider.System).EnqueueStatusAsync(s.OrderId, "Preparing", CancellationToken.None);

        Assert.Empty(db.Notifications);
    }
}
