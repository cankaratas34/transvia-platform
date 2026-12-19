namespace KuryeOps.Web.Services.Tracking;

/// <summary>
/// Herkese açık takip sayfasının modeli. Token'ı bilen herkes görebildiği için kişisel veri taşımaz:
/// telefon, adres satırı, müşteri adı ve iç notlar yoktur; kurye adı kısaltılır.
/// </summary>
public sealed record TrackingViewModel(
    string OrderNo,
    string? MerchantName,
    string AccentColor,
    string Status,
    string StatusLabel,
    /// <summary>Normal akışta biten (Teslim, İptal, İade) mı.</summary>
    bool IsFinal,
    /// <summary>Teslim edilemedi, iptal veya iade.</summary>
    bool IsProblem,
    IReadOnlyList<TrackingStep> Steps,
    /// <summary>Steps içindeki şu anki adım (0-4).</summary>
    int StepIndex,
    IReadOnlyList<TrackingEvent> Events,
    /// <summary>Kurye yoldaysa trafiğe göre kalan dakika.</summary>
    int? EtaMinutes,
    /// <summary>Tahmini varış (yoldaysa ETA'dan, değilse söz verilen zaman) ya da teslim zamanı.</summary>
    DateTime? ExpectedAt,
    DateTime? DeliveredAt,
    TrackingCourier? Courier,
    double[] Destination,
    string ZoneName,
    /// <summary>Yalnızca istendiğinde: kuryeden adrese rota noktaları.</summary>
    IReadOnlyList<double[]>? Route,
    string? RouteSource,
    DateTime UpdatedAt,
    /// <summary>Yemek siparişi mi (Sıcak Sepet). Yemekte numara YM-, adımlar ve metinler yemek dilinde.</summary>
    bool IsFood = false,
    /// <summary>Ekranda gösterilen numara: yemekte YM-, diğerlerinde OrderNo.</summary>
    string? DisplayNo = null,
    /// <summary>Yemekte sunucuda istek dilinde üretilen başlık ve alt satır (sayfa ve 5 sn'lik veri aynı metni kullanır).</summary>
    string? Headline = null,
    string? Sub = null,
    /// <summary>Yemekte restoranın konumu ve adı.</summary>
    double[]? Restaurant = null,
    string? RestaurantName = null,
    /// <summary>Yemekte haritada çizilecek geçerli bacak (kuryeden restorana ya da restorandan adrese).</summary>
    IReadOnlyList<double[]>? Leg = null,
    /// <summary>Sayfa ve haritadaki metinler (istek dilinde).</summary>
    IReadOnlyDictionary<string, string>? Texts = null)
{
    public string Number => DisplayNo ?? OrderNo;
}

public sealed record TrackingStep(string Label, DateTime? At);

public sealed record TrackingEvent(DateTime At, string Status, string Label);

public sealed record TrackingCourier(string Name, string? VehicleType, double[]? Position);

public interface ITrackingService
{
    /// <summary>Token'a ait takip bilgisi; token bozuk ya da bilinmiyorsa null.</summary>
    Task<TrackingViewModel?> GetAsync(string token, CancellationToken ct, bool includeRoute = false, string lang = "tr");
}
