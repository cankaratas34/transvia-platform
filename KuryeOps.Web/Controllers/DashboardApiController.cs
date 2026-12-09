using System.ComponentModel.DataAnnotations;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Models.Dashboard;
using KuryeOps.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Web.Controllers;

/// <summary>Operasyon panelinin JSON uçları. "hour" verilmezse sunucunun şu anki saati kullanılır.</summary>
[ApiController]
[Route("api/dashboard")]
[Authorize(Roles = Roles.Operations)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class DashboardApiController(IDashboardService dashboard) : ControllerBase
{
    private const string HourError = "Saat 0 ile 24 arasında olmalı.";

    [HttpGet("overview")]
    public async Task<ActionResult<OverviewDto>> Overview([FromQuery, Range(0, 24, ErrorMessage = HourError)] double? hour, CancellationToken ct) =>
        await dashboard.GetOverviewAsync(hour ?? dashboard.CurrentHour(), ct);

    [HttpGet("deliveries/{id:int}")]
    public async Task<ActionResult<DeliveryDetailDto>> Delivery(int id, [FromQuery, Range(0, 24, ErrorMessage = HourError)] double? hour, CancellationToken ct)
    {
        var detail = await dashboard.GetDeliveryAsync(id, hour ?? dashboard.CurrentHour(), ct);
        return detail is null ? NotFound() : detail;
    }

    [HttpGet("deliveries/{id:int}/route")]
    public async Task<ActionResult<RouteDto>> Route(int id, CancellationToken ct)
    {
        var route = await dashboard.GetRouteAsync(id, ct);
        return route is null ? NotFound() : route;
    }

    [HttpGet("timeline")]
    public async Task<ActionResult<IReadOnlyList<TimelineEventDto>>> Timeline(CancellationToken ct) =>
        Ok(await dashboard.GetTimelineAsync(ct));
}
