using Microsoft.AspNetCore.Identity;

namespace KuryeOps.Web.Models.Identity;

/// <summary>
/// Identity kullanıcısı. Couriers.UserId ve Customers.UserId bu sınıfın Id değerini tutar
/// (iki ayrı DbContext olduğu için veritabanında FK yoktur).
/// </summary>
public class ApplicationUser : IdentityUser
{
    public string FullName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public bool IsActive { get; set; } = true;
}
