using System.ComponentModel.DataAnnotations;
using KuryeOps.Web.Services.Admin;

namespace KuryeOps.Web.Models.ViewModels.Admin;

public sealed class IncidentForm
{
    [Display(Name = "Sipariş", Description = "Son 300 sipariş listelenir."), Lookup("orders"), CreateOnly]
    [Required(ErrorMessage = Msg.Required)]
    public int? OrderId { get; set; }

    [Display(Name = "Olay tipi"), Lookup("types")]
    [Required(ErrorMessage = Msg.Required)]
    public int? IncidentTypeId { get; set; }

    [Display(Name = "Önem"), Lookup("severity")]
    [Required(ErrorMessage = Msg.Required)]
    public string? Severity { get; set; } = "Medium";

    [Display(Name = "Durum"), Lookup("status")]
    [Required(ErrorMessage = Msg.Required)]
    public string? Status { get; set; } = "Open";

    [Display(Name = "Açıklama"), DataType(DataType.MultilineText)]
    [StringLength(500, ErrorMessage = Msg.Length)]
    public string? Description { get; set; }
}

public sealed class CompensationForm
{
    [Display(Name = "Olay"), Lookup("incidents"), CreateOnly]
    [Required(ErrorMessage = Msg.Required)]
    public int? IncidentId { get; set; }

    [Display(Name = "Tutar (₺)")]
    [Range(0.01, 100000.0, ErrorMessage = Msg.Range)]
    public decimal Amount { get; set; }

    [Display(Name = "Durum"), Lookup("status")]
    [Required(ErrorMessage = Msg.Required)]
    public string? Status { get; set; } = "Pending";
}

public sealed class ReturnRequestForm
{
    [Display(Name = "Neden"), DataType(DataType.MultilineText)]
    [Required(ErrorMessage = Msg.Required), StringLength(300, ErrorMessage = Msg.Length)]
    public string? Reason { get; set; }

    [Display(Name = "Durum"), Lookup("status")]
    [Required(ErrorMessage = Msg.Required)]
    public string? Status { get; set; }
}

public sealed class FailureReasonForm
{
    [Display(Name = "Neden")]
    [Required(ErrorMessage = Msg.Required), StringLength(100, ErrorMessage = Msg.Length)]
    public string? ReasonName { get; set; }
}

public sealed class IncidentTypeForm
{
    [Display(Name = "Olay tipi")]
    [Required(ErrorMessage = Msg.Required), StringLength(60, ErrorMessage = Msg.Length)]
    public string? TypeName { get; set; }

    [Display(Name = "Kod", Description = "Büyük harf, rakam ve alt çizgi (ör. DAMAGED). SLA_RISK ve SLA_LATE sisteme aittir.")]
    [StringLength(30, ErrorMessage = Msg.Length)]
    [RegularExpression("^[A-Z0-9_]+$", ErrorMessage = "{0} yalnızca büyük harf, rakam ve alt çizgi içerebilir.")]
    public string? Code { get; set; }
}
