using System.ComponentModel.DataAnnotations;
using KuryeOps.Web.Services.Admin;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Models.ViewModels.Admin;

public sealed class SlaPolicyForm
{
    [Display(Name = "Politika adı")]
    [Required(ErrorMessage = Msg.Required), StringLength(50, ErrorMessage = Msg.Length)]
    public string? PolicyName { get; set; }

    [Display(Name = "API kodu", Description = "Mağaza API'sindeki serviceLevel (express, standard, scheduled)."), CreateOnly]
    [StringLength(20, ErrorMessage = Msg.Length)]
    [RegularExpression("^[a-z0-9_]+$", ErrorMessage = "{0} küçük harf, rakam ve alt çizgi içerebilir.")]
    public string? Code { get; set; }

    [Display(Name = "Hedef süre (dk)", Description = "Söz verilen teslim süresi.")]
    [Range(1, 10080, ErrorMessage = Msg.Range)]
    public int TargetMinutes { get; set; }

    [Display(Name = "Uyarı süresi (dk)", Description = "Bu kadar dakika geçince sipariş risk sayılır; hedef süreyi aşamaz.")]
    [Range(1, 10080, ErrorMessage = Msg.Range)]
    public int WarnMinutes { get; set; }
}

public sealed class PricingRuleForm
{
    [Display(Name = "Tarife adı")]
    [Required(ErrorMessage = Msg.Required), StringLength(80, ErrorMessage = Msg.Length)]
    public string? RuleName { get; set; }

    [Display(Name = "Bölge", Description = "Boş bırakılırsa tüm bölgeler."), Lookup("zones")]
    public int? ZoneId { get; set; }

    [Display(Name = "Açılış ücreti (₺)")]
    [Range(0.0, 100000.0, ErrorMessage = Msg.Range)]
    public decimal BaseFee { get; set; }

    [Display(Name = "Km ücreti (₺)")]
    [Range(0.0, 10000.0, ErrorMessage = Msg.Range)]
    public decimal PerKmFee { get; set; }

    [Display(Name = "Kg ücreti (₺)")]
    [Range(0.0, 10000.0, ErrorMessage = Msg.Range)]
    public decimal PerKgFee { get; set; }

    [Display(Name = "En düşük ücret (₺)")]
    [Range(0.0, 100000.0, ErrorMessage = Msg.Range)]
    public decimal MinFee { get; set; }

    [Display(Name = "Etkin")]
    public bool IsActive { get; set; } = true;
}

public sealed class CouponForm
{
    [Display(Name = "Kupon kodu", Description = "Büyük harf ve rakam; API'de couponCode ile gönderilir.")]
    [Required(ErrorMessage = Msg.Required), StringLength(30, ErrorMessage = Msg.Length)]
    [RegularExpression("^[A-Za-z0-9_-]+$", ErrorMessage = "{0} yalnızca harf, rakam, - ve _ içerebilir.")]
    public string? Code { get; set; }

    [Display(Name = "İndirim türü"), Lookup("types")]
    [Required(ErrorMessage = Msg.Required)]
    public string? DiscountType { get; set; } = "Amount";

    [Display(Name = "İndirim değeri", Description = "Tutar ise ₺, yüzde ise 1–100.")]
    [Range(0.01, 100000.0, ErrorMessage = Msg.Range)]
    public decimal DiscountValue { get; set; }

    [Display(Name = "Başlangıç")]
    [Required(ErrorMessage = Msg.Required)]
    public DateOnly? ValidFrom { get; set; } = TrTime.Today(TimeProvider.System);

    [Display(Name = "Bitiş")]
    [Required(ErrorMessage = Msg.Required)]
    public DateOnly? ValidTo { get; set; } = TrTime.Today(TimeProvider.System).AddDays(30);

    [Display(Name = "Kullanım hakkı")]
    [Range(1, 1000000, ErrorMessage = Msg.Range)]
    public int MaxUses { get; set; } = 100;

    [Display(Name = "Etkin")]
    public bool IsActive { get; set; } = true;
}

public sealed class PaymentMethodForm
{
    [Display(Name = "Ödeme yöntemi")]
    [Required(ErrorMessage = Msg.Required), StringLength(50, ErrorMessage = Msg.Length)]
    public string? MethodName { get; set; }

    [Display(Name = "Etkin")]
    public bool IsActive { get; set; } = true;
}

public sealed class SectorProfileForm
{
    [Display(Name = "Profil adı")]
    [Required(ErrorMessage = Msg.Required), StringLength(60, ErrorMessage = Msg.Length)]
    public string? ProfileName { get; set; }

    [Display(Name = "Vurgu rengi"), UIHint("color")]
    [Required(ErrorMessage = Msg.Required)]
    [RegularExpression("^#[0-9a-fA-F]{6}$", ErrorMessage = Msg.Color)]
    public string? AccentColor { get; set; }

    [Display(Name = "Taşıyıcı terimi", Description = "Ör. Kurye, Sürücü, Gemi")]
    [Required(ErrorMessage = Msg.Required), StringLength(30, ErrorMessage = Msg.Length)]
    public string? UnitTerm { get; set; }

    [Display(Name = "Gönderi terimi", Description = "Ör. Sipariş, Kargo, Sevkiyat")]
    [Required(ErrorMessage = Msg.Required), StringLength(30, ErrorMessage = Msg.Length)]
    public string? ItemTerm { get; set; }

    [Display(Name = "Harita katmanı"), Lookup("layers")]
    [Required(ErrorMessage = Msg.Required)]
    public string? MapLayer { get; set; }

    [Display(Name = "Etkin")]
    public bool IsActive { get; set; } = true;
}

public sealed class CustomerForm
{
    [Display(Name = "Ad soyad")]
    [Required(ErrorMessage = Msg.Required), StringLength(100, ErrorMessage = Msg.Length)]
    public string? FullName { get; set; }

    [Display(Name = "E-posta")]
    [StringLength(150, ErrorMessage = Msg.Length), EmailAddress(ErrorMessage = Msg.Email)]
    public string? Email { get; set; }

    [Display(Name = "Telefon")]
    [StringLength(20, ErrorMessage = Msg.Length), Phone(ErrorMessage = Msg.Phone)]
    public string? Phone { get; set; }

    [Display(Name = "Müşteri türü"), Lookup("types")]
    [Required(ErrorMessage = Msg.Required)]
    public string? CustomerType { get; set; }
}

/// <summary>Salt okunur ekranlar (faturalar, ödemeler, puanlar, denetim) için boş form; düzenleme yok.</summary>
public sealed class NoForm;
