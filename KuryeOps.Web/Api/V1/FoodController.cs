using System.ComponentModel.DataAnnotations;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Api;
using KuryeOps.Web.Services.Billing;
using KuryeOps.Web.Services.Food;
using KuryeOps.Web.Services.Site;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace KuryeOps.Web.Api.V1;

public sealed class FoodOrderLineInput
{
    [Range(1, int.MaxValue, ErrorMessage = "Menü kalemi zorunludur.")]
    public int MenuItemId { get; set; }

    [Range(1, FoodOrderService.MaxQuantity, ErrorMessage = "Adet {1} ile {2} arasında olmalı.")]
    public int Quantity { get; set; }
}

public sealed class CreateFoodOrderRequest
{
    [Required(ErrorMessage = "Müşteri e-postası zorunludur."), EmailAddress(ErrorMessage = "E-posta biçimi geçersiz."), StringLength(200)]
    public string? CustomerEmail { get; set; }

    [Required(ErrorMessage = "Restoran kodu zorunludur."), StringLength(20)]
    public string? RestaurantCode { get; set; }

    [Required(ErrorMessage = "En az bir ürün gönderilmelidir."), MinLength(1, ErrorMessage = "En az bir ürün gönderilmelidir."), MaxLength(30)]
    public List<FoodOrderLineInput>? Items { get; set; }

    /// <summary>Boşsa müşterinin kayıtlı adresi kullanılır.</summary>
    public int? NeighborhoodId { get; set; }

    [StringLength(200, ErrorMessage = "Açık adres en fazla {1} karakter olabilir.")]
    public string? AddressLine { get; set; }
}

public sealed record FoodOrderCreated(string TrackingNo, string Status);

/// <summary>
/// Yemek API'si (Sıcak Sepet sitesi bunu kullanır). Kimlik X-Api-Key; anahtarın firmasında yemek modülü kapalıysa 403.
/// Restoran ve sipariş yalnızca o firmanın; başka firmanınki 404. Yaka dışı ve minimum sepet altı sipariş 422.
/// </summary>
[ApiController]
[Route("api/v1/food")]
[Authorize(AuthenticationSchemes = ApiKeyAuthenticationHandler.SchemeName)]
[IgnoreAntiforgeryToken]
[ServiceFilter(typeof(PlanLimitFilter))]
[FoodModuleRequired]
[Tags("Yemek")]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized, "application/problem+json")]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden, "application/problem+json")]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests, "application/problem+json")]
public sealed class FoodController(FoodQueries queries, FoodOrderService food, IPanelText text) : ControllerBase
{
    private int MerchantId => int.Parse(User.FindFirst(AppClaims.MerchantId)!.Value);

    [HttpGet("districts")]
    [RequireScope(ApiScopes.OrdersRead)]
    [EndpointSummary("İlçe ve mahalleler")]
    [EndpointDescription("Teslimat adresi seçimi için ilçe, yaka ve mahalle listesi.")]
    [ProducesResponseType(typeof(IReadOnlyList<FoodDistrictDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Districts(CancellationToken ct) => Ok(await queries.DistrictsAsync(ct));

    [HttpGet("restaurants")]
    [RequireScope(ApiScopes.OrdersRead)]
    [EndpointSummary("Restoranlar")]
    [EndpointDescription("Firmanın açık restoranları. `side` (Anadolu ya da Avrupa) verilirse yalnızca o yaka.")]
    [ProducesResponseType(typeof(IReadOnlyList<FoodRestaurantDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Restaurants([FromQuery] string? side, CancellationToken ct) =>
        side is not null && !FoodSides.All.Contains(side)
            ? Problem(title: "Yaka geçersiz", detail: "side Anadolu ya da Avrupa olmalı.", statusCode: StatusCodes.Status400BadRequest)
            : Ok(await queries.RestaurantsAsync(MerchantId, side, ct));

    [HttpGet("restaurants/{code}")]
    [RequireScope(ApiScopes.OrdersRead)]
    [EndpointSummary("Restoran ve menü")]
    [ProducesResponseType(typeof(FoodRestaurantDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Restaurant(string code, CancellationToken ct) =>
        await queries.RestaurantAsync(MerchantId, code, ct) is { } r ? Ok(r) : NotFoundProblem("Restoran bulunamadı");

    [HttpGet("customers/{email}")]
    [RequireScope(ApiScopes.OrdersRead)]
    [EndpointSummary("Müşteri")]
    [EndpointDescription("Müşterinin kayıtlı adresi ve yakası. Site girişinde kullanılır.")]
    [ProducesResponseType(typeof(FoodCustomerDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Customer(string email, CancellationToken ct) =>
        await queries.CustomerAsync(email, ct) is { } c ? Ok(c) : NotFoundProblem("Müşteri bulunamadı");

    [HttpPost("orders")]
    [RequireScope(ApiScopes.OrdersWrite)]
    [Consumes("application/json")]
    [EndpointSummary("Yemek siparişi ver")]
    [EndpointDescription("Sipariş restorana düşer ve bağlı bir kurye siparişi açılır. Adresin yakası restoranın yakasıyla aynı olmalı; "
        + "sepet tutarı restoranın minimum sepetinin altında olamaz. Hata yanıtında `code` alanı makine için kısa koddur.")]
    [ProducesResponseType(typeof(FoodOrderCreated), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status422UnprocessableEntity, "application/problem+json")]
    public async Task<IActionResult> Create([FromBody] CreateFoodOrderRequest request, CancellationToken ct)
    {
        var customerId = await queries.CustomerIdAsync(request.CustomerEmail!, ct);
        // Başka firmanın restoranı "yok" sayılır.
        if (customerId is null || await queries.RestaurantAsync(MerchantId, request.RestaurantCode!, ct) is null)
            return Fail(FoodResult.Fail(FoodError.NotFound, "food.err.not_found"));
        var result = await food.PlaceAsync(new PlaceFoodOrder(customerId.Value, request.RestaurantCode!,
            request.Items!.Select(i => new FoodLine(i.MenuItemId, i.Quantity)).ToList(), request.NeighborhoodId, request.AddressLine), "api:" + MerchantId, ct);
        return result.Ok
            ? Created($"/api/v1/food/orders/{result.Order!.TrackingNo}", new FoodOrderCreated(result.Order.TrackingNo, result.Order.Status))
            : Fail(result);
    }

    [HttpGet("orders/{trackingNo}")]
    [RequireScope(ApiScopes.OrdersRead)]
    [EndpointSummary("Yemek siparişi durumu")]
    [EndpointDescription("Yalnızca `customer` e-postasının siparişi döner. Kurye için yalnızca ad verilir; söz verilen saat yaklaşıktır.")]
    [ProducesResponseType(typeof(FoodOrderDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Order(string trackingNo, [FromQuery] string? customer, CancellationToken ct) =>
        string.IsNullOrWhiteSpace(customer) ? NotFoundProblem("Sipariş bulunamadı")
        : await queries.OrderAsync(MerchantId, trackingNo.Trim().ToUpperInvariant(), customer, ct) is { } o ? Ok(o) : NotFoundProblem("Sipariş bulunamadı");

    [HttpGet("orders")]
    [RequireScope(ApiScopes.OrdersRead)]
    [EndpointSummary("Müşterinin yemek siparişleri")]
    [EndpointDescription("Son 50 sipariş, en yenisi önce.")]
    [ProducesResponseType(typeof(IReadOnlyList<FoodOrderDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Orders([FromQuery] string? customer, CancellationToken ct) =>
        Ok(string.IsNullOrWhiteSpace(customer) ? [] : await queries.OrdersAsync(MerchantId, customer, ct));

    private ObjectResult Fail(FoodResult r)
    {
        var status = r.Error switch
        {
            FoodError.NotFound => StatusCodes.Status404NotFound,
            FoodError.Conflict => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status422UnprocessableEntity
        };
        var problem = Problem(title: "Sipariş verilemedi", detail: text.For("tr")[r.ErrorKey!], statusCode: status);
        if (problem.Value is ProblemDetails pd) pd.Extensions["code"] = r.ErrorKey;
        return problem;
    }

    private ObjectResult NotFoundProblem(string title) =>
        Problem(title: title, detail: "Bu anahtarla erişilebilen böyle bir kayıt yok.", statusCode: StatusCodes.Status404NotFound);
}

/// <summary>Anahtarın firmasında yemek modülü kapalıysa 403 (problem+json).</summary>
public sealed class FoodModuleRequiredAttribute : Attribute, IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var claim = context.HttpContext.User.FindFirst(AppClaims.MerchantId)?.Value;
        var queries = context.HttpContext.RequestServices.GetRequiredService<FoodQueries>();
        if (!int.TryParse(claim, out var merchantId) || !await queries.ModuleEnabledAsync(merchantId, context.HttpContext.RequestAborted))
        {
            context.Result = new ObjectResult(new ProblemDetails
            {
                Title = "Yemek modülü kapalı",
                Detail = "Bu firmada yemek modülü açık değil. Transvia yöneticisinden modülü açmasını isteyin.",
                Status = StatusCodes.Status403Forbidden
            }) { StatusCode = StatusCodes.Status403Forbidden, ContentTypes = { "application/problem+json" } };
            return;
        }
        await next();
    }
}
