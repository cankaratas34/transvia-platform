using System.ComponentModel.DataAnnotations;

namespace KuryeOps.Web.Models.ViewModels;

/// <summary>Kurye tarayıcısının gönderdiği konum (POST /api/courier/location).</summary>
public sealed class CourierLocationInput
{
    [Required(ErrorMessage = "Enlem (lat) zorunludur.")]
    [Range(-90d, 90d, ErrorMessage = "Enlem -90 ile 90 arasında olmalı.")]
    public double? Lat { get; set; }

    [Required(ErrorMessage = "Boylam (lng) zorunludur.")]
    [Range(-180d, 180d, ErrorMessage = "Boylam -180 ile 180 arasında olmalı.")]
    public double? Lng { get; set; }
}

/// <summary>Kurye ekranındaki aşama düğmesi ve "Teslim edilemedi" formu.</summary>
public sealed class CourierAdvanceInput
{
    [Required(ErrorMessage = "Hedef aşama seçilmedi.")]
    public string? ToStatus { get; set; }

    /// <summary>Teslim edilemedi nedeni (FailureReasons.FailureReasonId).</summary>
    public string? FailureReasonId { get; set; }

    [StringLength(300, ErrorMessage = "Not en fazla 300 karakter olabilir.")]
    public string? Note { get; set; }
}

public sealed record CourierHomeViewModel(bool HasCourierRecord, IReadOnlyList<KuryeOps.Web.Services.Couriers.CourierDeliveryVm> Deliveries,
    KuryeOps.Web.Services.Couriers.RoutePlanResult? Plan = null);
