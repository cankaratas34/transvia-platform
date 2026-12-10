using KuryeOps.Web.Constants;
using KuryeOps.Web.Services;
using KuryeOps.Web.Services.Api;
using KuryeOps.Web.Services.Billing;
using KuryeOps.Web.Services.Freight;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Web.Api.V1.Freight;

/// <summary>
/// Yük sevkiyatları API'si (deniz, hava, demiryolu). Kimlik ve hız sınırı sipariş API'siyle aynı (X-Api-Key, paket dakikalık sınırı).
/// Her istek yalnızca anahtarın firmasının sevkiyatını görür; başka firmanınki ile olmayan aynı 404'ü alır.
/// Paketinde olmayan mod 403 <c>mode_not_in_plan</c>; anahtarda kapsam yoksa 403 <c>scope_missing</c>.
/// </summary>
[ApiController]
[Route("api/v1/shipments")]
[Authorize(AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[IgnoreAntiforgeryToken]
[ServiceFilter(typeof(PlanLimitFilter))]
[Tags("Sevkiyatlar (deniz, hava, demiryolu)")]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
public sealed class ShipmentsApiController(
    IShipmentService shipments,
    IShipmentQueries queries,
    IFeatureGate features,
    ITrackingLinks links,
    IPositionLookup positions) : ControllerBase
{
    public const string ModeNotInPlan = FreightErrors.ModeNotInPlan;
    public const string MilestoneConflict = "milestone_conflict";

    private int MerchantId => int.Parse(User.FindFirst(AppClaims.MerchantId)!.Value);

    [HttpPost]
    [RequireScope(ApiScopes.ShipmentsWrite)]
    [Consumes("application/json")]
    [EndpointSummary("Sevkiyat (booking) oluştur")]
    [EndpointDescription("Deniz, hava ya da demiryolu sevkiyatı açar; mod başına kilometre taşları 'Planned' olarak oluşur. "
        + "Yanıttaki `trackingUrl` alıcıya gönderilebilir. Her sevkiyat aylık kotada 1 sipariş sayılır.")]
    [ProducesResponseType(typeof(ShipmentResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<IActionResult> Create([FromBody] CreateShipmentApiRequest body, CancellationToken ct)
    {
        try
        {
            var created = await shipments.CreateAsync(body.ToRequest(), MerchantId, ct);
            var view = await queries.GetByIdAsync(created.ShipmentId, MerchantId, ct);
            return CreatedAtAction(nameof(Get), new { reference = view!.Reference }, ShipmentResponse.From(view, links.For(view.TrackingToken)));
        }
        catch (FreightValidationException ex)
        {
            return ex.Code switch
            {
                FreightErrors.ModeNotInPlan => Problems.Coded(HttpContext, StatusCodes.Status403Forbidden, "Mod paketinizde yok", ex.Message, ModeNotInPlan),
                FreightErrors.Duplicate => Problems.Coded(HttpContext, StatusCodes.Status409Conflict, "Referans kullanımda", ex.Message, FreightErrors.Duplicate),
                _ => Problems.Coded(HttpContext, StatusCodes.Status422UnprocessableEntity, "İstek doğrulanamadı", ex.Message, FreightErrors.Validation)
            };
        }
    }

    [HttpGet("{reference}")]
    [RequireScope(ApiScopes.ShipmentsRead)]
    [EndpointSummary("Sevkiyatı sorgula")]
    [EndpointDescription("Güncel durum, duraklar, ekipman, belgeler ve kilometre taşları. Ücret ve iç not içermez.")]
    [ProducesResponseType(typeof(ShipmentResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(string reference, CancellationToken ct)
    {
        var (view, denied) = await LoadAsync(reference, ct);
        return denied ?? Ok(ShipmentResponse.From(view!, links.For(view!.TrackingToken)));
    }

    [HttpGet("{reference}/position")]
    [RequireScope(ApiScopes.ShipmentsRead)]
    [EndpointSummary("Taşıtın son konumu")]
    [EndpointDescription("Sevkiyatın bağlı olduğu gemi/uçak/trenin son konumu. `badge` canlı veri mi simülasyon mu olduğunu söyler (SİMÜLASYON, CANLI · AIS, CANLI · ADS-B).")]
    [ProducesResponseType(typeof(PositionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Position(string reference, CancellationToken ct)
    {
        var (view, denied) = await LoadAsync(reference, ct);
        if (denied is not null) return denied;
        var p = view!.Unit is { } unit ? await positions.LatestAsync(unit.Id, view.Mode, ct) : null;
        if (p is null)
            return Problems.Coded(HttpContext, StatusCodes.Status404NotFound, "Konum yok", "Bu sevkiyatın taşıtı için henüz konum bilgisi yok.", "position_unknown");
        return Ok(new PositionResponse(view.Reference, view.Unit?.Ref, p.Lat, p.Lon, p.SpeedKmh, p.Heading, p.AltitudeFt, p.AtUtc, p.Source,
            FreightBadges.For(p.Source, view.Mode)));
    }

    [HttpPost("{reference}/milestones")]
    [RequireScope(ApiScopes.MilestonesWrite)]
    [Consumes("application/json")]
    [EndpointSummary("Kilometre taşı işaretle")]
    [EndpointDescription("Sıradaki kilometre taşını işaretler. Aynı taş ikinci kez ya da sıra atlanarak gönderilirse 409 `milestone_conflict`; kayıt çoğaltılmaz.")]
    [ProducesResponseType(typeof(ShipmentResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<IActionResult> RecordMilestone(string reference, [FromBody] RecordMilestoneApiRequest body, CancellationToken ct)
    {
        var (view, denied) = await LoadAsync(reference, ct);
        if (denied is not null) return denied;
        if (string.IsNullOrWhiteSpace(body.Code))
            return Problems.Coded(HttpContext, StatusCodes.Status422UnprocessableEntity, "İstek doğrulanamadı", "Kilometre taşı kodu (code) zorunlu.", FreightErrors.Validation);

        var result = await shipments.RecordMilestoneAsync(view!.ShipmentId, body.Code.Trim(), MilestoneSource.Api, Roles.MerchantStaff,
            "api:" + MerchantId, body.Note, body.OccurredAt?.UtcDateTime, ct);

        return result switch
        {
            MilestoneResult.Recorded => Ok(ShipmentResponse.From((await queries.GetByIdAsync(view.ShipmentId, MerchantId, ct))!, links.For(view.TrackingToken))),
            MilestoneResult.AlreadyRecorded => Conflict("Bu kilometre taşı zaten işaretlenmiş."),
            MilestoneResult.OutOfOrder => Conflict($"Sıra atlanamaz. Sıradaki kilometre taşı: {view.Next?.Code ?? "yok (sevkiyat tamamlandı)"}."),
            MilestoneResult.Conflict => Conflict("Aynı anda başka bir istek bu sevkiyatı güncelledi. Sevkiyatı yeniden okuyup tekrar deneyin."),
            MilestoneResult.UnknownCode => Problems.Coded(HttpContext, StatusCodes.Status422UnprocessableEntity, "İstek doğrulanamadı",
                $"'{body.Code}' bu modda bir kilometre taşı kodu değil. Geçerli kodlar: {string.Join(", ", view.Milestones.Select(m => m.Code))}.", FreightErrors.Validation),
            _ => Problems.Coded(HttpContext, StatusCodes.Status403Forbidden, "Yetki yok", "Bu kilometre taşı bu kanaldan işaretlenemez.", "not_allowed")
        };

        ObjectResult Conflict(string detail) => Problems.Coded(HttpContext, StatusCodes.Status409Conflict, "Kilometre taşı çakışması", detail, MilestoneConflict);
    }

    /// <summary>Sevkiyatı firmaya göre bulur; mod paketten çıkmışsa 403.</summary>
    private async Task<(ShipmentView? View, ObjectResult? Denied)> LoadAsync(string reference, CancellationToken ct)
    {
        var view = await queries.GetAsync(reference, MerchantId, ct);
        if (view is null)
            return (null, Problems.Coded(HttpContext, StatusCodes.Status404NotFound, "Sevkiyat bulunamadı", "Bu referansla size ait bir sevkiyat yok.", "not_found"));
        if (!await features.IsEnabledAsync(MerchantId, Features.ForMode(view.Mode), ct))
            return (null, Problems.Coded(HttpContext, StatusCodes.Status403Forbidden, "Mod paketinizde yok",
                FeatureGate.UpgradeMessage(Features.ForMode(view.Mode)), ModeNotInPlan));
        return (view, null);
    }
}
