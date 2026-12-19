using System.Reflection;
using KuryeOps.Web.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ActionConstraints;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Routing;

namespace KuryeOps.Web.Infrastructure;

/// <summary>
/// Bir controller eyleminin yolu ve yetkisi. <see cref="Roles"/> null ve <see cref="AnyAuthenticated"/> true ise her girişli kullanıcı;
/// <see cref="Anonymous"/> ise herkes; <see cref="ApiKey"/> ise X-Api-Key.
/// </summary>
public sealed record RouteEntry(string Method, string Template, string Controller, string Action,
    IReadOnlyList<string>? Roles, bool Anonymous, bool AnyAuthenticated, bool ApiKey, bool HasAuthorizeAttribute,
    bool ValidatesAntiforgery, bool IgnoresAntiforgery)
{
    public bool IsApi => Template.StartsWith("api/", StringComparison.OrdinalIgnoreCase);
    public string Key => $"{Method} /{Template}";

    /// <summary>Rolün bu eyleme öznitelik düzeyinde girip giremeyeceği (eylemin içindeki ek kontroller hariç). role null = girişsiz.</summary>
    public bool Allows(string? role) =>
        Anonymous || (!ApiKey && role is not null && (Roles is null ? AnyAuthenticated : Roles.Contains(role)));
}

/// <summary>Uygulamadaki tüm controller eylemlerini yansıma ile listeler (tarama betiği, yetki matrisi testi).</summary>
public static class RouteCatalog
{
    public static IReadOnlyList<RouteEntry> FromAssembly(Assembly assembly) =>
        assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(ControllerBase).IsAssignableFrom(t))
            .SelectMany(t => t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .Where(m => !m.IsSpecialName && m.GetCustomAttribute<NonActionAttribute>() is null)
                .SelectMany(m => Describe(t, m)))
            .OrderBy(e => e.Template, StringComparer.OrdinalIgnoreCase).ThenBy(e => e.Method)
            .ToList();

    private static IEnumerable<RouteEntry> Describe(Type controller, MethodInfo action)
    {
        var controllerName = controller.Name.EndsWith("Controller") ? controller.Name[..^"Controller".Length] : controller.Name;
        var classRoute = controller.GetCustomAttributes<RouteAttribute>(true).FirstOrDefault()?.Template;
        var methodAttrs = action.GetCustomAttributes<HttpMethodAttribute>(true).ToList();

        var authorizes = controller.GetCustomAttributes<AuthorizeAttribute>(true).Concat(action.GetCustomAttributes<AuthorizeAttribute>(true)).ToList();
        var anonymous = controller.GetCustomAttribute<AllowAnonymousAttribute>(true) is not null || action.GetCustomAttribute<AllowAnonymousAttribute>(true) is not null;
        var apiKey = authorizes.Any(a => a.AuthenticationSchemes?.Contains(ApiKeyAuthenticationHandler.SchemeName) == true);
        // Birden çok [Authorize(Roles)] hepsi birden sağlanmalı: etkin roller kesişimdir.
        IReadOnlyList<string>? roles = null;
        foreach (var a in authorizes.Where(a => !string.IsNullOrWhiteSpace(a.Roles)))
        {
            var set = a.Roles!.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            roles = roles is null ? set : roles.Intersect(set).ToArray();
        }
        // "Mode:{mod}" politikası: yalnızca o modu kapsayan roller (Services/Modes/ModeRoles).
        foreach (var a in authorizes)
            if (KuryeOps.Web.Services.Modes.ModePolicy.ModeOf(a.Policy) is { } mode)
            {
                var set = KuryeOps.Web.Services.Modes.ModeRoles.RolesFor(mode);
                roles = roles is null ? set.ToArray() : roles.Intersect(set).ToArray();
            }
        var validates = action.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>(true) is not null
            || controller.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>(true) is not null
            // Herkese açık formlar aynı denetimi kendi filtresiyle yapar (geçmezse 400 yerine açıklamalı yönlendirme).
            || action.GetCustomAttribute<PublicFormAntiforgeryAttribute>(true) is not null;
        var ignores = action.GetCustomAttribute<IgnoreAntiforgeryTokenAttribute>(true) is not null
            || controller.GetCustomAttribute<IgnoreAntiforgeryTokenAttribute>(true) is not null;

        var verbs = methodAttrs.Count == 0
            ? [("GET", (string?)null)]
            : methodAttrs.SelectMany(h => h.HttpMethods.Select(v => (v, h.Template))).ToList();

        foreach (var (verb, template) in verbs)
        {
            string path;
            if (template?.StartsWith('/') == true || template?.StartsWith("~/") == true) path = template.TrimStart('~', '/');
            else if (classRoute is not null) path = string.IsNullOrEmpty(template) ? classRoute : $"{classRoute}/{template}";
            else if (template is not null) path = template;
            else
            {
                // Kalıp yol: {controller}/{action}/{id?}; int "id" parametresi yola girer.
                var hasId = action.GetParameters().Any(p => p.Name == "id");
                path = $"{controllerName}/{action.Name}" + (hasId ? "/{id}" : "");
            }
            path = path.Replace("[controller]", controllerName).Replace("[action]", action.Name).TrimEnd('/');

            yield return new RouteEntry(verb, path, controllerName, action.Name, roles, anonymous,
                AnyAuthenticated: authorizes.Count > 0 && !apiKey, apiKey, authorizes.Count > 0, validates, ignores);
        }
    }
}
