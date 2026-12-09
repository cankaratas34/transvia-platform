using System.ComponentModel.DataAnnotations;

namespace KuryeOps.Web.Models.ViewModels;

public class SectorSelectViewModel
{
    [Required(ErrorMessage = "Sektör profili seçilmedi.")]
    [StringLength(30)]
    public string Code { get; set; } = string.Empty;

    public string? ReturnUrl { get; set; }
}
