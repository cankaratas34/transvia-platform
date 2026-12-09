using System.ComponentModel.DataAnnotations;

namespace KuryeOps.Web.Models.ViewModels.Admin;

public sealed class ZoneForm
{
    [Display(Name = "Bölge adı")]
    [Required(ErrorMessage = Msg.Required), StringLength(80, ErrorMessage = Msg.Length)]
    public string? ZoneName { get; set; }

    [Display(Name = "Şehir")]
    [Required(ErrorMessage = Msg.Required), StringLength(60, ErrorMessage = Msg.Length)]
    public string? City { get; set; } = "İstanbul";

    [Display(Name = "Merkez enlem", Description = "Ör. 40,9901")]
    [Range(-90.0, 90.0, ErrorMessage = Msg.Range)]
    public decimal CenterLat { get; set; }

    [Display(Name = "Merkez boylam", Description = "Ör. 29,0293")]
    [Range(-180.0, 180.0, ErrorMessage = Msg.Range)]
    public decimal CenterLng { get; set; }

    [Display(Name = "Trafik katsayısı", Description = "O saat için trafik ölçümü yoksa kullanılır (1 = akıcı, 2 = iki kat yavaş).")]
    [Range(0.5, 4.0, ErrorMessage = Msg.Range)]
    public decimal TrafficFactor { get; set; } = 1m;

    [Display(Name = "Etkin")]
    public bool IsActive { get; set; } = true;
}
