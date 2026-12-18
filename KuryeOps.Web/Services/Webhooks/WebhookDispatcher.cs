using KuryeOps.Web.Services.Freight;
﻿using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Webhooks;

/// <summary>
/// Olayı, siparişin mağazasının her aktif webhook adresi için WebhookDeliveries kuyruğuna yazar.
/// Gönderim burada yapılmaz (WebhookSenderService); böylece mağazanın sunucusu çökük olsa da
/// durum değişikliği beklemez.
/// </summary>
public sealed class WebhookDispatcher(KuryeOpsDbContext db, ITrackingLinks links, TimeProvider clock) : IWebhookDispatcher
{
    public const string SignatureHeader = "X-KuryeOps-Signature";

    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    };

    /// <summary>Gövdenin HMAC-SHA256 imzası: "sha256=" + küçük harf hex. Mağaza aynı sırla doğrular.</summary>
    public static string Sign(string secret, string body) =>
        "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(body)));

    public async Task EnqueueAsync(int orderId, string eventType, CancellationToken ct)
    {
        var order = await db.Orders.AsNoTracking()
            .Where(o => o.OrderId == orderId && o.MerchantId != null)
            .Select(o => new { o.OrderNo, o.ExternalRef, o.MerchantId, o.TrackingToken, o.OrderStatus.Code })
            .FirstOrDefaultAsync(ct);
        if (order is null) return; // mağazası olmayan (portal) siparişlerin webhook'u yok

        var endpoints = await db.WebhookEndpoints.AsNoTracking()
            .Where(e => e.MerchantId == order.MerchantId && e.IsActive)
            .Select(e => e.WebhookEndpointId)
            .ToListAsync(ct);
        if (endpoints.Count == 0) return;

        var now = TrTime.Now(clock);
        now = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond));
        var payload = JsonSerializer.Serialize(new
        {
            eventId = Guid.NewGuid(),
            @event = eventType,
            orderNo = order.OrderNo,
            externalRef = order.ExternalRef,
            status = order.Code,
            statusLabel = DeliveryStatuses.DisplayName(order.Code),
            occurredAt = clock.GetUtcNow().ToOffset(clock.LocalTimeZone.GetUtcOffset(now)),
            trackingUrl = links.For(order.TrackingToken)
        }, Json);

        foreach (var id in endpoints)
        {
            db.WebhookDeliveries.Add(new WebhookDelivery
            {
                WebhookEndpointId = id,
                OrderId = orderId,
                EventType = eventType,
                Payload = payload,
                Attempts = 0,
                NextAttemptAt = now,
                CreatedAt = now
            });
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Sevkiyat olayı: gövdede mod, referans, kilometre taşı ve takip linki. Ücret, iç not gibi alanlar gönderilmez.
    /// WebhookDeliveries.OrderId boştur (sevkiyatın siparişi yok); imza ve yeniden deneme sipariş olaylarıyla aynı.
    /// </summary>
    public async Task EnqueueShipmentAsync(int shipmentId, string eventType, string? milestoneCode, CancellationToken ct)
    {
        var s = await db.Shipments.AsNoTracking()
            .Where(x => x.ShipmentId == shipmentId)
            .Select(x => new { x.MerchantId, x.Mode, x.ReferenceNo, x.ExternalRef, x.Status, x.TrackingToken })
            .FirstOrDefaultAsync(ct);
        if (s is null) return;

        var endpoints = await db.WebhookEndpoints.AsNoTracking()
            .Where(e => e.MerchantId == s.MerchantId && e.IsActive)
            .Select(e => e.WebhookEndpointId)
            .ToListAsync(ct);
        if (endpoints.Count == 0) return;

        var milestone = milestoneCode is null ? null : await db.MilestoneTemplates.AsNoTracking()
            .Where(t => t.Mode == s.Mode && t.Code == milestoneCode)
            .Select(t => new { code = t.Code, name = t.NameTr })
            .FirstOrDefaultAsync(ct);

        var now = TrTime.Now(clock);
        now = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond));
        var payload = JsonSerializer.Serialize(new
        {
            eventId = Guid.NewGuid(),
            @event = eventType,
            mode = s.Mode,
            reference = s.ReferenceNo,
            externalRef = s.ExternalRef,
            status = s.Status,
            milestone,
            occurredAt = clock.GetUtcNow().ToOffset(clock.LocalTimeZone.GetUtcOffset(now)),
            trackingUrl = links.For(s.TrackingToken)
        }, Json);

        foreach (var id in endpoints)
        {
            db.WebhookDeliveries.Add(new WebhookDelivery
            {
                WebhookEndpointId = id,
                OrderId = null,
                EventType = eventType,
                Payload = payload,
                Attempts = 0,
                NextAttemptAt = now,
                CreatedAt = now
            });
        }
        await db.SaveChangesAsync(ct);
    }
}
