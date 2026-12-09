using System.Text.Json;
using KuryeOps.DemoStore.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace KuryeOps.DemoStore.Controllers;

/// <summary>
/// KuryeOps durum bildirimleri. İmza (HMAC-SHA256, paylaşılan sır) doğrulanmadan hiçbir şey yazılmaz.
/// Bilinmeyen sipariş ya da eski olay 200 ile yanıtlanır (KuryeOps yeniden denemesin) ama durumu değiştirmez.
/// </summary>
[ApiController]
[IgnoreAntiforgeryToken]
public sealed class WebhooksController(StoreOrderBook book, IOptions<KuryeOpsOptions> options, ILogger<WebhooksController> logger) : ControllerBase
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public sealed record Payload(string? EventId, string? Event, string? OrderNo, string? ExternalRef, string? Status, string? StatusLabel,
        DateTimeOffset? OccurredAt, string? TrackingUrl);

    [HttpPost("/webhooks/kuryeops")]
    [Consumes("application/json")]
    public async Task<IActionResult> Receive(CancellationToken ct)
    {
        using var reader = new StreamReader(Request.Body);
        var body = await reader.ReadToEndAsync(ct);

        if (!WebhookVerifier.Verify(options.Value.WebhookSecret ?? "", body, Request.Headers[WebhookVerifier.Header]))
        {
            logger.LogWarning("Webhook imzası doğrulanamadı; kaydedilmedi.");
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "İmza doğrulanamadı",
                detail: "X-KuryeOps-Signature başlığı eksik ya da gövdeyle eşleşmiyor.");
        }

        Payload? payload;
        try { payload = JsonSerializer.Deserialize<Payload>(body, Json); }
        catch (JsonException) { payload = null; }
        if (payload is not { OrderNo: { } no, Status: { } status, OccurredAt: { } at })
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Bildirim okunamadı", detail: "orderNo, status ve occurredAt zorunludur.");

        var applied = book.ApplyEvent(no, status, payload.StatusLabel ?? status, at, payload.EventId);
        logger.LogInformation("Webhook {OrderNo} → {Status} ({Applied})", no, status, applied ? "işlendi" : "yok sayıldı");
        return Ok(new { applied });
    }
}
