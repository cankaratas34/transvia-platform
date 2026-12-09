using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Billing;
using KuryeOps.Web.Services.Orders;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Web.Api.V1;

/// <summary>
/// Dış mağaza API'si. Kimlik: X-Api-Key başlığı. Her işlem yalnızca anahtarın mağazasının siparişlerini görür;
/// başka mağazanın siparişi ile hiç olmayan sipariş aynı 404'ü alır.
/// </summary>
[ApiController]
[Route("api/v1/orders")]
[Authorize(AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[IgnoreAntiforgeryToken]
[ServiceFilter(typeof(PlanLimitFilter))]
public sealed class OrdersController(IOrderIntakeService intake, IQuotaService quota) : ControllerBase
{
    public const string IdempotencyHeader = "Idempotency-Key";

    private int MerchantId => int.Parse(User.FindFirst(AppClaims.MerchantId)!.Value);

    /// <summary>Sipariş oluşturur. Aynı Idempotency-Key ile tekrar gelirse ilk sipariş 200 ile döner.</summary>
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateOrderRequest request, CancellationToken ct)
    {
        Request.Headers.TryGetValue(IdempotencyHeader, out var key);
        try
        {
            var result = await intake.CreateAsync(MerchantId, request, key.ToString(), ct);
            if (!result.Duplicate)
            {
                // Kota siparişi asla reddetmez; aşım faturada "fazla kullanım" olur. Mağaza başlıktan görebilir.
                var usage = await quota.CountOrderAsync(MerchantId, ct);
                Response.Headers["X-KuryeOps-Quota"] = $"{usage.Used}/{usage.Limit}";
                if (usage.IsOverage) Response.Headers["X-KuryeOps-Overage"] = "true";
            }
            return result.Duplicate
                ? Ok(result)
                : CreatedAtAction(nameof(Get), new { orderNo = result.OrderNo }, result);
        }
        catch (OrderValidationException ex)
        {
            return ValidationProblem(new ValidationProblemDetails(ex.Errors)
            {
                Title = "İstek doğrulanamadı",
                Status = StatusCodes.Status400BadRequest
            });
        }
    }

    [HttpGet("{orderNo}")]
    public async Task<IActionResult> Get(string orderNo, CancellationToken ct)
    {
        var order = await intake.GetAsync(MerchantId, orderNo, ct);
        return order is null ? NotFoundProblem() : Ok(order);
    }

    [HttpPost("{orderNo}/cancel")]
    public async Task<IActionResult> Cancel(string orderNo, [FromBody] CancelOrderRequest? request, CancellationToken ct)
    {
        var result = await intake.CancelAsync(MerchantId, orderNo, request?.Reason, ct);
        if (result is null) return NotFoundProblem();
        if (!result.Ok)
            return Problem(title: "Sipariş iptal edilemedi", detail: result.Error, statusCode: StatusCodes.Status409Conflict);
        return Ok(await intake.GetAsync(MerchantId, orderNo, ct));
    }

    private ObjectResult NotFoundProblem() =>
        Problem(title: "Sipariş bulunamadı", detail: "Bu numarayla size ait bir sipariş yok.", statusCode: StatusCodes.Status404NotFound);
}
