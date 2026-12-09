using System.ComponentModel.DataAnnotations;
using KuryeOps.Web.Services.Admin;

namespace KuryeOps.Web.Models.ViewModels.Admin;

public sealed class PackageTypeForm
{
    [Display(Name = "Paket tipi")]
    [Required(ErrorMessage = Msg.Required), StringLength(50, ErrorMessage = Msg.Length)]
    public string? TypeName { get; set; }

    [Display(Name = "Azami ağırlık (kg)")]
    [Range(0.01, 999999, ErrorMessage = Msg.Range)]
    public decimal MaxWeightKg { get; set; }

    [Display(Name = "Kırılabilir")]
    public bool IsFragile { get; set; }
}

public sealed class MerchantForm
{
    [Display(Name = "Mağaza adı")]
    [Required(ErrorMessage = Msg.Required), StringLength(120, ErrorMessage = Msg.Length)]
    public string? MerchantName { get; set; }

    [Display(Name = "Telefon")]
    [StringLength(20, ErrorMessage = Msg.Length), Phone(ErrorMessage = Msg.Phone)]
    public string? Phone { get; set; }

    [Display(Name = "Bölge"), Lookup("zones")]
    [Required(ErrorMessage = Msg.Required)]
    public int? ZoneId { get; set; }

    [Display(Name = "Sektör profili", Description = "Durum akışı ve ekran terimleri bu profile göre."), Lookup("profiles")]
    public int? SectorProfileId { get; set; }

    [Display(Name = "Adres"), DataType(DataType.MultilineText)]
    [StringLength(250, ErrorMessage = Msg.Length)]
    public string? AddressLine { get; set; }

    [Display(Name = "Etkin")]
    public bool IsActive { get; set; } = true;
}

public sealed class ProductCategoryForm
{
    [Display(Name = "Kategori")]
    [Required(ErrorMessage = Msg.Required), StringLength(80, ErrorMessage = Msg.Length)]
    public string? CategoryName { get; set; }
}

public sealed class ProductForm
{
    [Display(Name = "Mağaza"), Lookup("merchants")]
    [Required(ErrorMessage = Msg.Required)]
    public int? MerchantId { get; set; }

    [Display(Name = "Kategori"), Lookup("categories")]
    [Required(ErrorMessage = Msg.Required)]
    public int? ProductCategoryId { get; set; }

    [Display(Name = "Ürün adı")]
    [Required(ErrorMessage = Msg.Required), StringLength(120, ErrorMessage = Msg.Length)]
    public string? ProductName { get; set; }

    [Display(Name = "Stok kodu (SKU)")]
    [Required(ErrorMessage = Msg.Required), StringLength(30, ErrorMessage = Msg.Length)]
    public string? Sku { get; set; }

    [Display(Name = "Fiyat (₺)")]
    [Range(0.0, 1000000.0, ErrorMessage = Msg.Range)]
    public decimal Price { get; set; }

    [Display(Name = "Ağırlık (kg)")]
    [Range(0.01, 1000.0, ErrorMessage = Msg.Range)]
    public decimal WeightKg { get; set; } = 0.5m;

    [Display(Name = "Stok adedi")]
    [Range(0, 1000000, ErrorMessage = Msg.Range)]
    public int StockQty { get; set; }

    [Display(Name = "Satışta")]
    public bool IsActive { get; set; } = true;
}
