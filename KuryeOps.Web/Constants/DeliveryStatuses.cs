namespace KuryeOps.Web.Constants;

/// <summary>Deliveries.Status değerleri (veritabanındaki CHECK kısıtıyla aynı).</summary>
public static class DeliveryStatuses
{
    public const string Assigned = "Assigned";
    public const string PickedUp = "PickedUp";
    public const string OnTheWay = "OnTheWay";
    public const string Delivered = "Delivered";
    public const string Failed = "Failed";
    public const string Cancelled = "Cancelled";

    /// <summary>Kuryenin üzerinde duran, henüz kapanmamış durumlar.</summary>
    public static readonly string[] Active = [Assigned, PickedUp, OnTheWay];

    public static string DisplayName(string status) => status switch
    {
        Assigned => "Atandı",
        PickedUp => "Teslim alındı",
        OnTheWay => "Yolda",
        Delivered => "Teslim edildi",
        Failed => "Sorunlu",
        Cancelled => "İptal",
        _ => status
    };
}
