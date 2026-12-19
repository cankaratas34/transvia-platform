using System.Security.Claims;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Services.Food;
using KuryeOps.Web.Services.Reports;
using KuryeOps.Web.Services.Site;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Controllers;

/// <summary>Panelden elle yemek siparişi formu.</summary>
public sealed class FoodManualOrderInput
{
    public string? Restaurant { get; set; }
    public string? Customer { get; set; }
    public Dictionary<int, int> Qty { get; set; } = [];
}

public sealed record FoodManualOrderViewModel(IReadOnlyList<FoodRestaurantOption> Restaurants, string? Restaurant,
    IReadOnlyList<FoodMenuItemDto> Menu, IReadOnlyList<(string Email, string Name, string Side, string Address)> Customers,
    FoodManualOrderInput Input, string? ErrorKey);

/// <summary>
/// Yemek ekranı (/Yemek). Admin ve yemek modülü açık firmanın kullanıcısı tüm restoranlarını, restoran personeli yalnızca kendi
/// restoranını görür (sunucuda, <see cref="FoodScope"/>). Kabul/ret ve elle sipariş <see cref="FoodOrderService"/> üzerinden.
/// </summary>
[Authorize(Roles = Roles.Admin + "," + Roles.Dispatcher + "," + Roles.MerchantStaff + "," + Roles.RestaurantStaff)]
public sealed class FoodPanelController(FoodBoardService board, FoodOrderService food, IFoodAccess access, IPanelText text,
    KuryeOpsDbContext db, FoodQueries queries) : Controller
{
    public const string Path = "/Yemek";

    private FoodScope Scope => FoodScope.For(User);
    private string Actor => User.Identity?.Name ?? User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "panel";

    private async Task<IActionResult?> DeniedAsync(CancellationToken ct)
    {
        if (await access.CanUseAsync(User, ct)) return null;
        Response.StatusCode = StatusCodes.Status403Forbidden;
        return View("~/Views/FoodPanel/Off.cshtml");
    }

    [HttpGet("/Yemek")]
    public async Task<IActionResult> Index(string? tab, string? r, string? from, string? to, string? no, CancellationToken ct)
    {
        if (await DeniedAsync(ct) is { } denied) return denied;
        // Panel aramasından (?no=YM-…) gelen: siparişin bulunduğu sekmeye git.
        if (!string.IsNullOrWhiteSpace(no) && tab is null)
        {
            var status = await food.FindAsync(no.Trim().ToUpperInvariant(), Scope, ct);
            if (status is not null)
                tab = status.Status == FoodStatuses.Received ? FoodTabs.Incoming : FoodStatuses.Open.Contains(status.Status) ? FoodTabs.Active : FoodTabs.History;
        }
        ViewData["Highlight"] = no?.Trim().ToUpperInvariant();
        return View("~/Views/FoodPanel/Index.cshtml", await board.BuildAsync(Scope, tab, r, from, to, ct));
    }

    [HttpPost("/Yemek/{no}/kabul"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Accept(string no, int? prep, string? r, CancellationToken ct)
    {
        if (await DeniedAsync(ct) is { } denied) return denied;
        var result = await food.AcceptAsync(no, prep, Scope, Actor, ct);
        return Done(result, FoodTabs.Incoming, r, ok: result.Ok && result.Order!.Status == FoodStatuses.CourierAssigned ? "food.flash.accepted_assigned" : "food.flash.accepted_waiting");
    }

    /// <summary>
    /// "Kurye adına" adım (madde 6): Admin, Dispatcher ve platform yöneticisi. Restoran personeli ve firmanın diğer kullanıcıları
    /// 404 alır (düğme de çizilmez). Kuryenin düğmesiyle aynı servis; yalnızca ileri ve sırayla; denetim kaydına yazılır.
    /// </summary>
    [HttpPost("/Yemek/{no}/kurye-adina"), ValidateAntiForgeryToken]
    public async Task<IActionResult> OnBehalf(string no, string? to, string? r, [FromServices] FoodOnBehalfService onBehalf, CancellationToken ct)
    {
        if (!FoodOnBehalfService.CanUse(User)) return NotFound();
        if (await DeniedAsync(ct) is { } denied) return denied;
        var result = await onBehalf.AdvanceAsync(no, to ?? "", Scope, User.FindFirstValue(ClaimTypes.NameIdentifier), Actor, ct);
        if (result.Ok)
        {
            var tx = text.For(HttpContext);
            TempData["Flash"] = tx.F("food.flash.on_behalf", result.Order!.TrackingNo, FoodDisplay.StatusLabel(tx, to!));
            TempData["FlashKind"] = "ok";
            return Redirect($"/Yemek?tab={FoodTabs.Active}" + (string.IsNullOrEmpty(r) ? "" : "&r=" + Uri.EscapeDataString(r)));
        }
        return Done(result, FoodTabs.Active, r, ok: "food.flash.on_behalf");
    }

    [HttpPost("/Yemek/{no}/reddet"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(string no, string? r, CancellationToken ct)
    {
        if (await DeniedAsync(ct) is { } denied) return denied;
        return Done(await food.RejectAsync(no, Scope, Actor, ct), FoodTabs.Incoming, r, ok: "food.flash.rejected");
    }

    [HttpGet("/Yemek/csv")]
    public async Task<IActionResult> Csv(string? r, string? from, string? to, CancellationToken ct)
    {
        if (await DeniedAsync(ct) is { } denied) return denied;
        var tx = text.For(HttpContext);
        var parsed = ReportRules.Parse(from, to, ReportRules.TodayIstanbul(HttpContext.RequestServices.GetRequiredService<TimeProvider>()));
        if (parsed.Error is not null) return BadRequest(tx[parsed.ErrorKey!]);
        var allowed = await board.RestaurantsAsync(Scope, ct);
        var rows = await board.HistoryAsync(Scope, allowed.Any(x => x.Code == r) ? r : null, parsed.Range, ct, ReportCsvWriter.MaxRows);
        Response.ContentType = "text/csv; charset=utf-8";
        Response.Headers.ContentDisposition = $"attachment; filename=\"{ReportFormat.FileName("yemek-gecmis", parsed.Range)}\"";
        await ReportCsvWriter.WriteAsync(Response.Body, FoodBoardService.ToReport(rows, tx), tx, ct);
        return new EmptyResult();
    }

    // ---------- panelden elle sipariş ----------

    [HttpGet("/Yemek/Yeni")]
    public async Task<IActionResult> New(string? r, CancellationToken ct)
    {
        if (await DeniedAsync(ct) is { } denied) return denied;
        return View("~/Views/FoodPanel/New.cshtml", await NewModelAsync(new FoodManualOrderInput { Restaurant = r }, null, ct));
    }

    [HttpPost("/Yemek/Yeni"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(FoodManualOrderInput input, CancellationToken ct)
    {
        if (await DeniedAsync(ct) is { } denied) return denied;
        var allowed = await board.RestaurantsAsync(Scope, ct);
        var customerId = input.Customer is null ? null : await queries.CustomerIdAsync(input.Customer, ct);
        string? error = null;
        if (input.Restaurant is null || allowed.All(x => x.Code != input.Restaurant)) error = "food.err.not_found";
        else if (customerId is null) error = "food.new.err_customer";
        if (error is null)
        {
            var lines = input.Qty.Where(q => q.Value > 0).Select(q => new FoodLine(q.Key, q.Value)).ToList();
            var result = await food.PlaceAsync(new PlaceFoodOrder(customerId!.Value, input.Restaurant!, lines), Actor, ct);
            if (result.Ok)
            {
                TempData["Flash"] = text.For(HttpContext).F("food.flash.created", result.Order!.TrackingNo);
                TempData["FlashKind"] = "ok";
                return Redirect($"/Yemek?tab={FoodTabs.Incoming}&no={Uri.EscapeDataString(result.Order.TrackingNo)}");
            }
            error = result.ErrorKey;
        }
        Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
        return View("~/Views/FoodPanel/New.cshtml", await NewModelAsync(input, error, ct));
    }

    private async Task<FoodManualOrderViewModel> NewModelAsync(FoodManualOrderInput input, string? error, CancellationToken ct)
    {
        var restaurants = await board.RestaurantsAsync(Scope, ct);
        var selected = restaurants.FirstOrDefault(x => x.Code == input.Restaurant) ?? (restaurants.Count == 1 ? restaurants[0] : null);
        input.Restaurant = selected?.Code;
        var menu = selected is null ? [] :
            (await db.MenuItems.AsNoTracking().Where(m => m.Restaurant.Code == selected.Code && m.IsActive).OrderBy(m => m.MenuItemId)
                .Select(m => new FoodMenuItemDto(m.MenuItemId, m.ItemName, m.Price)).ToListAsync(ct));
        // Müşteri listesi yalnızca restoranın yakasından: karşı yakaya sipariş açılamaz.
        var customers = (await db.FoodCustomers.AsNoTracking()
                .Where(c => selected == null || c.FoodNeighborhood.FoodDistrict.Side == selected.Side).OrderBy(c => c.FullName)
                .Select(c => new { c.Email, c.FullName, c.FoodNeighborhood.FoodDistrict.Side, c.AddressLine, c.FoodNeighborhood.NeighborhoodName, c.FoodNeighborhood.FoodDistrict.DistrictName })
                .ToListAsync(ct))
            .Select(c => (c.Email, c.FullName, c.Side, $"{c.AddressLine}, {c.NeighborhoodName}, {c.DistrictName}")).ToList();
        return new FoodManualOrderViewModel(restaurants, selected?.Code, menu, customers, input, error);
    }

    private IActionResult Done(FoodResult result, string tab, string? r, string ok)
    {
        var tx = text.For(HttpContext);
        TempData["Flash"] = result.Ok ? tx.F(ok, result.Order!.TrackingNo) : tx[result.ErrorKey!];
        TempData["FlashKind"] = result.Ok ? "ok" : "bad";
        if (result.Error == FoodError.NotFound) return NotFound();
        var url = $"/Yemek?tab={tab}" + (string.IsNullOrEmpty(r) ? "" : "&r=" + Uri.EscapeDataString(r));
        return result.Error == FoodError.Conflict ? RedirectConflict(url) : Redirect(url);
    }

    /// <summary>409: sayfa güncel durumla yeniden çizilir (tarayıcı yönlendirmeyi izlemez; Location yerine sayfa döner).</summary>
    private IActionResult RedirectConflict(string url)
    {
        Response.StatusCode = StatusCodes.Status409Conflict;
        Response.Headers.Location = url;
        return Content($"<!DOCTYPE html><meta http-equiv=\"refresh\" content=\"0;url={System.Net.WebUtility.HtmlEncode(url)}\"><a href=\"{System.Net.WebUtility.HtmlEncode(url)}\">{System.Net.WebUtility.HtmlEncode(text.For(HttpContext)["food.err.order"])}</a>", "text/html; charset=utf-8");
    }
}
