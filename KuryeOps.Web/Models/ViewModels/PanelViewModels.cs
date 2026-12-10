using System.ComponentModel.DataAnnotations;
using KuryeOps.Web.Services.Api;
using KuryeOps.Web.Services.Orders;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace KuryeOps.Web.Models.ViewModels;

// Firma paneli formları. Entity'ler doğrudan bind edilmez.

public sealed class OrdersIndexViewModel
{
    public required IReadOnlyList<OrderListItem> Orders { get; init; }
    public string? Filter { get; init; }
    public bool ShowMerchant { get; init; }
    public required IReadOnlyList<SelectListItem> Filters { get; init; }
}

public sealed class OrderDetailsViewModel
{
    public required OrderDetail Detail { get; init; }
    public required string TrackingUrl { get; init; }
    public AssignInput Assign { get; init; } = new();
}

public sealed class AdvanceInput
{
    [Required(ErrorMessage = "Hedef aşama seçilmedi.")]
    [StringLength(20)]
    public string ToStatus { get; set; } = string.Empty;
}

public sealed class AssignInput
{
    [Required(ErrorMessage = "Kurye seçin.")]
    [Range(1, int.MaxValue, ErrorMessage = "Kurye seçin.")]
    [Display(Name = "Kurye")]
    public int? CourierId { get; set; }
}

public sealed class CreateApiKeyInput
{
    [Required(ErrorMessage = "Mağaza seçin.")]
    [Range(1, int.MaxValue, ErrorMessage = "Mağaza seçin.")]
    [Display(Name = "Mağaza")]
    public int? MerchantId { get; set; }

    [Required(ErrorMessage = "Anahtar adı zorunludur.")]
    [StringLength(60, MinimumLength = 2, ErrorMessage = "Anahtar adı {2} ile {1} karakter arasında olmalı.")]
    [Display(Name = "Anahtar adı")]
    public string Name { get; set; } = string.Empty;

    /// <summary>Seçilen kapsamlar; hiçbiri seçilmezse tüm kapsamlar verilir.</summary>
    public List<string> Scopes { get; set; } = [.. KuryeOps.Web.Services.Api.ApiScopes.All];
}

public sealed class CreateWebhookInput
{
    [Required(ErrorMessage = "Mağaza seçin.")]
    [Range(1, int.MaxValue, ErrorMessage = "Mağaza seçin.")]
    [Display(Name = "Mağaza")]
    public int? MerchantId { get; set; }

    [Required(ErrorMessage = "Webhook adresi zorunludur.")]
    [Url(ErrorMessage = "Geçerli bir http(s) adresi girin.")]
    [RegularExpression("^https?://.+", ErrorMessage = "Adres http:// ya da https:// ile başlamalı.")]
    [StringLength(300, ErrorMessage = "Adres en fazla {1} karakter olabilir.")]
    [Display(Name = "Adres")]
    public string Url { get; set; } = string.Empty;

    [StringLength(100, MinimumLength = 16, ErrorMessage = "Sır {2} ile {1} karakter arasında olmalı; boş bırakılırsa üretilir.")]
    [Display(Name = "İmza sırrı (boşsa üretilir)")]
    public string? Secret { get; set; }
}

public sealed class ApiKeysViewModel
{
    public required IntegrationOverview Overview { get; init; }
    public required IReadOnlyList<SelectListItem> Merchants { get; init; }
    public CreateApiKeyInput NewKey { get; init; } = new();
    public CreateWebhookInput NewWebhook { get; init; } = new();

    /// <summary>Az önce üretilen anahtar ya da sır: yalnızca bu yanıtta gösterilir, saklanmaz.</summary>
    public string? RevealTitle { get; init; }
    public string? RevealValue { get; init; }
    public string? RevealNote { get; init; }
}

public sealed record NotificationRow(DateTime CreatedAt, string Channel, string? Recipient, string Title, string? Body, string? OrderNo, string DeliveryStatus);
