using KuryeOps.Web.Constants;
using KuryeOps.Web.Models.ViewModels;
using KuryeOps.Web.Services.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Web.Controllers;

/// <summary>
/// Tüm yönetim (CRUD) ekranları: /Yonetim/{kaynak}. Yetki kaynağın kendisinde (AdminOnly / AllowMerchantStaff);
/// izinsiz rol 403, olmayan kaynak ya da kapsam dışı kayıt 404 alır. Formlar kaynağın ViewModel'ine bağlanır.
/// </summary>
// Kurye yönetim ekranı görmez; hangi ekranın açık olduğu ayrıca AdminRegistry.MenuFor ile eylem içinde denetlenir.
[Authorize(Roles = Roles.Admin + "," + Roles.Dispatcher + "," + Roles.MerchantStaff)]
[Route("Yonetim")]
public sealed class AdminController(AdminRegistry registry) : Controller
{
    private AdminScope Scope => ScopeOf(User);

    public static AdminScope ScopeOf(System.Security.Claims.ClaimsPrincipal user) => new(
        user.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value,
        user.IsInRole(Roles.Admin),
        user.IsInRole(Roles.Dispatcher),
        user.IsInRole(Roles.MerchantStaff) && int.TryParse(user.FindFirst(AppClaims.MerchantId)?.Value, out var m) ? m : null);

    [HttpGet("")]
    public IActionResult Index()
    {
        var menu = registry.MenuFor(Scope);
        if (menu.Count == 0) return StatusCode(StatusCodes.Status403Forbidden);
        return View(menu);
    }

    [HttpGet("{key}")]
    public async Task<IActionResult> List(string key, string? q, int page = 1, int? sort = null, bool desc = false,
        string? filter = null, DateOnly? from = null, DateOnly? to = null, CancellationToken ct = default)
    {
        if (Resolve(key, out var resource) is { } denied) return denied;
        var list = await resource.ListAsync(Scope, new AdminListQuery(q, page, sort, desc, filter, from, to), ct);
        return View("List", new AdminListViewModel(resource, list));
    }

    [HttpGet("{key}/yeni")]
    public async Task<IActionResult> Create(string key, CancellationToken ct)
    {
        if (Resolve(key, out var resource) is { } denied) return denied;
        if (!resource.CanCreate) return NotFound();
        var prefill = Request.Query.ToDictionary(k => k.Key, v => (string?)v.Value.ToString(), StringComparer.OrdinalIgnoreCase);
        return await FormView(resource, null, await resource.NewFormAsync(Scope, prefill, ct), ct);
    }

    [HttpPost("{key}/yeni"), ValidateAntiForgeryToken]
    public async Task<IActionResult> CreatePost(string key, CancellationToken ct)
    {
        if (Resolve(key, out var resource) is { } denied) return denied;
        if (!resource.CanCreate) return NotFound();
        return await Save(resource, null, ct);
    }

    [HttpGet("{key}/{id}/duzenle")]
    public async Task<IActionResult> Edit(string key, string id, CancellationToken ct)
    {
        if (Resolve(key, out var resource) is { } denied) return denied;
        if (!resource.CanEdit) return NotFound();
        var form = await resource.GetFormAsync(Scope, id, ct);
        return form is null ? NotFound() : await FormView(resource, id, form, ct);
    }

    [HttpPost("{key}/{id}/duzenle"), ValidateAntiForgeryToken]
    public async Task<IActionResult> EditPost(string key, string id, CancellationToken ct)
    {
        if (Resolve(key, out var resource) is { } denied) return denied;
        if (!resource.CanEdit) return NotFound();
        return await Save(resource, id, ct);
    }

    [HttpGet("{key}/{id}")]
    public async Task<IActionResult> Detail(string key, string id, CancellationToken ct)
    {
        if (Resolve(key, out var resource) is { } denied) return denied;
        var detail = await resource.DetailAsync(Scope, id, ct);
        return detail is null ? NotFound() : View("Detail", new AdminDetailViewModel(resource, id, detail));
    }

    [HttpPost("{key}/{id}/sil"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(string key, string id, CancellationToken ct)
    {
        if (Resolve(key, out var resource) is { } denied) return denied;
        var result = await resource.DeleteAsync(Scope, id, ct);
        if (result == AdminResult.NotFound) return NotFound();
        Flash(result.Ok ? (resource.SoftDelete ? "Kaydın durumu değiştirildi." : "Kayıt silindi.") : result.Error!, result.Ok);
        return RedirectToAction(nameof(List), new { key = resource.Key });
    }

    private async Task<IActionResult> Save(IAdminResource resource, string? id, CancellationToken ct)
    {
        // Yalnızca kaynağın ViewModel'i bağlanır; varlık hiçbir zaman formdan doldurulmaz.
        var form = Activator.CreateInstance(resource.FormType)!;
        await TryUpdateModelAsync(form, resource.FormType, "");
        var result = await resource.SaveAsync(Scope, id, form, ModelState, ct);
        if (result == AdminResult.NotFound) return NotFound();
        if (!result.Ok)
        {
            if (result.Error is not null) ModelState.AddModelError("", result.Error);
            return await FormView(resource, id, form, ct);
        }
        Flash(id is null ? $"Yeni {resource.Singular} eklendi." : "Değişiklikler kaydedildi.", true);
        return RedirectToAction(nameof(List), new { key = resource.Key });
    }

    private async Task<IActionResult> FormView(IAdminResource resource, string? id, object form, CancellationToken ct) =>
        View("Form", new AdminFormViewModel(resource, id, form, await resource.OptionsAsync(Scope, ct)));

    private IActionResult? Resolve(string key, out IAdminResource resource)
    {
        resource = registry.Find(key)!;
        if (resource is null) return NotFound();
        // Cookie şeması Forbid()'de AccessDenied sayfasına yönlendirir; burada açık 403 durum kodu döner.
        return resource.IsAllowed(Scope) ? null : StatusCode(StatusCodes.Status403Forbidden);
    }

    private void Flash(string message, bool ok)
    {
        TempData["Flash"] = message;
        TempData["FlashKind"] = ok ? "ok" : "bad";
    }
}
