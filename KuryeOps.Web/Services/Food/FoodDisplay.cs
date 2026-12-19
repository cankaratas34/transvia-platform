using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Site;

namespace KuryeOps.Web.Services.Food;

/// <summary>
/// Kullanıcının gördüğü sipariş numarası. Yemek siparişinin iki numarası vardır: müşterinin bildiği YM- (Sıcak Sepet) ve
/// Transvia'nın iç KO- numarası. Ekranda yemek siparişi için her zaman YM-, diğer siparişlerde KO- gösterilir.
/// </summary>
public static class OrderNumbers
{
    public static string DisplayOrderNumber(string orderNo, string? foodNo) =>
        string.IsNullOrWhiteSpace(foodNo) ? orderNo : foodNo;
}

/// <summary>Bir hareket satırının yemek metnini üretmek için gereken bilgiler.</summary>
public sealed record FoodEventFacts(int? PrepMinutes, string? CourierName, double? CourierKm);

/// <summary>
/// Yemek siparişinin gösterim dili. Veritabanındaki durumlar genel kargo durumlarıdır (Created, Preparing, Packed...);
/// adları ve API sözleşmesi değişmez. Yemek için adım, durum ve hareket metni burada, panel metinlerinden (TR/EN) üretilir.
/// </summary>
public static class FoodDisplay
{
    /// <summary>Bağlı kurye siparişinin durumu → yemek durumu (altı adım + İptal).</summary>
    public static string FoodStatusOf(string deliveryStatus) => deliveryStatus switch
    {
        DeliveryStatuses.Created => FoodStatuses.Received,
        DeliveryStatuses.Preparing => FoodStatuses.Preparing,
        DeliveryStatuses.Packed or DeliveryStatuses.Assigned => FoodStatuses.CourierAssigned,
        DeliveryStatuses.PickedUp => FoodStatuses.PickedUp,
        DeliveryStatuses.OnTheWay => FoodStatuses.OnTheWay,
        DeliveryStatuses.Delivered => FoodStatuses.Delivered,
        _ => FoodStatuses.Cancelled
    };

    /// <summary>Hareketin yemek adımı (0-5). "Paketlendi" yemek akışında ayrı bir adım değildir (null).</summary>
    public static int? StepOf(string deliveryStatus) => deliveryStatus switch
    {
        DeliveryStatuses.Created => 0,
        DeliveryStatuses.Preparing => 1,
        DeliveryStatuses.Assigned => 2,
        DeliveryStatuses.PickedUp => 3,
        DeliveryStatuses.OnTheWay => 4,
        DeliveryStatuses.Delivered => 5,
        _ => null
    };

    /// <summary>Durum etiketi (food.st.*). Bağlı siparişin durum kodu da verilebilir.</summary>
    public static string StatusLabel(PanelStrings tx, string status) =>
        tx[FoodStatuses.LabelKey(FoodStatuses.IsValid(status) ? status : FoodStatusOf(status))];

    /// <summary>Altı adımın etiketleri: Sipariş alındı, Restoran hazırlıyor, Kurye atandı, Siparişi aldı, Yolda, Teslim edildi.</summary>
    public static IReadOnlyList<string> StepLabels(PanelStrings tx) => FoodStatuses.Steps.Select(s => tx[FoodStatuses.LabelKey(s)]).ToList();

    /// <summary>
    /// Hareket satırının yemek metni. null: satır yemek akışında gösterilmez ("Paketlendi" ara adımı; kuryeyi atayan satır
    /// hemen ardından gelir).
    /// </summary>
    public static string? EventLabel(PanelStrings tx, string? oldStatus, string newStatus, FoodEventFacts facts) => newStatus switch
    {
        DeliveryStatuses.Created => tx["food.ev.placed"],
        DeliveryStatuses.Preparing => facts.PrepMinutes is { } p ? tx.F("food.ev.accepted", p) : tx["food.ev.accepted_short"],
        DeliveryStatuses.Packed => null,
        DeliveryStatuses.Assigned when oldStatus == DeliveryStatuses.Assigned => tx["food.ev.courier_changed"],
        DeliveryStatuses.Assigned => facts.CourierName is null ? tx["food.st.CourierAssigned"]
            : facts.CourierKm is { } km ? tx.F("food.ev.assigned", facts.CourierName, Math.Round(km, 1))
            : tx.F("food.ev.assigned_short", facts.CourierName),
        DeliveryStatuses.PickedUp => tx["food.ev.picked"],
        DeliveryStatuses.OnTheWay => tx["food.ev.departed"],
        DeliveryStatuses.Delivered => tx["food.ev.delivered"],
        DeliveryStatuses.Failed => tx["food.ev.failed"],
        _ => tx["food.ev.cancelled"]
    };

    private static readonly Lazy<PanelStrings> Turkish = new(() => new PanelStrings("tr", PanelText.Load("tr")));

    /// <summary>Veritabanına yazılan hareket notları Türkçedir (panel ve denetim kaydı); ekranda metin yeniden üretilir.</summary>
    public static PanelStrings Notes => Turkish.Value;
}
