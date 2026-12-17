using System.Security.Cryptography;
using System.Text;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Realtime;

/// <summary>
/// Canlı güncelleme olayları. Gövde yalnızca "ne değişti" dürtüsüdür (sipariş no, durum); istemci veriyi mevcut,
/// yetkisi denetlenmiş uç noktalardan (panel API'si, /t/{token}/data) yeniden çeker. Böylece kapsam kuralı tek yerde kalır.
/// Bağlantı kurulamazsa sayfalar eskisi gibi 5 sn'de bir yoklar.
/// </summary>
public static class RealtimeEvents
{
    public const string OrderChanged = "orderChanged";
    public const string CourierMoved = "courierMoved";
    public const string SlaChanged = "slaChanged";
    public const string TrackingChanged = "trackingChanged";
}

/// <summary>
/// Panel hub'ı. Admin ve Dispatcher "ops" grubunda kurye siparişlerini alır; mağaza personeli yalnızca kendi mağazasının grubunda.
/// Mod operatörleri (deniz/hava/demiryolu) yalnızca kendi modunun "mode:{mod}" grubunda sevkiyat dürtüsü alır; Admin tüm mod gruplarında.
/// İstemcinin çağırabileceği yöntem yok: grup, oturumdaki rol ve "merchant_id" talebinden belirlenir.
/// </summary>
[Authorize(Roles = Roles.Admin + "," + Roles.Dispatcher + "," + Roles.MerchantStaff + "," + Roles.SeaOperator + "," + Roles.AirOperator + "," + Roles.RailOperator)]
public sealed class OpsHub : Hub
{
    public const string Path = "/hubs/ops";
    public const string OpsGroup = "ops";
    public static string MerchantGroup(int merchantId) => $"merchant:{merchantId}";
    public static string ModeGroup(string mode) => $"mode:{mode}";

    public override async Task OnConnectedAsync()
    {
        var user = Context.User!;
        if (user.IsInRole(Roles.Admin))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, OpsGroup);
            foreach (var m in KuryeOps.Web.Services.Freight.TransportModes.All) await Groups.AddToGroupAsync(Context.ConnectionId, ModeGroup(m));
        }
        else if (user.IsInRole(Roles.Dispatcher))
            await Groups.AddToGroupAsync(Context.ConnectionId, OpsGroup);
        else if (KuryeOps.Web.Services.Freight.TransportModes.All.Where(m => KuryeOps.Web.Services.Modes.ModeRoles.IsOperator(user, m)).ToList() is { Count: > 0 } modes)
            foreach (var m in modes) await Groups.AddToGroupAsync(Context.ConnectionId, ModeGroup(m));
        else if (int.TryParse(user.FindFirst(AppClaims.MerchantId)?.Value, out var merchantId))
            await Groups.AddToGroupAsync(Context.ConnectionId, MerchantGroup(merchantId));
        else
        {
            Context.Abort();   // mağazasız personel hiçbir şey dinleyemez
            return;
        }
        await base.OnConnectedAsync();
    }
}

public interface ITrackingTokenCheck
{
    Task<bool> ExistsAsync(string? token, CancellationToken ct = default);
}

public sealed class TrackingTokenCheck(KuryeOpsDbContext db) : ITrackingTokenCheck
{
    public async Task<bool> ExistsAsync(string? token, CancellationToken ct = default) =>
        token is not null && KuryeOps.Web.Services.Orders.TrackingTokens.IsWellFormed(token) && await db.Orders.AnyAsync(o => o.TrackingToken == token, ct);
}

/// <summary>
/// Müşteri takip hub'ı (girişsiz). Token bağlanırken sorgu dizesinde gelir ve doğrulanır; bağlantı yalnızca o token'ın
/// grubuna eklenir. İstemcinin çağırabileceği yöntem yoktur, yani bağlantı sonradan başka bir token'a abone olamaz.
/// Bozuk ya da bilinmeyen token: bağlantı kapatılır.
/// </summary>
[AllowAnonymous]
public sealed class TrackHub(ITrackingTokenCheck tokens) : Hub
{
    public const string Path = "/hubs/track";

    /// <summary>Grup adı token'ın özeti: token sunucu belleğinde grup adı olarak dolaşmaz.</summary>
    public static string Group(string token) => "track:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(token)))[..32];

    public override async Task OnConnectedAsync()
    {
        var token = Context.GetHttpContext()?.Request.Query["token"].ToString();
        if (!await tokens.ExistsAsync(token, Context.ConnectionAborted))
        {
            Context.Abort();
            return;
        }
        await Groups.AddToGroupAsync(Context.ConnectionId, Group(token!));
        await base.OnConnectedAsync();
    }
}

public interface IRealtimePublisher
{
    Task OrderChangedAsync(int? merchantId, string orderNo, string status, string? trackingToken, CancellationToken ct = default);
    Task CourierMovedAsync(int courierId, IReadOnlyCollection<string> trackingTokens, CancellationToken ct = default);
    Task SlaChangedAsync(CancellationToken ct = default);
}

/// <summary>Hub'a iter. Hata yutulur ve günlüğe yazılır: canlı güncelleme hiçbir zaman durum değişikliğini bozmaz.</summary>
public sealed class RealtimePublisher(IHubContext<OpsHub> ops, IHubContext<TrackHub> track, ILogger<RealtimePublisher> logger) : IRealtimePublisher
{
    public Task OrderChangedAsync(int? merchantId, string orderNo, string status, string? trackingToken, CancellationToken ct = default) =>
        SafeAsync(async () =>
        {
            var payload = new { orderNo, status };
            await ops.Clients.Group(OpsHub.OpsGroup).SendAsync(RealtimeEvents.OrderChanged, payload, ct);
            if (merchantId is { } m) await ops.Clients.Group(OpsHub.MerchantGroup(m)).SendAsync(RealtimeEvents.OrderChanged, payload, ct);
            if (!string.IsNullOrEmpty(trackingToken))
                await track.Clients.Group(TrackHub.Group(trackingToken)).SendAsync(RealtimeEvents.TrackingChanged, new { status }, ct);
        });

    public Task CourierMovedAsync(int courierId, IReadOnlyCollection<string> trackingTokens, CancellationToken ct = default) =>
        SafeAsync(async () =>
        {
            await ops.Clients.Group(OpsHub.OpsGroup).SendAsync(RealtimeEvents.CourierMoved, new { courierId }, ct);
            foreach (var token in trackingTokens)
                await track.Clients.Group(TrackHub.Group(token)).SendAsync(RealtimeEvents.CourierMoved, new { }, ct);
        });

    public Task SlaChangedAsync(CancellationToken ct = default) =>
        SafeAsync(() => ops.Clients.Group(OpsHub.OpsGroup).SendAsync(RealtimeEvents.SlaChanged, new { }, ct));

    private async Task SafeAsync(Func<Task> send)
    {
        try { await send(); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Canlı güncelleme gönderilemedi; istemciler yoklamayla devam eder.");
        }
    }
}

/// <summary>
/// Sevkiyat değişikliği dürtüsü: operasyona ve firmanın grubuna "shipmentChanged" (mod + referans), takip sayfasına
/// "trackingChanged". Gövde veri taşımaz; ekran sevkiyatı yetkili uç noktadan yeniden çeker.
/// </summary>
public sealed class RealtimeShipmentEvents(IHubContext<OpsHub> ops, IHubContext<TrackHub> track, ILogger<RealtimeShipmentEvents> logger)
    : KuryeOps.Web.Services.Freight.IShipmentEvents
{
    public const string ShipmentChanged = "shipmentChanged";

    public async Task ShipmentChangedAsync(KuryeOps.Web.Models.Entities.Shipment shipment, CancellationToken ct = default)
    {
        try
        {
            var payload = new { mode = shipment.Mode, reference = shipment.ReferenceNo };
            await ops.Clients.Group(OpsHub.ModeGroup(shipment.Mode)).SendAsync(ShipmentChanged, payload, ct);
            await ops.Clients.Group(OpsHub.MerchantGroup(shipment.MerchantId)).SendAsync(ShipmentChanged, payload, ct);
            await track.Clients.Group(TrackHub.Group(shipment.TrackingToken)).SendAsync(RealtimeEvents.TrackingChanged, new { status = shipment.Status }, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Sevkiyat canlı güncellemesi gönderilemedi.");
        }
    }
}
