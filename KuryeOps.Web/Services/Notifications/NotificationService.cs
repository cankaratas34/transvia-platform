using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services.Notifications;

/// <summary>
/// Müşteriye gidecek e-posta ve SMS'leri Notifications tablosuna "Simüle" durumuyla yazar.
/// Gerçek gönderim yapılmaz; ileride bir sağlayıcı (SMTP, SMS API) bu satırları gönderebilir.
/// </summary>
public sealed class NotificationService(KuryeOpsDbContext db, ITrackingLinks links, TimeProvider clock) : INotificationService
{
    public const string Simulated = "Simüle";

    private static readonly Dictionary<string, string> Titles = new()
    {
        [DeliveryStatuses.Created] = "Siparişiniz alındı",
        [DeliveryStatuses.PickedUp] = "Kurye siparişinizi teslim aldı",
        [DeliveryStatuses.OnTheWay] = "Siparişiniz yolda",
        [DeliveryStatuses.Delivered] = "Siparişiniz teslim edildi",
        [DeliveryStatuses.Failed] = "Teslimat yapılamadı"
    };

    public const string CourierChangedTitle = "Kuryeniz değişti";

    public Task EnqueueStatusAsync(int orderId, string statusCode, CancellationToken ct)
    {
        if (!Titles.TryGetValue(statusCode, out var title)) return Task.CompletedTask;
        return EnqueueAsync(orderId, title, (from, no, eta, food) => statusCode switch
        {
            DeliveryStatuses.Delivered => $"{from}{no} numaralı siparişiniz teslim edildi. Bizi tercih ettiğiniz için teşekkürler.",
            DeliveryStatuses.Failed => $"{from}{no} numaralı siparişiniz teslim edilemedi. Yeni teslimat için sizinle iletişime geçeceğiz.",
            // Yemek siparişi: YM- numarası ve yemek durumu ("Siparişi aldı"), kargo dili ("Kurye teslim aldı") değil.
            _ when food => $"{from}{no} numaralı siparişiniz: {Food.FoodDisplay.StatusLabel(Food.FoodDisplay.Notes, statusCode)}. {eta}",
            _ => $"{from}{no} numaralı siparişiniz: {DeliveryStatuses.DisplayName(statusCode)}. {eta}"
        }, ct);
    }

    public Task EnqueueCourierChangedAsync(int orderId, string courierName, CancellationToken ct) =>
        EnqueueAsync(orderId, CourierChangedTitle,
            (from, no, eta, _) => $"{from}{no} numaralı siparişinizi aksaklık nedeniyle artık {FirstName(courierName)} getirecek. {eta}", ct);

    private static string FirstName(string fullName) => fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? fullName;

    private async Task EnqueueAsync(int orderId, string title, Func<string, string, string, bool, string> detailOf, CancellationToken ct)
    {

        var o = await db.Orders.AsNoTracking()
            .Where(x => x.OrderId == orderId)
            .Select(x => new
            {
                x.OrderNo, x.PromisedAt, x.TrackingToken, FoodNo = x.FoodOrder != null ? x.FoodOrder.TrackingNo : null,
                x.Customer.UserId, x.Customer.Email, x.Customer.Phone,
                Merchant = x.Merchant != null ? x.Merchant.MerchantName : null
            })
            .FirstOrDefaultAsync(ct);
        if (o is null) return;

        var now = TrTime.Now(clock);
        now = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond));
        var link = links.For(o.TrackingToken);
        var from = o.Merchant is null ? "" : $"{o.Merchant} ";
        var eta = o.PromisedAt is { } p && p > now ? $"Tahmini teslim: {p:HH:mm}." : "Tahmini teslim: en kısa sürede.";

        var detail = detailOf(from, Food.OrderNumbers.DisplayOrderNumber(o.OrderNo, o.FoodNo), eta, o.FoodNo is not null);

        if (!string.IsNullOrWhiteSpace(o.Email))
            db.Notifications.Add(Row("Email", o.Email, title, $"{detail} Takip: {link}"));
        if (!string.IsNullOrWhiteSpace(o.Phone))
            db.Notifications.Add(Row("Sms", o.Phone, title, $"{detail} {link}"));
        await db.SaveChangesAsync(ct);

        Notification Row(string channel, string recipient, string t, string body) => new()
        {
            UserId = o.UserId,
            OrderId = orderId,
            Channel = channel,
            Recipient = recipient.Length > 150 ? recipient[..150] : recipient,
            Title = t,
            Body = body.Length > 400 ? body[..400] : body,
            DeliveryStatus = Simulated,
            CreatedAt = now
        };
    }
}
