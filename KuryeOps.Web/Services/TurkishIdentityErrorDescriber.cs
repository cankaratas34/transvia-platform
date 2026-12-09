using Microsoft.AspNetCore.Identity;

namespace KuryeOps.Web.Services;

/// <summary>Identity doğrulama hatalarının Türkçe karşılıkları.</summary>
public sealed class TurkishIdentityErrorDescriber : IdentityErrorDescriber
{
    public override IdentityError DefaultError() => Err(nameof(DefaultError), "Beklenmeyen bir hata oluştu.");
    public override IdentityError ConcurrencyFailure() => Err(nameof(ConcurrencyFailure), "Kayıt başka biri tarafından değiştirildi, sayfayı yenileyip tekrar deneyin.");
    public override IdentityError PasswordMismatch() => Err(nameof(PasswordMismatch), "Parola hatalı.");
    public override IdentityError InvalidToken() => Err(nameof(InvalidToken), "Geçersiz ya da süresi dolmuş bağlantı.");
    public override IdentityError LoginAlreadyAssociated() => Err(nameof(LoginAlreadyAssociated), "Bu hesap başka bir kullanıcıya bağlı.");
    public override IdentityError InvalidUserName(string? userName) => Err(nameof(InvalidUserName), $"'{userName}' kullanıcı adı geçersiz; yalnızca harf ve rakam kullanılabilir.");
    public override IdentityError InvalidEmail(string? email) => Err(nameof(InvalidEmail), $"'{email}' geçerli bir e-posta adresi değil.");
    public override IdentityError DuplicateUserName(string userName) => Err(nameof(DuplicateUserName), $"'{userName}' adresiyle kayıtlı bir hesap zaten var.");
    public override IdentityError DuplicateEmail(string email) => Err(nameof(DuplicateEmail), $"'{email}' adresiyle kayıtlı bir hesap zaten var.");
    public override IdentityError InvalidRoleName(string? role) => Err(nameof(InvalidRoleName), $"'{role}' rol adı geçersiz.");
    public override IdentityError DuplicateRoleName(string role) => Err(nameof(DuplicateRoleName), $"'{role}' rolü zaten var.");
    public override IdentityError UserAlreadyHasPassword() => Err(nameof(UserAlreadyHasPassword), "Kullanıcının zaten bir parolası var.");
    public override IdentityError UserLockoutNotEnabled() => Err(nameof(UserLockoutNotEnabled), "Bu kullanıcı için hesap kilitleme açık değil.");
    public override IdentityError UserAlreadyInRole(string role) => Err(nameof(UserAlreadyInRole), $"Kullanıcı zaten '{role}' rolünde.");
    public override IdentityError UserNotInRole(string role) => Err(nameof(UserNotInRole), $"Kullanıcı '{role}' rolünde değil.");
    public override IdentityError PasswordTooShort(int length) => Err(nameof(PasswordTooShort), $"Parola en az {length} karakter olmalı.");
    public override IdentityError PasswordRequiresUniqueChars(int uniqueChars) => Err(nameof(PasswordRequiresUniqueChars), $"Parolada en az {uniqueChars} farklı karakter olmalı.");
    public override IdentityError PasswordRequiresNonAlphanumeric() => Err(nameof(PasswordRequiresNonAlphanumeric), "Parolada en az bir özel karakter (ör. !, ?, *) olmalı.");
    public override IdentityError PasswordRequiresDigit() => Err(nameof(PasswordRequiresDigit), "Parolada en az bir rakam olmalı.");
    public override IdentityError PasswordRequiresLower() => Err(nameof(PasswordRequiresLower), "Parolada en az bir küçük harf olmalı.");
    public override IdentityError PasswordRequiresUpper() => Err(nameof(PasswordRequiresUpper), "Parolada en az bir büyük harf olmalı.");
    public override IdentityError RecoveryCodeRedemptionFailed() => Err(nameof(RecoveryCodeRedemptionFailed), "Kurtarma kodu kullanılamadı.");

    private static IdentityError Err(string code, string description) => new() { Code = code, Description = description };
}
