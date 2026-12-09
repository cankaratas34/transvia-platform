using System.ComponentModel.DataAnnotations;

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
