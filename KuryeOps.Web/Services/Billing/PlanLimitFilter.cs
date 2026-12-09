using KuryeOps.Web.Constants;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace KuryeOps.Web.Services.Billing;

/// <summary>
/// Mağaza API'sinde paket bazlı dakikalık istek sınırı ve API çağrısı sayacı. Yetkilendirmeden sonra çalışır
/// (mağaza kimliği API anahtarından gelir). Aşımda Türkçe 429 ProblemDetails ve Retry-After.
/// </summary>
public sealed class PlanLimitFilter(IPlanService plans, IQuotaService quota, MerchantRateLimiter limiter) : IAsyncActionFilter
{
    public const int DefaultRequestsPerMinute = 30;

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (!int.TryParse(context.HttpContext.User.FindFirst(AppClaims.MerchantId)?.Value, out var merchantId))
        {
            await next();
            return;
        }

        var ct = context.HttpContext.RequestAborted;
        var plan = await plans.GetPlanAsync(merchantId, ct);
        var rpm = plan?.RequestsPerMinute ?? DefaultRequestsPerMinute;
        if (!limiter.TryAcquire(merchantId, rpm))
        {
            context.HttpContext.Response.Headers.RetryAfter = "60";
            context.Result = new ObjectResult(new ProblemDetails
            {
                Status = StatusCodes.Status429TooManyRequests,
                Title = "Çok fazla istek",
                Detail = $"{plan?.Name ?? "Mevcut"} paketinin dakikalık istek sınırı ({rpm}) aşıldı. Bir dakika sonra tekrar deneyin ya da paketi yükseltin.",
                Instance = context.HttpContext.Request.Path
            })
            { StatusCode = StatusCodes.Status429TooManyRequests, ContentTypes = { "application/problem+json" } };
            return;
        }

        await quota.CountApiCallAsync(merchantId, ct);
        await next();
    }
}
