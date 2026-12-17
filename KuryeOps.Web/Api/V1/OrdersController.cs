using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Api;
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
[Tags("Siparişler")]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status413PayloadTooLarge, "application/problem+json")]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
public sealed class OrdersController(IOrderIntakeService intake, IQuotaService quota) : ControllerBase
{
    public const string IdempotencyHeader = "Idempotency-Key";

    private int MerchantId => int.Parse(User.FindFirst(AppClaims.MerchantId)!.Value);

    /// <summary>Sipariş oluşturur. Aynı Idempotency-Key ile tekrar gelirse ilk sipariş 200 ile döner.</summary>
    [HttpPost]
    [RequireScope(ApiScopes.OrdersWrite)]
    [Consumes("application/json")]
    [EndpointSummary("Sipariş oluştur")]
    [EndpointDescription("Siparişi Transvia'ya iletir. Yanıttaki `trackingUrl` müşteriye gönderilebilecek takip bağlantısıdır. "
        + "Kota siparişi asla reddetmez: aşım faturada fazla kullanım olarak görünür ve `X-KuryeOps-Overage: true` başlığı eklenir.")]
    [ProducesResponseType(typeof(IntakeResult), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(IntakeResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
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
    [RequireScope(ApiScopes.OrdersRead)]
    [EndpointSummary("Sipariş durumunu sorgula")]
    [EndpointDescription("Siparişin güncel durumu, söz verilen teslim zamanı, kurye adı (yalnızca ad ve soyadın baş harfi) ve hareket geçmişi.")]
    [ProducesResponseType(typeof(OrderStatusResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(string orderNo, CancellationToken ct)
    {
        var order = await intake.GetAsync(MerchantId, orderNo, ct);
        return order is null ? NotFoundProblem() : Ok(order);
    }

    [HttpPost("{orderNo}/cancel")]
    [RequireScope(ApiScopes.OrdersWrite)]
    [EndpointSummary("Siparişi iptal et")]
    [EndpointDescription("Yalnızca Alındı, Hazırlanıyor ve Paketlendi aşamalarında iptal edilebilir. Gövde isteğe bağlı: `{ \"reason\": \"...\" }`.")]
    [ProducesResponseType(typeof(OrderStatusResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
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
