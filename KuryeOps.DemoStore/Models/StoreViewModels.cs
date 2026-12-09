using System.ComponentModel.DataAnnotations;

namespace KuryeOps.DemoStore.Models;

public sealed record CartLine(Product Product, int Quantity)
{
    public decimal Total => Product.Price * Quantity;
}

public sealed record CartViewModel(IReadOnlyList<CartLine> Lines)
{
    public decimal Total => Lines.Sum(l => l.Total);
    public int Count => Lines.Sum(l => l.Quantity);
}

/// <summary>Ödeme formu (kapıda ödeme; kart bilgisi alınmaz).</summary>
public sealed class CheckoutInput
{
    [Required(ErrorMessage = "Ad soyad zorunludur.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Ad soyad {2} ile {1} karakter arasında olmalı.")]
    [Display(Name = "Ad soyad")]
    public string? Name { get; set; }

    [Required(ErrorMessage = "Telefon zorunludur.")]
    [RegularExpression(@"^\+?[0-9 ()\-]{7,20}$", ErrorMessage = "Telefon numarası geçersiz.")]
    [Display(Name = "Telefon")]
    public string? Phone { get; set; }

    [EmailAddress(ErrorMessage = "E-posta adresi geçersiz.")]
    [StringLength(150, ErrorMessage = "E-posta en fazla {1} karakter olabilir.")]
    [Display(Name = "E-posta (isteğe bağlı)")]
    public string? Email { get; set; }

    [Required(ErrorMessage = "Semt seçin.")]
    [Display(Name = "Semt")]
    public string? District { get; set; }

    [Required(ErrorMessage = "Adres zorunludur.")]
    [StringLength(200, MinimumLength = 5, ErrorMessage = "Adres {2} ile {1} karakter arasında olmalı.")]
    [Display(Name = "Açık adres")]
    public string? Address { get; set; }

    [Required(ErrorMessage = "Teslimat seçeneği seçin.")]
    [RegularExpression("^(express|standard)$", ErrorMessage = "Teslimat seçeneği geçersiz.")]
    public string ServiceLevel { get; set; } = "express";
}

public sealed record CheckoutViewModel(CartViewModel Cart, CheckoutInput Input, string? Error);
