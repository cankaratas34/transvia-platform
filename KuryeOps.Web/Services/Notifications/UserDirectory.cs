using System.Security.Claims;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Models.Identity;
using Microsoft.AspNetCore.Identity;

namespace KuryeOps.Web.Services.Notifications;

/// <summary>Bildirim alıcıları: rol ve firma üyeliği Identity'de (auth şeması); alan veritabanı bunu bilmez.</summary>
public interface IUserDirectory
{
    /// <summary>Etkin, bu roldeki kullanıcıların kimlikleri.</summary>
    Task<IReadOnlyList<string>> UserIdsInRoleAsync(string role, CancellationToken ct = default);

    /// <summary>
    /// Firmanın yöneticileri (merchant_id + company_manager=true claim'i). Yöneticisi yoksa firmanın tüm
    /// MerchantStaff kullanıcıları (bildirim kimseye gitmeden kaybolmasın).
    /// </summary>
    Task<IReadOnlyList<string>> CompanyManagerIdsAsync(int merchantId, CancellationToken ct = default);
}

public sealed class IdentityUserDirectory(UserManager<ApplicationUser> users) : IUserDirectory
{
    public async Task<IReadOnlyList<string>> UserIdsInRoleAsync(string role, CancellationToken ct = default) =>
        (await users.GetUsersInRoleAsync(role)).Where(u => u.IsActive).Select(u => u.Id).ToList();

    public async Task<IReadOnlyList<string>> CompanyManagerIdsAsync(int merchantId, CancellationToken ct = default)
    {
        var staff = (await users.GetUsersForClaimAsync(new Claim(AppClaims.MerchantId, merchantId.ToString()))).Where(u => u.IsActive).ToList();
        var managers = new List<string>();
        foreach (var u in staff)
            if ((await users.GetClaimsAsync(u)).Any(c => c.Type == AppClaims.CompanyManager && c.Value == "true")) managers.Add(u.Id);
        return managers.Count > 0 ? managers : staff.Select(u => u.Id).ToList();
    }
}
