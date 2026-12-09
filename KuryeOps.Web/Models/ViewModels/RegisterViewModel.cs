using System.ComponentModel.DataAnnotations;

namespace KuryeOps.Web.Models.ViewModels;

/// <summary>Müşteri kaydı. Rol seçimi yoktur: bu formdan yalnızca Customer hesabı açılır.</summary>
public class RegisterViewModel
{
    [Required(ErrorMessage = "Ad soyad zorunludur.")]
    [StringLength(100, MinimumLength = 3, ErrorMessage = "Ad soyad {2} ile {1} karakter arasında olmalı.")]
    [Display(Name = "Ad soyad")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "E-posta adresi zorunludur.")]
    [EmailAddress(ErrorMessage = "Geçerli bir e-posta adresi girin.")]
    [StringLength(150, ErrorMessage = "E-posta en fazla {1} karakter olabilir.")]
    [Display(Name = "E-posta")]
    public string Email { get; set; } = string.Empty;

    [Phone(ErrorMessage = "Geçerli bir telefon numarası girin.")]
    [StringLength(20, ErrorMessage = "Telefon en fazla {1} karakter olabilir.")]
    [Display(Name = "Telefon (isteğe bağlı)")]
    public string? Phone { get; set; }

    [Required(ErrorMessage = "Parola zorunludur.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Parola en az {2} karakter olmalı.")]
    [DataType(DataType.Password)]
    [Display(Name = "Parola")]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Parola tekrarı zorunludur.")]
    [DataType(DataType.Password)]
    [Compare(nameof(Password), ErrorMessage = "Parolalar eşleşmiyor.")]
    [Display(Name = "Parola (tekrar)")]
    public string ConfirmPassword { get; set; } = string.Empty;
}
