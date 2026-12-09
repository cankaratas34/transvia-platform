using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace KuryeOps.DemoStore.Services;

/// <summary>KuryeOps dış API'si (POST /api/v1/orders) istemcisi. Hiçbir durumda istisna fırlatmaz; Türkçe hata döner.</summary>
public sealed class KuryeOpsClient(HttpClient http, IOptions<KuryeOpsOptions> options, ILogger<KuryeOpsClient> logger) : IKuryeOpsClient
{
    internal const string Unreachable = "Kargo sistemine şu an ulaşılamıyor. Sepetiniz korunuyor; lütfen birkaç dakika sonra tekrar deneyin.";
    internal const string BadKey = "Mağazanın kargo bağlantısı geçersiz ya da iptal edilmiş; sipariş gönderilemedi. Sepetiniz korunuyor. Lütfen mağaza ile iletişime geçin.";
    internal const string NotConfigured = "Mağazanın kargo bağlantısı henüz kurulmamış (API anahtarı tanımlı değil); sipariş gönderilemedi. Sepetiniz korunuyor.";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record Created(string OrderNo, string TrackingUrl, bool Duplicate);
    private sealed record Problem(string? Title, string? Detail, Dictionary<string, string[]>? Errors);

    public async Task<ClientResult> CreateOrderAsync(StoreOrder order, string idempotencyKey, CancellationToken ct = default)
    {
        var apiKey = options.Value.ApiKey;
        if (string.IsNullOrWhiteSpace(apiKey)) return Fail(NotConfigured);

        // Alan adları KuryeOps API sözleşmesiyle aynı (camelCase).
        var body = new
        {
            externalRef = order.ExternalRef,
            customer = new { name = order.CustomerName, phone = order.Phone, email = order.Email },
            dropoff = new { address = order.Address, lat = order.Lat, lng = order.Lng },
            items = order.Lines.Select(l => new { sku = l.Sku, name = l.Name, quantity = l.Quantity }),
            weightKg = Math.Max(0.3m, order.Lines.Sum(l => l.Quantity) * 0.4m),   // kitap başına ~400 g
            serviceLevel = order.ServiceLevel
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/orders") { Content = JsonContent.Create(body, options: Json) };
        request.Headers.Add("X-Api-Key", apiKey);
        request.Headers.Add("Idempotency-Key", idempotencyKey);

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "KuryeOps'a ulaşılamadı ({ExternalRef}).", order.ExternalRef);
            return Fail(Unreachable);
        }

        using (response)
        {
            if (response.IsSuccessStatusCode)
            {
                var created = await ReadAsync<Created>(response, ct);
                return created is null ? Fail(Unreachable) : new ClientResult(true, created.OrderNo, created.TrackingUrl, null);
            }

            logger.LogWarning("KuryeOps siparişi reddetti: {Status} ({ExternalRef})", (int)response.StatusCode, order.ExternalRef);
            switch (response.StatusCode)
            {
                case HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden:
                    return Fail(BadKey);
                case HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity or HttpStatusCode.Conflict:
                    var problem = await ReadAsync<Problem>(response, ct);
                    var messages = problem?.Errors?.SelectMany(e => e.Value).Distinct().ToList() is { Count: > 0 } list
                        ? string.Join(" ", list)
                        : problem?.Detail ?? problem?.Title ?? "bilgiler eksik ya da hatalı.";
                    return Fail("Sipariş kargo sistemine kabul edilmedi: " + messages);
                default:
                    return Fail(Unreachable);
            }
        }
    }

    private static async Task<T?> ReadAsync<T>(HttpResponseMessage response, CancellationToken ct) where T : class
    {
        try { return await response.Content.ReadFromJsonAsync<T>(Json, ct); }
        catch (JsonException) { return null; }
    }

    private static ClientResult Fail(string message) => new(false, null, null, message);
}
