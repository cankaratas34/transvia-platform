namespace KuryeOps.Web.Models.ViewModels.Admin;

/// <summary>Yönetim formlarının Türkçe doğrulama kalıpları ({0} alan adı).</summary>
public static class Msg
{
    public const string Required = "{0} zorunludur.";
    public const string Length = "{0} en fazla {1} karakter olabilir.";
    public const string Range = "{0} {1} ile {2} arasında olmalı.";
    public const string Email = "{0} geçerli bir e-posta adresi olmalı.";
    public const string Phone = "{0} geçerli bir telefon numarası olmalı.";
    public const string Color = "{0} #rrggbb biçiminde olmalı.";
}
