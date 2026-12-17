using KuryeOps.Web.Models.Identity;
using Microsoft.AspNetCore.Identity;

namespace KuryeOps.Web.Services.Account;

public sealed record AccountProfile(string UserId, string FullName, string? Email, string? PhoneNumber);

/// <summary>/Hesap'ın Identity işlemleri (üyelik bilgisi, şifre). Testte sahte uygulama kullanılır.</summary>
public interface IAccountProfiles
{
    Task<AccountProfile?> GetAsync(string userId, CancellationToken ct = default);
    Task<bool> UpdateAsync(string userId, string fullName, string? phoneNumber, CancellationToken ct = default);
    /// <summary>Başarısızsa Türkçe hata metni.</summary>
    Task<string?> ChangePasswordAsync(string userId, string currentPassword, string newPassword, CancellationToken ct = default);
}

public sealed class IdentityAccountProfiles(UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn) : IAccountProfiles
{
    public async Task<AccountProfile?> GetAsync(string userId, CancellationToken ct = default) =>
        await users.FindByIdAsync(userId) is { } u ? new AccountProfile(u.Id, u.FullName, u.Email, u.PhoneNumber) : null;

    public async Task<bool> UpdateAsync(string userId, string fullName, string? phoneNumber, CancellationToken ct = default)
    {
        if (await users.FindByIdAsync(userId) is not { } u) return false;
        u.FullName = fullName;
        u.PhoneNumber = phoneNumber;
        return (await users.UpdateAsync(u)).Succeeded;
    }

    public async Task<string?> ChangePasswordAsync(string userId, string currentPassword, string newPassword, CancellationToken ct = default)
    {
        if (await users.FindByIdAsync(userId) is not { } u) return "Kullanıcı bulunamadı.";
        var result = await users.ChangePasswordAsync(u, currentPassword, newPassword);
        if (!result.Succeeded)
            return result.Errors.Any(e => e.Code == "PasswordMismatch")
                ? "Mevcut şifre yanlış."
                : "Yeni şifre kurallara uymuyor: en az 8 karakter, büyük ve küçük harf, rakam ve özel karakter.";
        await signIn.RefreshSignInAsync(u);   // güvenlik damgası değişti: oturum yenilenir
        return null;
    }
}
