using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace KuryeOps.Web.Infrastructure;

/// <summary>
/// "Demo verisini yükle" geçidi: Development'ta her zaman açık; başka ortamda yalnızca <c>Demo:EnableSeedButton=true</c> iken
/// (varsayılan kapalı). Kapalıyken yetkilendirmeden önce 404 döner: anonim de Admin de uç noktanın varlığını göremez.
/// Açıkken de denetleyicideki [Authorize(Roles = Admin)] geçerlidir.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class DemoSeedEnabledAttribute : Attribute, IAsyncAuthorizationFilter, IOrderedFilter
{
    public const string Setting = "Demo:EnableSeedButton";

    public int Order => int.MinValue;

    public static bool IsEnabled(IWebHostEnvironment env, IConfiguration config) =>
        env.IsDevelopment() || config.GetValue<bool>(Setting);

    public Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var services = context.HttpContext.RequestServices;
        if (!IsEnabled(services.GetRequiredService<IWebHostEnvironment>(), services.GetRequiredService<IConfiguration>()))
            context.Result = new NotFoundResult();
        return Task.CompletedTask;
    }
}
