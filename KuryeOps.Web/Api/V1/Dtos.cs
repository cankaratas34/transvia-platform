using System.ComponentModel.DataAnnotations;

namespace KuryeOps.Web.Api.V1;

// Dış mağaza API'sinin (/api/v1) istek ve yanıt biçimleri. Entity'ler dışarı açılmaz ve bind edilmez.

public sealed class CreateOrderRequest
{
    [StringLength(100, ErrorMessage = "Dış referans en fazla {1} karakter olabilir.")]
    public string? ExternalRef { get; set; }

    [Required(ErrorMessage = "Müşteri bilgisi zorunludur.")]
    public CustomerInput? Customer { get; set; }

    [Required(ErrorMessage = "Teslimat adresi zorunludur.")]
    public DropoffInput? Dropoff { get; set; }

    [Required(ErrorMessage = "En az bir ürün gönderilmelidir.")]
    [MinLength(1, ErrorMessage = "En az bir ürün gönderilmelidir.")]
    [MaxLength(100, ErrorMessage = "Bir siparişte en fazla {1} kalem olabilir.")]
    public List<ItemInput>? Items { get; set; }

    [Range(0.01, 1000, ErrorMessage = "Ağırlık {1} ile {2} kg arasında olmalı.")]
    public decimal WeightKg { get; set; } = 0.5m;

    [Required(ErrorMessage = "Servis seviyesi zorunludur.")]
    [RegularExpression("^(express|standard|scheduled)$", ErrorMessage = "Servis seviyesi express, standard ya da scheduled olmalı.")]
    public string? ServiceLevel { get; set; }

    /// <summary>İsteğe bağlı kupon kodu (büyük/küçük harf duyarsız); geçerliyse teslimat ücretinden düşülür.</summary>
    [StringLength(30, ErrorMessage = "Kupon kodu en fazla {1} karakter olabilir.")]
    public string? CouponCode { get; set; }
}

public sealed class CustomerInput
{
    [Required(ErrorMessage = "Müşteri adı zorunludur.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Müşteri adı {2} ile {1} karakter arasında olmalı.")]
    public string? Name { get; set; }

    [Required(ErrorMessage = "Müşteri telefonu zorunludur.")]
    [RegularExpression(@"^\+?[0-9 ()\-]{7,20}$", ErrorMessage = "Telefon numarası geçersiz.")]
    public string? Phone { get; set; }

    [EmailAddress(ErrorMessage = "E-posta adresi geçersiz.")]
    [StringLength(150, ErrorMessage = "E-posta en fazla {1} karakter olabilir.")]
    public string? Email { get; set; }
}

public sealed class DropoffInput
{
    [Required(ErrorMessage = "Adres zorunludur.")]
    [StringLength(250, MinimumLength = 5, ErrorMessage = "Adres {2} ile {1} karakter arasında olmalı.")]
    public string? Address { get; set; }

    [Required(ErrorMessage = "Enlem (lat) zorunludur.")]
    [Range(-90, 90, ErrorMessage = "Enlem -90 ile 90 arasında olmalı.")]
    public decimal? Lat { get; set; }

    [Required(ErrorMessage = "Boylam (lng) zorunludur.")]
    [Range(-180, 180, ErrorMessage = "Boylam -180 ile 180 arasında olmalı.")]
    public decimal? Lng { get; set; }

    public int? ZoneId { get; set; }
}

public sealed class ItemInput
{
    [StringLength(30, ErrorMessage = "SKU en fazla {1} karakter olabilir.")]
    public string? Sku { get; set; }

    [Required(ErrorMessage = "Ürün adı zorunludur.")]
    [StringLength(150, ErrorMessage = "Ürün adı en fazla {1} karakter olabilir.")]
    public string? Name { get; set; }

    [Range(1, 999, ErrorMessage = "Adet {1} ile {2} arasında olmalı.")]
    public int Quantity { get; set; } = 1;
}

public sealed class CancelOrderRequest
{
    [StringLength(300, ErrorMessage = "İptal nedeni en fazla {1} karakter olabilir.")]
    public string? Reason { get; set; }
}

public sealed record OrderEventDto(DateTime At, string Status, string StatusLabel, string? Note);

public sealed record OrderStatusResponse(
    string OrderNo,
    string? ExternalRef,
    string Status,
    string StatusLabel,
    DateTime CreatedAt,
    DateTime? PromisedAt,
    string TrackingUrl,
    string? CourierName,
    IReadOnlyList<OrderEventDto> Events);
