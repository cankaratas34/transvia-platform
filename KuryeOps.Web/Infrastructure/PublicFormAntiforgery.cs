using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace KuryeOps.Web.Infrastructure;

/// <summary>
/// Herkese açık formlar için CSRF denetimi. Antiforgery belirteci sayfayı açan kullanıcıya bağlıdır: sayfa açıkken aynı
/// tarayıcıda başka bir sekmede giriş ya da çıkış yapılırsa belirteç geçersiz olur ve <see cref="ValidateAntiForgeryTokenAttribute"/>
/// açıklamasız "400 İstek tamamlanamadı" döner. Bu filtre aynı denetimi yapar, geçmezse formu ilk adımdan "yeniden gönderin"
/// iletisiyle açar (koruma aynı, yalnızca sonuç anlaşılır).
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class PublicFormAntiforgeryAttribute(string returnPath) : Attribute, IAsyncAuthorizationFilter
{
    public const string Flag = "form";
    public const string Expired = "yenile";

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var antiforgery = context.HttpContext.RequestServices.GetRequiredService<IAntiforgery>();
        if (await antiforgery.IsRequestValidAsync(context.HttpContext)) return;
        context.Result = new RedirectResult($"{returnPath}?{Flag}={Expired}");
    }
}
