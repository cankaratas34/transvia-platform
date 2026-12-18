using System.ComponentModel.DataAnnotations;
using KuryeOps.Web.Services.Admin;
using Microsoft.AspNetCore.Http;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Models.ViewModels.Admin;

public sealed class CourierForm
{
    [Display(Name = "Ad soyad")]
    [Required(ErrorMessage = Msg.Required), StringLength(100, ErrorMessage = Msg.Length)]
    public string? FullName { get; set; }

    [Display(Name = "Telefon", Description = "Ör. 0555 000 00 00")]
    [Required(ErrorMessage = Msg.Required), StringLength(20, ErrorMessage = Msg.Length), Phone(ErrorMessage = Msg.Phone)]
    public string? Phone { get; set; }

    [Display(Name = "Merkez"), Lookup("hubs")]
    public int? HubId { get; set; }

    [Display(Name = "Araç"), Lookup("vehicles")]
    public int? VehicleId { get; set; }

    [Display(Name = "Durum"), Lookup("status")]
    [Required(ErrorMessage = Msg.Required)]
    public string? Status { get; set; } = "Offline";

    [Display(Name = "Aynı anda en fazla teslimat")]
    [Range(1, 20, ErrorMessage = Msg.Range)]
    public int MaxActiveOrders { get; set; } = 4;

    [Display(Name = "İşe giriş tarihi")]
    [Required(ErrorMessage = Msg.Required)]
    public DateOnly? HireDate { get; set; } = TrTime.Today(TimeProvider.System);

    [Display(Name = "Etkin")]
    public bool IsActive { get; set; } = true;

    [Display(Name = "Çalıştığı bölgeler", Description = "Otomatik atama yalnızca bu bölgelerdeki siparişleri bu kuryeye verir."), Lookup("zones")]
    public List<int> ZoneIds { get; set; } = [];

    [Display(Name = "Bugünkü vardiyaları", Description = "Bugün için CourierShifts kayıtları; geçmiş günler değişmez."), Lookup("shifts")]
    public List<int> ShiftIds { get; set; } = [];
}

public sealed class VehicleForm
{
    [Display(Name = "Plaka")]
    [Required(ErrorMessage = Msg.Required), StringLength(20, ErrorMessage = Msg.Length)]
    public string? PlateNo { get; set; }

    [Display(Name = "Araç tipi"), Lookup("types")]
    [Required(ErrorMessage = Msg.Required)]
    public int? VehicleTypeId { get; set; }

    [Display(Name = "Merkez"), Lookup("hubs")]
    public int? HubId { get; set; }

    [Display(Name = "Marka")]
    [StringLength(50, ErrorMessage = Msg.Length)]
    public string? Brand { get; set; }

    [Display(Name = "Model")]
    [StringLength(50, ErrorMessage = Msg.Length)]
    public string? Model { get; set; }

    [Display(Name = "Durum"), Lookup("status")]
    [Required(ErrorMessage = Msg.Required)]
    public string? Status { get; set; } = "Available";
}

public sealed class VehicleTypeForm
{
    [Display(Name = "Araç tipi")]
    [Required(ErrorMessage = Msg.Required), StringLength(50, ErrorMessage = Msg.Length)]
    public string? TypeName { get; set; }

    [Display(Name = "Azami yük (kg)")]
    [Range(0.1, 100000.0, ErrorMessage = Msg.Range)]
    public decimal MaxLoadKg { get; set; }

    [Display(Name = "Ortalama hız (km/sa)", Description = "Tahmini teslim süresi bu hızla hesaplanır.")]
    [Range(1.0, 200.0, ErrorMessage = Msg.Range)]
    public decimal AvgSpeedKmh { get; set; }
}

public sealed class MaintenanceForm
{
    [Display(Name = "Araç"), Lookup("vehicles")]
    [Required(ErrorMessage = Msg.Required)]
    public int? VehicleId { get; set; }

    [Display(Name = "Tarih")]
    [Required(ErrorMessage = Msg.Required)]
    public DateOnly? MaintenanceDate { get; set; } = TrTime.Today(TimeProvider.System);

    [Display(Name = "Bakım türü", Description = "Ör. Yağ değişimi, lastik")]
    [Required(ErrorMessage = Msg.Required), StringLength(60, ErrorMessage = Msg.Length)]
    public string? MaintenanceType { get; set; }

    [Display(Name = "Tutar (₺)")]
    [Range(0.0, 1000000.0, ErrorMessage = Msg.Range)]
    public decimal Cost { get; set; }

    [Display(Name = "Açıklama"), DataType(DataType.MultilineText)]
    [StringLength(300, ErrorMessage = Msg.Length)]
    public string? Description { get; set; }
}

public sealed class FuelLogForm
{
    [Display(Name = "Araç"), Lookup("vehicles")]
    [Required(ErrorMessage = Msg.Required)]
    public int? VehicleId { get; set; }

    [Display(Name = "Kurye"), Lookup("couriers")]
    public int? CourierId { get; set; }

    [Display(Name = "Tarih")]
    [Required(ErrorMessage = Msg.Required)]
    public DateOnly? LogDate { get; set; } = TrTime.Today(TimeProvider.System);

    [Display(Name = "Litre")]
    [Range(0.01, 10000.0, ErrorMessage = Msg.Range)]
    public decimal Liters { get; set; }

    [Display(Name = "Tutar (₺)")]
    [Range(0.0, 1000000.0, ErrorMessage = Msg.Range)]
    public decimal TotalCost { get; set; }

    [Display(Name = "Kilometre sayacı")]
    [Range(0, 5000000, ErrorMessage = Msg.Range)]
    public int? OdometerKm { get; set; }
}

public sealed class CourierDocumentForm
{
    [Display(Name = "Kurye"), Lookup("couriers"), CreateOnly]
    [Required(ErrorMessage = Msg.Required)]
    public int? CourierId { get; set; }

    [Display(Name = "Belge türü", Description = "Ör. Ehliyet, SRC belgesi, adli sicil kaydı")]
    [Required(ErrorMessage = Msg.Required), StringLength(40, ErrorMessage = Msg.Length)]
    public string? DocumentType { get; set; }

    [Display(Name = "Belge numarası")]
    [StringLength(40, ErrorMessage = Msg.Length)]
    public string? DocumentNo { get; set; }

    [Display(Name = "Geçerlilik bitişi")]
    public DateOnly? ExpiryDate { get; set; }

    [Display(Name = "Durum"), Lookup("status")]
    [Required(ErrorMessage = Msg.Required)]
    public string? Status { get; set; } = "Pending";

    [Display(Name = "Dosya", Description = "pdf, jpg ya da png; en fazla 5 MB. Düzenlemede boş bırakılırsa mevcut dosya korunur.")]
    public IFormFile? File { get; set; }
}

public sealed class HubForm
{
    [Display(Name = "Merkez adı")]
    [Required(ErrorMessage = Msg.Required), StringLength(80, ErrorMessage = Msg.Length)]
    public string? HubName { get; set; }

    [Display(Name = "Bölge"), Lookup("zones")]
    [Required(ErrorMessage = Msg.Required)]
    public int? ZoneId { get; set; }

    [Display(Name = "Adres"), DataType(DataType.MultilineText)]
    [StringLength(250, ErrorMessage = Msg.Length)]
    public string? AddressLine { get; set; }

    [Display(Name = "Enlem", Description = "Ör. 40,9901")]
    [Range(-90.0, 90.0, ErrorMessage = Msg.Range)]
    public decimal Lat { get; set; }

    [Display(Name = "Boylam", Description = "Ör. 29,0293")]
    [Range(-180.0, 180.0, ErrorMessage = Msg.Range)]
    public decimal Lng { get; set; }

    [Display(Name = "Etkin")]
    public bool IsActive { get; set; } = true;
}

public sealed class ShiftForm
{
    [Display(Name = "Vardiya adı")]
    [Required(ErrorMessage = Msg.Required), StringLength(50, ErrorMessage = Msg.Length)]
    public string? ShiftName { get; set; }

    [Display(Name = "Başlangıç")]
    [Required(ErrorMessage = Msg.Required)]
    public TimeOnly? StartTime { get; set; }

    [Display(Name = "Bitiş", Description = "Başlangıçtan önceyse vardiya gece yarısını geçer.")]
    [Required(ErrorMessage = Msg.Required)]
    public TimeOnly? EndTime { get; set; }
}
