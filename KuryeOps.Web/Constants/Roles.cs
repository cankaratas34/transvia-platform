namespace KuryeOps.Web.Constants;

/// <summary>Uygulamadaki Identity rol adları. [Authorize(Roles = ...)] içinde bu sabitler kullanılır.</summary>
public static class Roles
{
    public const string Admin = "Admin";
    public const string Dispatcher = "Dispatcher";
    public const string Courier = "Courier";
    public const string Customer = "Customer";

    /// <summary>Operasyon paneline erişebilen roller.</summary>
    public const string Operations = Admin + "," + Dispatcher;

    public static readonly string[] All = [Admin, Dispatcher, Courier, Customer];
}
