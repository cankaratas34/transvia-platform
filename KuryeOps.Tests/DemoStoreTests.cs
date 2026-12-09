using System.Net;
using System.Text;
using System.Text.Json;
using KuryeOps.DemoStore.Services;
using KuryeOps.Web.Services.Webhooks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace KuryeOps.Tests;

public class DemoStoreTests
{
    private const string Secret = "whsec_test";

    /// <summary>İsteği kaydeder ve verilen yanıtı döner (ya da istisna atar).</summary>
    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public HttpRequestMessage? Request;
        public string? Body;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request;
            Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return respond(request);
        }
    }

    private static (KuryeOpsClient Client, FakeHandler Handler) Client(Func<HttpRequestMessage, HttpResponseMessage> respond, string? apiKey = "ko_live_test")
    {
        var handler = new FakeHandler(respond);
        var options = Options.Create(new KuryeOpsOptions { BaseUrl = "http://kuryeops.test/", ApiKey = apiKey });
        var http = new HttpClient(handler) { BaseAddress = new Uri(options.Value.BaseUrl) };
        return (new KuryeOpsClient(http, options, NullLogger<KuryeOpsClient>.Instance), handler);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string json, string type = "application/json") =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, type) };

    private static readonly StoreOrder Order = new(
        "MK-0001", "Deniz Yılmaz", "0533 410 11 01", "deniz@ornek.com", "Moda Cd. No: 12, Kadıköy", 40.9862m, 29.0270m,
        [new StoreOrderLine("KIT-001", "Tutunamayanlar", 2, 320m), new StoreOrderLine("KIT-004", "Kürk Mantolu Madonna", 1, 150m)],
        "express");

    [Fact]
    public void Verify_Accepts_Valid_Signature()
    {
        var body = """{"event":"order.status_changed","orderNo":"KO-1"}""";
        Assert.True(WebhookVerifier.Verify(Secret, body, WebhookDispatcher.Sign(Secret, body)));
        Assert.True(WebhookVerifier.Verify(Secret, body, WebhookDispatcher.Sign(Secret, body).ToUpperInvariant().Replace("SHA256=", "sha256=")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("sha256=")]
    [InlineData("sha256=00")]
    [InlineData("md5=abc")]
    public void Verify_Rejects_Missing_Or_Wrong_Signature(string? header)
    {
        var body = """{"orderNo":"KO-1"}""";
        Assert.False(WebhookVerifier.Verify(Secret, body, header));
        Assert.False(WebhookVerifier.Verify("baska-sir", body, WebhookDispatcher.Sign(Secret, body)));
        Assert.False(WebhookVerifier.Verify(Secret, body + " ", WebhookDispatcher.Sign(Secret, body)));
        Assert.False(WebhookVerifier.Verify("", body, WebhookDispatcher.Sign("", body)));   // sır tanımlı değilse hiçbir şey kabul edilmez
    }

    [Fact]
    public async Task Client_Maps_Order_To_ApiRequest_With_ApiKey_Header()
    {
        var (client, handler) = Client(_ => Json(HttpStatusCode.Created,
            """{"orderNo":"KO-30500","trackingUrl":"http://localhost:5005/t/abc","status":"Created","promisedAt":"2026-12-09T10:30:00","duplicate":false}"""));

        var result = await client.CreateOrderAsync(Order, "idem-1");

        Assert.Equal(new ClientResult(true, "KO-30500", "http://localhost:5005/t/abc", null), result);
        var req = handler.Request!;
        Assert.Equal(HttpMethod.Post, req.Method);
        Assert.Equal("http://kuryeops.test/api/v1/orders", req.RequestUri!.ToString());
        Assert.Equal("ko_live_test", req.Headers.GetValues("X-Api-Key").Single());
        Assert.Equal("idem-1", req.Headers.GetValues("Idempotency-Key").Single());

        // Alanlar API sözleşmesi (KuryeOps.Web.Api.V1.CreateOrderRequest) ile aynı: sunucu bunu bağlayıp doğrulayabilmeli.
        var api = JsonSerializer.Deserialize<KuryeOps.Web.Api.V1.CreateOrderRequest>(handler.Body!, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.Equal("MK-0001", api.ExternalRef);
        Assert.Equal("Deniz Yılmaz", api.Customer!.Name);
        Assert.Equal("0533 410 11 01", api.Customer.Phone);
        Assert.Equal("deniz@ornek.com", api.Customer.Email);
        Assert.Equal("Moda Cd. No: 12, Kadıköy", api.Dropoff!.Address);
        Assert.Equal(40.9862m, api.Dropoff.Lat);
        Assert.Equal(29.0270m, api.Dropoff.Lng);
        Assert.Equal(["KIT-001:Tutunamayanlar:2", "KIT-004:Kürk Mantolu Madonna:1"], api.Items!.Select(i => $"{i.Sku}:{i.Name}:{i.Quantity}"));
        Assert.Equal("express", api.ServiceLevel);
        Assert.True(api.WeightKg > 0);
        using var doc = JsonDocument.Parse(handler.Body!);
        Assert.True(doc.RootElement.TryGetProperty("customer", out _), "camelCase alan adları");
    }

    [Fact]
    public async Task Client_Returns_Turkish_Error_When_Unreachable()
    {
        var (client, _) = Client(_ => throw new HttpRequestException("Bağlantı reddedildi"));
        var result = await client.CreateOrderAsync(Order, "idem-2");
        Assert.False(result.Ok);
        Assert.Equal("Kargo sistemine şu an ulaşılamıyor. Sepetiniz korunuyor; lütfen birkaç dakika sonra tekrar deneyin.", result.Error);

        var (slow, _) = Client(_ => throw new TaskCanceledException("zaman aşımı"));
        Assert.Equal(result.Error, (await slow.CreateOrderAsync(Order, "idem-3")).Error);

        var (down, _) = Client(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        Assert.Equal(result.Error, (await down.CreateOrderAsync(Order, "idem-4")).Error);
    }

    [Fact]
    public async Task Client_Returns_Clear_Error_On_401()
    {
        var (client, _) = Client(_ => Json(HttpStatusCode.Unauthorized,
            """{"title":"Kimlik doğrulanamadı","status":401,"detail":"API anahtarı geçersiz veya devre dışı."}""", "application/problem+json"));

        var result = await client.CreateOrderAsync(Order, "idem-5");

        Assert.False(result.Ok);
        Assert.Equal("Mağazanın kargo bağlantısı geçersiz ya da iptal edilmiş; sipariş gönderilemedi. Sepetiniz korunuyor. Lütfen mağaza ile iletişime geçin.", result.Error);

        var (unset, handler) = Client(_ => throw new InvalidOperationException("çağrılmamalı"), apiKey: null);
        var missing = await unset.CreateOrderAsync(Order, "idem-6");
        Assert.False(missing.Ok);
        Assert.Null(handler.Request);
        Assert.Contains("bağlantısı", missing.Error);
    }

    [Fact]
    public async Task Client_Shows_Validation_Messages_On_400()
    {
        var (client, _) = Client(_ => Json(HttpStatusCode.BadRequest,
            """{"title":"İstek doğrulanamadı","status":400,"errors":{"Customer.Phone":["Telefon numarası geçersiz."]}}""", "application/problem+json"));

        var result = await client.CreateOrderAsync(Order, "idem-7");

        Assert.False(result.Ok);
        Assert.Equal("Sipariş kargo sistemine kabul edilmedi: Telefon numarası geçersiz.", result.Error);
    }

    [Fact]
    public void Book_Ignores_Older_Event_And_Keeps_Session_Orders_Apart()
    {
        var book = new StoreOrderBook();
        var t0 = new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.FromHours(3));
        book.Add(new StoreOrderRecord { OrderNo = "KO-1", ExternalRef = "MK-1", SessionId = "s1", CustomerName = "A", Lines = [], CreatedAt = t0 });
        book.Add(new StoreOrderRecord { OrderNo = "KO-2", ExternalRef = "MK-2", SessionId = "s2", CustomerName = "B", Lines = [], CreatedAt = t0 });

        Assert.True(book.ApplyEvent("KO-1", "OnTheWay", "Yolda", t0.AddMinutes(10)));
        Assert.False(book.ApplyEvent("KO-1", "Packed", "Paketlendi", t0.AddMinutes(5)));      // geç gelen eski olay
        Assert.False(book.ApplyEvent("KO-9", "Packed", "Paketlendi", t0));                    // bu mağazada olmayan sipariş

        Assert.Equal("OnTheWay", book.Find("KO-1")!.Status);
        Assert.Equal(["KO-1"], book.ForSession("s1").Select(o => o.OrderNo));
        Assert.Equal(["KO-2"], book.ForSession("s2").Select(o => o.OrderNo));
    }

    [Fact]
    public void Replayed_Webhook_Is_Ignored()
    {
        var book = new StoreOrderBook();
        var t0 = new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.FromHours(3));
        book.Add(new StoreOrderRecord { OrderNo = "KO-1", ExternalRef = "MK-1", SessionId = "s1", CustomerName = "A", Lines = [], CreatedAt = t0 });

        Assert.True(book.ApplyEvent("KO-1", "OnTheWay", "Yolda", t0, "e-1"));
        book.Find("KO-1")!.Status = "Elle";                                       // tekrarın yazıp yazmadığını görmek için
        Assert.False(book.ApplyEvent("KO-1", "OnTheWay", "Yolda", t0, "e-1"));    // aynı olay tekrar geldi
        Assert.Equal("Elle", book.Find("KO-1")!.Status);
        Assert.True(book.ApplyEvent("KO-1", "Delivered", "Teslim edildi", t0.AddMinutes(1), "e-2"));
    }
}
