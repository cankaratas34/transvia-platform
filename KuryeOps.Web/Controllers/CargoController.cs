using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Services.Billing;
using KuryeOps.Web.Services.Cargo;
using KuryeOps.Web.Services.Modes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Controllers;

/// <summary>
/// Kargo modülü. /Kargo: şube operatörü (ve firma personeli) kargo kabul eder, listeler, durum işler; haritada şube, aktarma merkezi,
/// depo ve kargolar. /Kargo/Kargocu: kargocunun mobil ekranı, yalnızca kendi bölgesi. Paket dışında 403 + yükseltme mesajı.
/// </summary>
[Authorize(Roles = Roles.Admin + "," + Roles.MerchantStaff + "," + Roles.CargoOperator + "," + Roles.CargoCourier)]
[Authorize(Policy = ModePolicy.Cargo)]
public sealed class CargoController(ICargoService cargo, IModeAccess modes, KuryeOpsDbContext db, IPlanDenialFactory denials,
    KuryeOps.Web.Services.Admin.IAuditService audit) : Controller
{
    private const string Desk = Roles.Admin + "," + Roles.MerchantStaff + "," + Roles.CargoOperator;
    private const string Field = Roles.Admin + "," + Roles.CargoCourier;

    private CargoScope Scope => CargoScope.For(User)!;
    private string? Actor => User.Identity?.Name ?? User.FindFirstValue(ClaimTypes.NameIdentifier);

    private async Task<IActionResult?> UpgradeAsync(CancellationToken ct)
    {
        if (await modes.CanAccessAsync(User, OpsModes.Cargo, ct)) return null;
        Response.StatusCode = StatusCodes.Status403Forbidden;
        var denial = User.IsInRole(Roles.MerchantStaff) && Scope.MerchantId is > 0 and var id
            ? await denials.CreateAsync(id, OpsModes.Cargo, isAdmin: false, ct) : null;
        return View("Upgrade", new CargoUpgradeViewModel(FeatureGate.UpgradeMessage(Features.ModeCargo), denial));
    }

    // ---------- operatör ekranı ----------

    [HttpGet("/Kargo"), Authorize(Roles = Desk)]
    public async Task<IActionResult> Index([FromQuery] CargoFilter filter, int? id, CancellationToken ct)
    {
        if (await UpgradeAsync(ct) is { } up) return up;
        return View(await BuildAsync(filter, id, null, ct));
    }

    private async Task<CargoIndexViewModel> BuildAsync(CargoFilter filter, int? id, CargoCreateInput? input, CancellationToken ct)
    {
        var scope = Scope;
        var all = await cargo.ListAsync(scope, new CargoFilter(), ct);
        return new CargoIndexViewModel
        {
            Filter = filter,
            Items = await cargo.ListAsync(scope, filter, ct),
            Selected = id is { } i ? await cargo.GetAsync(i, scope, ct) : null,
            Zones = await cargo.ZonesAsync(ct),
            Branches = await cargo.BranchesAsync(scope, ct),
            Vehicles = await cargo.VehiclesAsync(scope, ct),
            Areas = await cargo.AreasAsync(ct),
            Merchants = scope.MerchantId is null
                ? await db.Merchants.Where(m => m.IsActive).OrderBy(m => m.MerchantName).Select(m => new ValueTuple<int, string>(m.MerchantId, m.MerchantName)).ToListAsync(ct)
                : [],
            Input = input ?? new CargoCreateInput(),
            CanOperate = scope.CanOperate,
            OpenCount = all.Count(x => x.Status != CargoStatuses.Delivered),
            OutCount = all.Count(x => x.Status == CargoStatuses.OutForDelivery),
            ProblemCount = all.Count(x => x.Status is CargoStatuses.DeliveryFailed or CargoStatuses.HeldAtBranch)
        };
    }

    [HttpPost("/Kargo/Yeni"), ValidateAntiForgeryToken, Authorize(Roles = Desk)]
    public async Task<IActionResult> Create(CargoCreateInput input, CancellationToken ct)
    {
        if (await UpgradeAsync(ct) is { } up) return up;
        var scope = Scope;
        var merchantId = scope.MerchantId ?? input.MerchantId;
        if (merchantId is null or 0) ModelState.AddModelError(nameof(input.MerchantId), "Firma seçilmelidir.");
        if (!ModelState.IsValid) return View("Index", await BuildAsync(new CargoFilter(), null, input, ct));
        try
        {
            var created = await cargo.CreateAsync(new CreateCargoRequest(input.SenderName!, input.SenderPhone, input.RecipientName!, input.RecipientPhone,
                input.District!, input.Neighbourhood!, input.AddressLine!, input.WeightKg!.Value, input.Desi!.Value, input.OriginHubCode!,
                VehicleId: input.VehicleId), merchantId!.Value, Actor, ct);
            TempData["Flash"] = created.ZoneName is null
                ? $"{created.TrackingNo} kabul edildi. Mahalle bir dağıtım bölgesine bağlı değil."
                : $"{created.TrackingNo} kabul edildi · {created.ZoneName}{(created.CourierName is { } c ? " · " + c : "")}.";
            return Redirect($"/Kargo?id={created.CargoShipmentId}");
        }
        catch (CargoValidationException ex)
        {
            ModelState.AddModelError("", ex.Message);
            return View("Index", await BuildAsync(new CargoFilter(), null, input, ct));
        }
    }

    // ---------- araçlar ----------

    [HttpGet("/Kargo/araclar"), Authorize(Roles = Desk)]
    public async Task<IActionResult> Vehicles(CancellationToken ct)
    {
        if (await UpgradeAsync(ct) is { } up) return up;
        return View(await cargo.VehiclesAsync(Scope, ct));
    }

    /// <summary>Başka firmanın aracı ya da olmayan araç: 404 (varlığı sızmaz).</summary>
    [HttpGet("/Kargo/araclar/{id:int}"), Authorize(Roles = Desk)]
    public async Task<IActionResult> Vehicle(int id, CancellationToken ct)
    {
        if (await UpgradeAsync(ct) is { } up) return up;
        return await cargo.VehicleAsync(id, Scope, ct) is { } v ? View(v) : NotFound();
    }

    public sealed class StatusInput
    {
        public string? Status { get; set; }
        public string? Note { get; set; }
    }

    [HttpPost("/Kargo/{id:int}/durum"), ValidateAntiForgeryToken, Authorize(Roles = Desk)]
    public async Task<IActionResult> Advance(int id, StatusInput input, CancellationToken ct)
    {
        if (await UpgradeAsync(ct) is { } up) return up;
        var result = await cargo.AdvanceAsync(id, input.Status ?? "", Scope, Actor, input.Note, ct);
        // TUR3 madde 8: her adım denetim kaydına (kim, ne zaman, hangi adım).
        if (result.Result == CargoResult.Recorded)
            await audit.LogAsync(Actor, "Kargo durumu ilerletildi", "CargoShipment", id.ToString(), $"{id}: {input.Status} ({Scope.ActorRole})", ct);
        return Outcome(result, $"/Kargo?id={id}");
    }

    private IActionResult Outcome(CargoAdvance result, string back)
    {
        switch (result.Result)
        {
            case CargoResult.Recorded:
                TempData["Flash"] = result.Message;
                return Redirect(back);
            case CargoResult.NotFound: return NotFound(result.Message);
            case CargoResult.NotAllowed: return StatusCode(StatusCodes.Status403Forbidden, result.Message);
            case CargoResult.UnknownStatus: return BadRequest(result.Message);
            default: return Conflict(result.Message);   // sıra dışı, zaten bu durumda, eşzamanlı güncelleme
        }
    }

    /// <summary>Harita verisi (JSON): şubeler/aktarma/depo bilgileri ve kapsamdaki kargoların konumu.</summary>
    [HttpGet("/Kargo/harita")]
    public async Task<IActionResult> Map(CancellationToken ct)
    {
        if (!await modes.CanAccessAsync(User, OpsModes.Cargo, ct)) return StatusCode(StatusCodes.Status403Forbidden, FeatureGate.UpgradeMessage(Features.ModeCargo));
        return Json(await cargo.MapAsync(Scope, ct));
    }

    // ---------- kargocu ekranı ----------

    [HttpGet("/Kargo/Kargocu"), Authorize(Roles = Field)]
    public async Task<IActionResult> Courier(CancellationToken ct)
    {
        if (await UpgradeAsync(ct) is { } up) return up;
        return View(await cargo.CourierRouteAsync(Scope, ct));
    }

    [HttpGet("/Kargo/Kargocu/kargo/{id:int}"), Authorize(Roles = Field)]
    public async Task<IActionResult> CourierCargo(int id, CancellationToken ct)
    {
        if (await UpgradeAsync(ct) is { } up) return up;
        var detail = await cargo.GetAsync(id, Scope, ct);
        return detail is null ? NotFound() : View(detail);
    }

    [HttpPost("/Kargo/Kargocu/kargo/{id:int}/durum"), ValidateAntiForgeryToken, Authorize(Roles = Field)]
    public async Task<IActionResult> CourierAdvance(int id, StatusInput input, CancellationToken ct)
    {
        if (await UpgradeAsync(ct) is { } up) return up;
        var result = await cargo.AdvanceAsync(id, input.Status ?? "", Scope, Actor, input.Note, ct);
        return Outcome(result, input.Status == CargoStatuses.OutForDelivery ? $"/Kargo/Kargocu/kargo/{id}" : "/Kargo/Kargocu");
    }
}

public sealed class CargoCreateInput
{
    public int? MerchantId { get; set; }

    [Required(ErrorMessage = "Kabul şubesi seçilmelidir.")]
    public string? OriginHubCode { get; set; }

    /// <summary>İsteğe bağlı: firmanın kendi aracı.</summary>
    public int? VehicleId { get; set; }

    [Required(ErrorMessage = "Gönderici adı zorunlu."), StringLength(100)]
    public string? SenderName { get; set; }

    [StringLength(20)] public string? SenderPhone { get; set; }

    [Required(ErrorMessage = "Alıcı adı zorunlu."), StringLength(100)]
    public string? RecipientName { get; set; }

    [StringLength(20)] public string? RecipientPhone { get; set; }

    [Required(ErrorMessage = "İlçe zorunlu."), StringLength(40)]
    public string? District { get; set; }

    [Required(ErrorMessage = "Mahalle zorunlu."), StringLength(60)]
    public string? Neighbourhood { get; set; }

    [Required(ErrorMessage = "Adres zorunlu."), StringLength(200)]
    public string? AddressLine { get; set; }

    [Required(ErrorMessage = "Ağırlık zorunlu."), Range(0.01, 1000, ErrorMessage = "Ağırlık 0,01 ile 1000 kg arasında olmalı.")]
    public decimal? WeightKg { get; set; }

    [Required(ErrorMessage = "Desi zorunlu."), Range(0.01, 1000, ErrorMessage = "Desi 0,01 ile 1000 arasında olmalı.")]
    public decimal? Desi { get; set; }
}

public sealed class CargoIndexViewModel
{
    public CargoFilter Filter { get; init; } = new();
    public IReadOnlyList<CargoListItem> Items { get; init; } = [];
    public CargoDetail? Selected { get; init; }
    public IReadOnlyList<(int Id, string Name)> Zones { get; init; } = [];
    public IReadOnlyList<(string Code, string Name)> Branches { get; init; } = [];
    public IReadOnlyList<CargoVehicleRow> Vehicles { get; init; } = [];
    public IReadOnlyList<(string District, string Neighbourhood)> Areas { get; init; } = [];
    public IReadOnlyList<(int Id, string Name)> Merchants { get; init; } = [];
    public CargoCreateInput Input { get; init; } = new();
    public bool CanOperate { get; init; }
    public int OpenCount { get; init; }
    public int OutCount { get; init; }
    public int ProblemCount { get; init; }
}

/// <summary>Kargo modülü paketinde yoksa: genel ileti ve (firma kullanıcısında) firmanın paketine göre açıklama.</summary>
public sealed record CargoUpgradeViewModel(string Message, PlanDenial? Denial);
