namespace KuryeOps.Web.Constants;

/// <summary>
/// Yemek siparişinin müşteriye ve restorana gösterilen altı adımı (FoodOrders.Status). Bağlı kurye siparişinin
/// durumu (DeliveryStatuses) altta akar; yemek durumu ondan beslenir (<see cref="Services.Food.FoodOrderSync"/>).
/// </summary>
public static class FoodStatuses
{
    public const string Received = "Received";               // 1 Sipariş alındı
    public const string Preparing = "Preparing";             // 2 Restoran hazırlıyor
    public const string CourierAssigned = "CourierAssigned"; // 3 Kurye atandı
    public const string PickedUp = "PickedUp";               // 4 Siparişi aldı
    public const string OnTheWay = "OnTheWay";               // 5 Yolda
    public const string Delivered = "Delivered";             // 6 Teslim edildi
    public const string Cancelled = "Cancelled";             // 6 İptal edildi

    public static readonly string[] Steps = [Received, Preparing, CourierAssigned, PickedUp, OnTheWay, Delivered];

    /// <summary>Kapanmamış siparişler.</summary>
    public static readonly string[] Open = [Received, Preparing, CourierAssigned, PickedUp, OnTheWay];

    /// <summary>Kuryenin üzerindeki siparişler (kurye bu durumlarda boşta sayılmaz).</summary>
    public static readonly string[] WithCourier = [CourierAssigned, PickedUp, OnTheWay];

    /// <summary>1-6 arası adım numarası; İptal 6 sayılır.</summary>
    public static int StepOf(string status) => status == Cancelled ? 6 : Array.IndexOf(Steps, status) + 1;

    /// <summary>Panel metni anahtarı (food.st.*).</summary>
    public static string LabelKey(string status) => "food.st." + status;

    public static bool IsValid(string? s) => s is not null && (Steps.Contains(s) || s == Cancelled);
}

/// <summary>İstanbul'un iki yakası. Yemek siparişi ve kurye ataması yaka dışına çıkmaz.</summary>
public static class FoodSides
{
    public const string Anatolian = "Anadolu";
    public const string European = "Avrupa";
    public static readonly string[] All = [Anatolian, European];
}
