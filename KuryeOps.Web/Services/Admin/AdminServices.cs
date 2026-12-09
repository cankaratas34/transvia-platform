using Microsoft.Extensions.DependencyInjection;

namespace KuryeOps.Web.Services.Admin;

public static class AdminServices
{
    /// <summary>Yönetim ekranları: denetim, kayıt defteri, belge deposu ve Resources altındaki her kaynak (IAdminResource).</summary>
    public static IServiceCollection AddAdminScreens(this IServiceCollection services, string documentsPath)
    {
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<AdminRegistry>();
        services.AddSingleton<IDocumentStore>(new DocumentStore(documentsPath));
        foreach (var type in typeof(AdminRegistry).Assembly.GetTypes()
                     .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IAdminResource).IsAssignableFrom(t)))
            services.AddScoped(typeof(IAdminResource), type);
        return services;
    }
}
