using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.Filters;

namespace KuryeOps.Web.Infrastructure;

/// <summary>
/// Yalnızca Development'ta var olan denetleyici. Başka ortamda <see cref="DevelopmentOnlyConvention"/> eylemlerini uç nokta
/// tablosundan çıkarır: istek yetkilendirmeye bile ulaşmaz, anonim de Admin de 404 alır (uç noktanın varlığı sızmaz).
/// Filtre ikinci kattır: kural kaydedilmemiş bir uygulamada da Development dışında 404 döner.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class DevelopmentOnlyAttribute : Attribute, IAsyncAuthorizationFilter, IOrderedFilter
{
    public int Order => int.MinValue;

    public Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var env = context.HttpContext.RequestServices.GetRequiredService<IWebHostEnvironment>();
        if (!env.IsDevelopment()) context.Result = new NotFoundResult();
        return Task.CompletedTask;
    }
}

public sealed class DevelopmentOnlyConvention(bool isDevelopment) : IControllerModelConvention
{
    public void Apply(ControllerModel controller)
    {
        if (isDevelopment || !controller.Attributes.OfType<DevelopmentOnlyAttribute>().Any()) return;
        controller.Actions.Clear();
    }
}

/// <summary>
/// [DemoSeedEnabled] denetleyicileri: geçit kapalıysa (Development değil ve Demo:EnableSeedButton kapalı) eylemler uç nokta
/// tablosundan çıkarılır; yetkilendirme ara katmanı 401 dönemeden herkes 404 alır. Ayar açılışta okunur.
/// </summary>
public sealed class DemoSeedConvention(bool enabled) : IControllerModelConvention
{
    public void Apply(ControllerModel controller)
    {
        if (enabled || !controller.Attributes.OfType<DemoSeedEnabledAttribute>().Any()) return;
        controller.Actions.Clear();
    }
}

public static class DevelopmentOnlyExtensions
{
    public static IServiceCollection AddKuryeOpsDevelopmentOnly(this IServiceCollection services, IWebHostEnvironment env)
    {
        services.Configure<MvcOptions>(o => o.Conventions.Add(new DevelopmentOnlyConvention(env.IsDevelopment())));
        services.AddOptions<MvcOptions>().Configure<IConfiguration>((o, config) =>
            o.Conventions.Add(new DemoSeedConvention(DemoSeedEnabledAttribute.IsEnabled(env, config))));
        return services;
    }
}
