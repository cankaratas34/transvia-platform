using System.Security.Claims;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Models.ViewModels;
using KuryeOps.Web.Services.Billing;
using KuryeOps.Web.Services.Feeds;
using KuryeOps.Web.Services.Freight;
using KuryeOps.Web.Services.Modes;
using KuryeOps.Web.Services.Orders;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Web.Controllers;

/// <summary>
/// Taşıma modu ekranları: /Deniz, /Hava, /Demiryolu ve ortak uç noktaları (/yuk/{mod}/...).
/// Admin ve Dispatcher hepsini görür, kilometre taşı işaretler ve taşıtı gerçek gemi/uçak/trene bağlar;
/// mağaza personeli yalnızca paketindeki modlarda kendi sevkiyatlarını görür ve booking açar.
/// Paket dışı mod: ekranda 403 + yükseltme mesajı; uç noktalarda 403.
/// </summary>
[Authorize(Roles = Roles.Admin + "," + Roles.MerchantStaff + "," + Roles.SeaOperator + "," + Roles.AirOperator + "," + Roles.RailOperator)]
public sealed class FreightController(IFreightModeAccess access, FeedStatus feeds, FreightPanelService panel, IShipmentService shipments,
    PortOpsService ports, AirportOpsService airports, IPlanDenialFactory denials, KuryeOps.Web.Services.Admin.IAuditService audit) : Controller
{
    /// <summary>TUR3 madde 8: firma kullanıcısı da kendi sevkiyatını ilerletir (paket kontrolü DenyAsync, firma kapsamı sorguda).</summary>
    private const string Ops = Roles.FreightOperators + "," + Roles.MerchantStaff;
    private bool CanOperate(string mode) => ModeRoles.IsOperator(User, mode) || User.IsInRole(Roles.MerchantStaff);
    private PanelScope Scope => PanelScope.For(User)!;
    private string UserId => User.Identity?.Name ?? User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "panel";

    public static string PathOf(string mode) => mode switch
    {
        TransportModes.Sea => "/Deniz", TransportModes.Air => "/Hava", _ => "/Demiryolu"
    };

    // ---------- ekranlar ----------

    [HttpGet("/Deniz"), Authorize(Policy = ModePolicy.Sea)]
    public Task<IActionResult> Sea(string? @ref, string? q, CancellationToken ct) => ScreenAsync(TransportModes.Sea, @ref, q, ct);

    [HttpGet("/Hava"), Authorize(Policy = ModePolicy.Air)]
    public Task<IActionResult> Air(string? @ref, string? q, CancellationToken ct) => ScreenAsync(TransportModes.Air, @ref, q, ct);

    [HttpGet("/Demiryolu"), Authorize(Policy = ModePolicy.Rail)]
    public Task<IActionResult> Rail(string? @ref, string? q, CancellationToken ct) => ScreenAsync(TransportModes.Rail, @ref, q, ct);

    private async Task<IActionResult> ScreenAsync(string mode, string? reference, string? search, CancellationToken ct)
    {
        var screen = Screen(mode);
        ViewData["Mode"] = mode;
        if (!await access.CanAccessAsync(User, mode, ct))
        {
            Response.StatusCode = StatusCodes.Status403Forbidden;
            return View("Upgrade", screen with { UpgradeMessage = FeatureGate.UpgradeMessage(Features.ForMode(mode)), Denial = await DenialAsync(mode, ct) });
        }
        var list = await panel.ListAsync(mode, Scope, search, ct);
        var selectedRef = reference ?? list.FirstOrDefault(s => s.Status is not (ShipmentStatuses.Delivered or ShipmentStatuses.Cancelled))?.Reference
                          ?? list.FirstOrDefault()?.Reference;
        var selected = selectedRef is null ? null : await panel.GetAsync(mode, selectedRef, Scope, ct);
        var model = new FreightIndexViewModel
        {
            Screen = screen, Shipments = list, Selected = selected, Search = search,
            ShowMerchant = Scope.MerchantId is null, CanBook = true
        };
        return View(ViewFor(mode), model);
    }

    private static string ViewFor(string mode) => mode switch
    {
        TransportModes.Sea => "Sea", TransportModes.Air => "Air", _ => "Rail"
    };

    private FreightScreenViewModel Screen(string mode)
    {
        var state = feeds.Get(mode);
        return new FreightScreenViewModel(mode, TransportModes.Label(mode), feeds.Badge(mode), state.Degraded,
            ModeRoles.IsOperator(User, mode));
    }

    // ---------- ortak uç noktalar (ekran JS'i) ----------

    /// <summary>Liste (JSON): arama ve canlı yenileme.</summary>
    [HttpGet("/yuk/{mode}/liste")]
    public async Task<IActionResult> List(string mode, string? q, CancellationToken ct)
    {
        if (await DenyAsync(mode, ct) is { } deny) return deny;
        return Json(await panel.ListAsync(mode, Scope, q, ct));
    }

    /// <summary>Seçili sevkiyat çekmecesi (HTML parçası).</summary>
    [HttpGet("/yuk/{mode}/{reference}/panel")]
    public async Task<IActionResult> Panel(string mode, string reference, CancellationToken ct)
    {
        if (await DenyAsync(mode, ct) is { } deny) return deny;
        var p = await panel.GetAsync(mode, reference, Scope, ct);
        return p is null ? NotFound() : PartialView(DrawerFor(mode), p);
    }

    /// <summary>Harita verisi (JSON): rota, ilerleme, son konum. İç not ve takip token'ı içermez.</summary>
    [HttpGet("/yuk/{mode}/{reference}/veri")]
    public async Task<IActionResult> Data(string mode, string reference, CancellationToken ct)
    {
        if (await DenyAsync(mode, ct) is { } deny) return deny;
        var p = await panel.GetAsync(mode, reference, Scope, ct);
        if (p is null) return NotFound();
        var s = p.Shipment;
        return Json(new
        {
            reference = s.Reference, status = s.Status, statusLabel = s.StatusLabel, unitId = s.Unit?.Id, unitName = s.Unit?.Name,
            externalTrackId = s.Unit?.ExternalTrackId, badge = p.Badge, routeKm = p.RouteKm, progressKm = p.ProgressKm, remainingKm = p.RemainingKm,
            progress = p.Progress, route = p.RoutePath,
            stops = s.Stops.Select(x => new { x.Code, x.Name, x.Lat, x.Lon }),
            position = p.Position is { } pos ? new { pos.Lat, pos.Lon, pos.SpeedKmh, pos.Heading, pos.AltitudeFt, at = pos.AtUtc, pos.Source } : null,
            next = p.Primary
        });
    }

    public sealed class MarkInput
    {
        public string? Code { get; set; }
        public string? Note { get; set; }
    }

    /// <summary>Kilometre taşı işaretleme (operasyon). Başarıda güncel çekmece; çakışmada 409 + Türkçe mesaj.</summary>
    [HttpPost("/yuk/{mode}/{reference}/tas"), ValidateAntiForgeryToken, Authorize(Roles = Ops)]
    public async Task<IActionResult> Mark(string mode, string reference, MarkInput input, CancellationToken ct)
    {
        if (await DenyAsync(mode, ct) is { } deny) return deny;
        if (!CanOperate(mode)) return Forbid();
        if (string.IsNullOrWhiteSpace(input.Code)) return BadRequest("Kilometre taşı seçilmedi.");
        var code = input.Code.Trim().ToUpperInvariant();
        var (result, message) = await panel.MarkAsync(mode, reference, code, Scope, UserId, input.Note, ct);
        Response.Headers["X-Freight-Message"] = Uri.EscapeDataString(message);
        if (result == MilestoneResult.Recorded) await audit.LogAsync(UserId, "Kilometre taşı işaretlendi", "Shipment", reference, $"{reference}: {code} ({Scope.ActorRole})", ct);
        return result switch
        {
            MilestoneResult.Recorded => await PanelAsync(mode, reference, ct),
            MilestoneResult.NotFound => NotFound(message),
            MilestoneResult.NotAllowed => StatusCode(StatusCodes.Status403Forbidden, message),
            MilestoneResult.UnknownCode => BadRequest(message),
            _ => Conflict(message)
        };
    }

    private async Task<IActionResult> PanelAsync(string mode, string reference, CancellationToken ct)
    {
        var p = await panel.GetAsync(mode, reference, Scope, ct);
        return p is null ? NotFound() : PartialView(DrawerFor(mode), p);
    }

    private static string DrawerFor(string mode) => mode switch
    {
        TransportModes.Air => "_AirSelected", TransportModes.Rail => "_RailSelected", _ => "_SeaSelected"
    };

    /// <summary>Haritada tıklanan uçağın kartı (JSON): irtifa, hız, ilerleme. Kamuya açık konum verisi; sevkiyat ayrıntısı içermez.</summary>
    [HttpGet("/yuk/air/ucak/{trackId}"), Authorize(Policy = ModePolicy.Air)]
    public async Task<IActionResult> Plane(string trackId, CancellationToken ct)
    {
        if (await DenyAsync(TransportModes.Air, ct) is { } deny) return deny;
        return panel.Plane(trackId) is { } card ? Json(card) : NotFound();
    }

    /// <summary>Bağlanabilecek taşıtlar (canlı ya da simüle).</summary>
    [HttpGet("/yuk/{mode}/tasitlar"), Authorize(Roles = Ops)]
    public async Task<IActionResult> Candidates(string mode, string? q, CancellationToken ct)
    {
        if (await DenyAsync(mode, ct) is { } deny) return deny;
        return CanOperate(mode) ? Json(panel.Candidates(mode, q)) : Forbid();
    }

    public sealed class LinkInput
    {
        public string? TrackId { get; set; }
    }

    /// <summary>"Gerçek gemiye bağla": sevkiyatın taşıtını canlı/simüle bir taşıta bağlar (ExternalTrackId). Boş değer bağı kaldırır.</summary>
    [HttpPost("/yuk/{mode}/{reference}/tasit"), ValidateAntiForgeryToken, Authorize(Roles = Ops)]
    public async Task<IActionResult> Link(string mode, string reference, LinkInput input, CancellationToken ct)
    {
        if (await DenyAsync(mode, ct) is { } deny) return deny;
        if (!CanOperate(mode)) return Forbid();
        if (!await panel.LinkAsync(mode, reference, input.TrackId, Scope, ct)) return NotFound();
        await audit.LogAsync(UserId, "Taşıta bağlandı", "Shipment", reference, $"{reference}: {input.TrackId?.Trim() ?? "bağ kaldırıldı"}", ct);
        return Ok(new { ok = true, trackId = string.IsNullOrWhiteSpace(input.TrackId) ? null : input.TrackId.Trim() });
    }

    public sealed class NewUnitInput
    {
        public string? Name { get; set; }
        public string? Ref { get; set; }
        public bool Hired { get; set; }
        public int? MerchantId { get; set; }
    }

    /// <summary>TUR3 madde 11: sevkiyat formundan satır içi taşıt (gemi, uçuş, tren) ekleme. Yanıt yeni seçeneği döner; form onu seçili yapar.</summary>
    [HttpPost("/yuk/{mode}/tasit/yeni"), ValidateAntiForgeryToken, Authorize(Roles = Ops)]
    public async Task<IActionResult> AddUnit(string mode, NewUnitInput input, CancellationToken ct)
    {
        if (await DenyAsync(mode, ct) is { } deny) return deny;
        if (!CanOperate(mode)) return Forbid();
        var (unit, error) = await panel.AddUnitAsync(mode, input.Name, input.Ref, input.Hired, Scope, input.MerchantId, ct);
        var tx = HttpContext.RequestServices.GetRequiredService<KuryeOps.Web.Services.Site.IPanelText>().For(HttpContext);
        if (unit is null) return BadRequest(new { error = tx[error!] });
        await audit.LogAsync(UserId, "Ekle", "TransportUnit", unit.Value, $"{mode}: {unit.Text} ({unit.Value}){(unit.Hired ? ", kiralık" : "")}", ct);
        return Json(new { value = unit.Value, text = $"{unit.Text} ({unit.Value})" + (unit.Hired ? " · " + tx["unit.hired_short"] : "") });
    }

    /// <summary>TUR3 madde 8: son elle işaretlenen adımı geri al (bir adım; teslim edildiyse olmaz).</summary>
    [HttpPost("/yuk/{mode}/{reference}/geri-al"), ValidateAntiForgeryToken, Authorize(Roles = Ops)]
    public async Task<IActionResult> Undo(string mode, string reference, CancellationToken ct)
    {
        if (await DenyAsync(mode, ct) is { } deny) return deny;
        if (!CanOperate(mode)) return Forbid();
        var (result, message) = await panel.UndoAsync(mode, reference, Scope, ct);
        Response.Headers["X-Freight-Message"] = Uri.EscapeDataString(message);
        if (result == MilestoneResult.Recorded) await audit.LogAsync(UserId, "Kilometre taşı geri alındı", "Shipment", reference, $"{reference}: {message}", ct);
        return result switch
        {
            MilestoneResult.Recorded => await PanelAsync(mode, reference, ct),
            MilestoneResult.NotFound => NotFound(message),
            MilestoneResult.Conflict => Conflict(message),
            _ => StatusCode(StatusCodes.Status403Forbidden, message)
        };
    }

    public sealed class StopInput
    {
        public int Seq { get; set; }
        public DateTime? Arrival { get; set; }
        public DateTime? Departure { get; set; }
    }

    /// <summary>TUR3 madde 8: demiryolu ara durak varış ve çıkış zamanı (İstanbul saati). Gelecek zaman ya da çıkış &lt; varış 400.</summary>
    [HttpPost("/yuk/rail/{reference}/durak"), ValidateAntiForgeryToken, Authorize(Roles = Ops)]
    public async Task<IActionResult> Stop(string reference, StopInput input, CancellationToken ct)
    {
        if (await DenyAsync(TransportModes.Rail, ct) is { } deny) return deny;
        if (!CanOperate(TransportModes.Rail)) return Forbid();
        var ok = await panel.SetStopTimesAsync(reference, Scope, input.Seq, input.Arrival, input.Departure, ct);
        if (ok is null) return NotFound("Sevkiyat bulunamadı.");
        if (ok == false)
        {
            Response.Headers["X-Freight-Message"] = Uri.EscapeDataString("Zamanlar kaydedilmedi. Gelecek zaman girilemez, çıkış varıştan önce olamaz.");
            return BadRequest("Zamanlar kaydedilmedi. Gelecek zaman girilemez, çıkış varıştan önce olamaz.");
        }
        await audit.LogAsync(UserId, "Durak zamanı güncellendi", "Shipment", reference, $"{reference}: durak {input.Seq}", ct);
        Response.Headers["X-Freight-Message"] = Uri.EscapeDataString("Durak zamanları kaydedildi.");
        return await PanelAsync(TransportModes.Rail, reference, ct);
    }

    // ---------- liman paneli (deniz) ----------

    /// <summary>Limanlar (seçici).</summary>
    [HttpGet("/yuk/sea/limanlar"), Authorize(Policy = ModePolicy.Sea)]
    public async Task<IActionResult> Ports(CancellationToken ct)
    {
        if (await DenyAsync(TransportModes.Sea, ct) is { } deny) return deny;
        return Json(await ports.PortsAsync(ct));
    }

    /// <summary>Liman detayı: rıhtım doluluğu, gelen/giden, demirdekiler, saha, gate, gümrük, vinç, demuraj riski.</summary>
    [HttpGet("/yuk/sea/liman/{code}"), Authorize(Policy = ModePolicy.Sea)]
    public async Task<IActionResult> Port(string code, CancellationToken ct)
    {
        if (await DenyAsync(TransportModes.Sea, ct) is { } deny) return deny;
        var p = await ports.GetAsync(code.ToUpperInvariant(), Scope.MerchantId, ct);
        return p is null ? NotFound() : PartialView("_PortPanel", p);
    }

    // ---------- havalimanı paneli (hava) ----------

    /// <summary>Havalimanı detayı: kalkış/varış tahtası, AWB listesi, yer hizmetleri adımları, manifesto.</summary>
    [HttpGet("/yuk/air/havalimani/{code}"), Authorize(Policy = ModePolicy.Air)]
    public async Task<IActionResult> Airport(string code, CancellationToken ct)
    {
        if (await DenyAsync(TransportModes.Air, ct) is { } deny) return deny;
        var p = await airports.GetAsync(code.ToUpperInvariant(), Scope.MerchantId, ct);
        return p is null ? NotFound() : PartialView("_AirportPanel", p);
    }

    // ---------- booking ----------

    [HttpGet("/Deniz/Yeni"), Authorize(Policy = ModePolicy.Sea)]
    public Task<IActionResult> NewSea(CancellationToken ct) => NewAsync(TransportModes.Sea, null, ct);

    [HttpGet("/Hava/Yeni"), Authorize(Policy = ModePolicy.Air)]
    public Task<IActionResult> NewAir(CancellationToken ct) => NewAsync(TransportModes.Air, null, ct);

    [HttpGet("/Demiryolu/Yeni"), Authorize(Policy = ModePolicy.Rail)]
    public Task<IActionResult> NewRail(CancellationToken ct) => NewAsync(TransportModes.Rail, null, ct);

    [HttpPost("/Deniz/Yeni"), ValidateAntiForgeryToken, Authorize(Policy = ModePolicy.Sea)]
    public Task<IActionResult> CreateSea(FreightBookingInput input, CancellationToken ct) => CreateAsync(TransportModes.Sea, input, ct);

    [HttpPost("/Hava/Yeni"), ValidateAntiForgeryToken, Authorize(Policy = ModePolicy.Air)]
    public Task<IActionResult> CreateAir(FreightBookingInput input, CancellationToken ct) => CreateAsync(TransportModes.Air, input, ct);

    [HttpPost("/Demiryolu/Yeni"), ValidateAntiForgeryToken, Authorize(Policy = ModePolicy.Rail)]
    public Task<IActionResult> CreateRail(FreightBookingInput input, CancellationToken ct) => CreateAsync(TransportModes.Rail, input, ct);

    /// <summary>Firma kullanıcısının reddinde firmanın paketiyle açıklama; firmaya bağlı olmayan operatörde null (rol reddi).</summary>
    private async Task<PlanDenial?> DenialAsync(string mode, CancellationToken ct) =>
        User.IsInRole(Roles.MerchantStaff) && Scope.MerchantId is > 0 and var id ? await denials.CreateAsync(id, mode, isAdmin: false, ct) : null;

    private async Task<IActionResult> NewAsync(string mode, FreightBookingInput? input, CancellationToken ct, string? error = null, PlanDenial? denial = null)
    {
        ViewData["Mode"] = mode;
        if (!await access.CanAccessAsync(User, mode, ct))
        {
            Response.StatusCode = StatusCodes.Status403Forbidden;
            return View("Upgrade", Screen(mode) with { UpgradeMessage = FeatureGate.UpgradeMessage(Features.ForMode(mode)), Denial = await DenialAsync(mode, ct) });
        }
        input ??= Defaults(mode);
        input.Mode = mode;
        var merchants = Scope.MerchantId is null ? await panel.MerchantsAsync(ct) : [];
        return View("New", new FreightBookingViewModel
        {
            Mode = mode, Label = TransportModes.Label(mode), Input = input, Error = denial is null ? error : null, Denial = denial,
            Locations = await panel.LocationsAsync(mode, ct), Units = await panel.UnitsAsync(mode, ct, Scope.MerchantId),
            Merchants = merchants,
            DeniedMerchants = merchants.Count == 0 ? new Dictionary<int, PlanDenial>()
                : await denials.DeniedAsync(merchants.Select(m => int.Parse(m.Value)), mode, ct)
        });
    }

    private static FreightBookingInput Defaults(string mode) => mode switch
    {
        TransportModes.Sea => new() { Mode = mode, EquipmentKind = "Container40HC", FreeDays = 7 },
        TransportModes.Air => new() { Mode = mode, EquipmentKind = "ULD", FreeDays = 0 },
        _ => new() { Mode = mode, EquipmentKind = "Wagon", FreeDays = 2 }
    };

    private async Task<IActionResult> CreateAsync(string mode, FreightBookingInput input, CancellationToken ct)
    {
        input.Mode = mode;
        if (!await access.CanAccessAsync(User, mode, ct)) return await NewAsync(mode, input, ct);
        if (input.RouteError() is { } routeError) ModelState.AddModelError(nameof(FreightBookingInput.Destination), routeError);
        var clock = HttpContext.RequestServices.GetService<TimeProvider>() ?? TimeProvider.System;
        if (!PlannedTime.IsValid(input.PlannedDeparture, clock))
            ModelState.AddModelError(nameof(FreightBookingInput.PlannedDeparture),
                HttpContext.RequestServices.GetRequiredService<KuryeOps.Web.Services.Site.IPanelText>().For(HttpContext)["time.past"]);
        var merchantId = Scope.MerchantId ?? input.MerchantId;
        if (merchantId is null or 0) ModelState.AddModelError(nameof(FreightBookingInput.MerchantId), "Firma seçilmelidir.");
        if (!ModelState.IsValid) return await NewAsync(mode, input, ct);

        var via = input.ViaCodes();
        var wagons = mode == TransportModes.Rail ? input.WagonList() : [];
        try
        {
            var created = await shipments.CreateAsync(new CreateShipmentRequest(
                Mode: mode, OriginCode: input.Origin!, DestinationCode: input.Destination!, Shipper: input.Shipper!.Trim(),
                Consignee: input.Consignee!.Trim(), CargoDescription: input.Cargo!.Trim(), Pieces: input.Pieces, WeightKg: input.WeightKg,
                FreeDays: input.FreeDays, EquipmentKind: input.EquipmentKind, EquipmentNumber: Trim(input.EquipmentNumber),
                DocumentNumber: Trim(input.DocumentNumber), TransportUnitRef: Trim(input.TransportRef), ViaCodes: via.Length > 0 ? via : null,
                Wagons: wagons.Length > 0 ? wagons : null, PlannedDepartureUtc: input.PlannedDeparture is { } pd ? TrTime.ToUtc(pd) : null,
                InternalNote: Trim(input.InternalNote)), merchantId!.Value, ct);
            TempData["Flash"] = $"{created.ReferenceNo} oluşturuldu.";
            return Redirect($"{PathOf(mode)}?ref={Uri.EscapeDataString(created.ReferenceNo)}");
        }
        catch (FreightValidationException ex)
        {
            if (ex.Code != FreightErrors.ModeNotInPlan) return await NewAsync(mode, input, ct, ex.Message);
            Response.StatusCode = StatusCodes.Status403Forbidden;
            return await NewAsync(mode, input, ct, ex.Message,
                await denials.CreateAsync(merchantId!.Value, mode, isAdmin: User.IsInRole(Roles.Admin), ct));
        }

        static string? Trim(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    }

    /// <summary>Mod geçersizse 404, kullanıcının paketinde değilse 403.</summary>
    private async Task<IActionResult?> DenyAsync(string mode, CancellationToken ct)
    {
        if (!TransportModes.IsValid(mode)) return NotFound();
        return await access.CanAccessAsync(User, mode, ct) ? null : StatusCode(StatusCodes.Status403Forbidden, FeatureGate.UpgradeMessage(Features.ForMode(mode)));
    }
}
