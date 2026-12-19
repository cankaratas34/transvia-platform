using KuryeOps.Web.Services.Orders;

namespace KuryeOps.Web.Services.Couriers;

/// <summary>Kurye ekranındaki bir teslimat satırı. Müşteri adı kısaltılır, telefon yoktur.</summary>
public sealed record CourierDeliveryVm(
    int DeliveryId,
    string OrderNo,
    string Status,
    string StatusLabel,
    string CustomerName,
    string ZoneName,
    string AddressLine,
    double? DistanceKm,
    int? EtaMinutes,
    DateTime? PromisedAt,
    bool Late,
    string? FoodNo = null,
    string? Restaurant = null,
    string? RestaurantAddress = null,
    int? PrepMinutes = null,
    string? CustomerPhone = null)
{
    /// <summary>Ekrandaki numara: yemek siparişinde YM-, diğerlerinde KO-.</summary>
    public string DisplayNo => Food.OrderNumbers.DisplayOrderNumber(OrderNo, FoodNo);

    /// <summary>Yemek siparişinde kurye henüz siparişi almadıysa önce restorana gider.</summary>
    public bool GoToRestaurant => FoodNo is not null && Status == Constants.DeliveryStatuses.Assigned;
}

/// <summary>Tek dokunuşluk sonraki aşama düğmesi ("Teslim aldım", "Yola çıktım", "Teslim ettim").</summary>
public sealed record CourierAction(string StatusCode, string Label);

public sealed record FailureReasonOption(int Id, string Name);

/// <summary>Hareket satırı. Status/OldStatus yemek siparişinde metni istek dilinde yeniden üretmek için.</summary>
public sealed record CourierEventVm(DateTime At, string Label, string? Note, string? Status = null, string? OldStatus = null);

public sealed record CourierDeliveryDetailVm(
    CourierDeliveryVm Summary,
    string? MerchantName,
    string? PickupName,
    double[]? Pickup,
    double[] Destination,
    double[]? Position,
    IReadOnlyList<double[]> Route,
    CourierAction? Next,
    bool CanFail,
    IReadOnlyList<FailureReasonOption> FailureReasons,
    IReadOnlyList<CourierEventVm> Events,
    bool IsFood = false);

/// <summary>Kurye mobil ekranının işleri: yalnızca oturumdaki kullanıcıya (Couriers.UserId) bağlı teslimatlar.</summary>
public interface ICourierWorkService
{
    Task<IReadOnlyList<CourierDeliveryVm>> ListMineAsync(string userId, CancellationToken ct = default);
    Task<CourierDeliveryDetailVm?> GetMineAsync(string userId, int deliveryId, CancellationToken ct = default);

    /// <summary>
    /// Durum makinesi üzerinden Courier rolüyle ilerletir. "Failed" için <paramref name="failureReasonCode"/> (FailureReasons.FailureReasonId) zorunludur.
    /// Başkasının teslimatı bulunamadı olarak döner (varlığı sızdırılmaz).
    /// </summary>
    Task<TransitionResult> AdvanceAsync(string userId, int deliveryId, string toStatusCode, string? failureReasonCode, string? note, CancellationToken ct = default);

    /// <summary>Tarayıcıdan gelen konumu kaydeder; geçersiz koordinat ya da kurye kaydı yoksa false.</summary>
    Task<bool> ReportLocationAsync(string userId, double lat, double lng, CancellationToken ct = default);

    /// <summary>Yemek kuryesi mi: konumu duruma göre hesaplanır, "Konumumu paylaş" gösterilmez.</summary>
    Task<bool> IsFoodCourierAsync(string userId, CancellationToken ct = default) => Task.FromResult(false);
}
