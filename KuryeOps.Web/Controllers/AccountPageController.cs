using System.Security.Claims;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.ViewModels;
using KuryeOps.Web.Services.Account;
using KuryeOps.Web.Services.Billing;
using KuryeOps.Web.Services.Modes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Controllers;

public sealed record MembershipForm(string? FullName, string? PhoneNumber);
public sealed record CompanyForm(string? MerchantName, string? TaxNumber, string? AddressLine, string? Phone, string? Email);
public sealed record PasswordForm(string? CurrentPassword, string? NewPassword, string? ConfirmPassword);

/// <summary>
/// /Hesap: girişten sonraki ilk sayfa. Üyelik ve firma bilgileri, şifre, paket özeti, API anahtarları ve
/// yetkili modlar için "Panele git". Firma her zaman oturumdaki merchant_id'den alınır (formdaki değer yok sayılır).
/// </summary>
[Authorize]
[Route("Hesap")]
public sealed class AccountPageController(IAccountProfiles profiles, IModeAccess modes, IPlanService plans, KuryeOpsDbContext db) : Controller
{
    private string? UserId => User.FindFirstValue(ClaimTypes.NameIdentifier);
    private int? MerchantId => User.IsInRole(Roles.MerchantStaff) && int.TryParse(User.FindFirstValue(AppClaims.MerchantId), out var m) ? m : null;

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct) => await Page(null, ct);

    [HttpPost("uyelik"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Membership([FromForm] MembershipForm form, CancellationToken ct)
    {
        var errors = new Dictionary<string, string>();
        var name = form.FullName?.Trim(); var phone = string.IsNullOrWhiteSpace(form.PhoneNumber) ? null : form.PhoneNumber.Trim();
        if (string.IsNullOrEmpty(name)) errors["FullName"] = "Ad soyad zorunlu.";
        else if (name.Length > 120) errors["FullName"] = "Ad soyad en fazla 120 karakter olabilir.";
        if (phone is { Length: > 30 }) errors["PhoneNumber"] = "Telefon en fazla 30 karakter olabilir.";
        if (errors.Count > 0) return await Page(errors, ct);
        if (UserId is not { } id || !await profiles.UpdateAsync(id, name!, phone, ct)) return NotFound();
        TempData["Flash"] = "Üyelik bilgileriniz güncellendi.";
        return Redirect(RoleRoutes.Account);
    }

    [HttpPost("firma"), ValidateAntiForgeryToken, Authorize(Roles = Roles.MerchantStaff)]
    public async Task<IActionResult> Company([FromForm] CompanyForm form, CancellationToken ct)
    {
        if (MerchantId is not { } merchantId) return Forbid();
        string? Clean(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
        var errors = new Dictionary<string, string>();
        var name = Clean(form.MerchantName); var tax = Clean(form.TaxNumber); var email = Clean(form.Email);
        if (name is null) errors["MerchantName"] = "Firma adı zorunlu.";
        else if (name.Length > 120) errors["MerchantName"] = "Firma adı en fazla 120 karakter olabilir.";
        if (tax is not null && (tax.Length is < 10 or > 11 || !tax.All(char.IsAsciiDigit))) errors["TaxNumber"] = "Vergi numarası 10, T.C. kimlik numarası 11 haneli olmalı.";
        if (email is not null && (email.Length > 256 || !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email))) errors["Email"] = "Geçerli bir e-posta adresi girin.";
        if (Clean(form.AddressLine) is { Length: > 300 }) errors["AddressLine"] = "Adres en fazla 300 karakter olabilir.";
        if (Clean(form.Phone) is { Length: > 30 }) errors["Phone"] = "Telefon en fazla 30 karakter olabilir.";
        if (errors.Count > 0) return await Page(errors, ct);

        var merchant = await db.Merchants.FirstOrDefaultAsync(m => m.MerchantId == merchantId, ct);
        if (merchant is null) return NotFound();
        merchant.MerchantName = name!; merchant.TaxNumber = tax; merchant.Email = email;
        merchant.AddressLine = Clean(form.AddressLine); merchant.Phone = Clean(form.Phone);
        await db.SaveChangesAsync(ct);
        TempData["Flash"] = "Firma bilgileriniz güncellendi.";
        return Redirect(RoleRoutes.Account);
    }

    [HttpPost("sifre"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Password([FromForm] PasswordForm form, CancellationToken ct)
    {
        var errors = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(form.CurrentPassword)) errors["CurrentPassword"] = "Mevcut şifrenizi girin.";
        if (string.IsNullOrEmpty(form.NewPassword)) errors["NewPassword"] = "Yeni şifreyi girin.";
        else if (form.NewPassword != form.ConfirmPassword) errors["ConfirmPassword"] = "Yeni şifreler eşleşmiyor.";
        if (errors.Count == 0)
        {
            if (UserId is not { } id) return NotFound();
            if (await profiles.ChangePasswordAsync(id, form.CurrentPassword!, form.NewPassword!, ct) is { } error) errors["NewPassword"] = error;
        }
        if (errors.Count > 0) return await Page(errors, ct);
        TempData["Flash"] = "Şifreniz değiştirildi.";
        return Redirect(RoleRoutes.Account);
    }

    private async Task<IActionResult> Page(IReadOnlyDictionary<string, string>? errors, CancellationToken ct)
    {
        if (UserId is not { } id || await profiles.GetAsync(id, ct) is not { } profile) return NotFound();
        var allowed = await modes.AllowedAsync(User, ct);
        var model = new AccountPageViewModel
        {
            Profile = profile,
            PanelUrl = RoleRoutes.HomeFor(User.Claims.Where(c => c.Type == ClaimTypes.Role).Select(c => c.Value)),
            Modes = allowed.Select(m => (m, OpsModes.Label(m), OpsModes.ScreenFor(m, User))).ToList(),
            Errors = errors ?? new Dictionary<string, string>(),
            Flash = TempData["Flash"] as string
        };
        if (MerchantId is { } merchantId)
        {
            model = new AccountPageViewModel
            {
                Profile = model.Profile, PanelUrl = model.PanelUrl, Modes = model.Modes, Errors = model.Errors, Flash = model.Flash,
                Company = await db.Merchants.AsNoTracking().FirstOrDefaultAsync(m => m.MerchantId == merchantId, ct),
                Plan = await plans.GetPlanAsync(merchantId, ct),
                ApiKeys = await db.ApiKeys.AsNoTracking().Where(k => k.MerchantId == merchantId).OrderByDescending(k => k.CreatedAt).ToListAsync(ct),
                KeysUrl = "/Entegrasyonum"
            };
        }
        else if (User.IsInRole(Roles.Admin)) model = new AccountPageViewModel
        {
            Profile = model.Profile, PanelUrl = model.PanelUrl, Modes = model.Modes, Errors = model.Errors, Flash = model.Flash, KeysUrl = "/ApiKeys"
        };
        return View("~/Views/Account/Profile.cshtml", model);
    }
}
