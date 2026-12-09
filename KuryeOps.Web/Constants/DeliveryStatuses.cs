namespace KuryeOps.Web.Constants;

/// <summary>
/// Sipariş/teslimat durum kodları. OrderStatuses.Code ve Deliveries.Status aynı kodları kullanır
/// (CK_Deliveries_Status). Durum değişimi yalnızca IOrderStateMachine üzerinden yapılır.
/// </summary>
public static class DeliveryStatuses
{
    public const string Created = "Created";
    public const string Preparing = "Preparing";
    public const string Packed = "Packed";
    public const string Assigned = "Assigned";
    public const string PickedUp = "PickedUp";
    public const string OnTheWay = "OnTheWay";
    public const string Delivered = "Delivered";
    public const string Failed = "Failed";
    public const string Cancelled = "Cancelled";
    public const string Returned = "Returned";

    /// <summary>Kuryenin üzerinde duran, henüz kapanmamış durumlar.</summary>
    public static readonly string[] Active = [Assigned, PickedUp, OnTheWay];

    /// <summary>OrderStatuses.StatusName ile aynı Türkçe adlar (veritabanına gitmeden gösterim için).</summary>
    public static string DisplayName(string status) => status switch
    {
        Created => "Alındı",
        Preparing => "Depoda hazırlanıyor",
        Packed => "Paketlendi",
        Assigned => "Kuryeye atandı",
        PickedUp => "Kurye teslim aldı",
        OnTheWay => "Yolda",
        Delivered => "Teslim edildi",
        Failed => "Teslim edilemedi",
        Cancelled => "İptal",
        Returned => "İade",
        _ => status
    };
}
