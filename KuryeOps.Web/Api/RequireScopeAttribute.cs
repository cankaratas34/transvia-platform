using KuryeOps.Web.Services.Api;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace KuryeOps.Web.Api;

/// <summary>
/// API anahtarının kapsamını denetler (kimlik doğrulamadan sonra). Kapsam yoksa Türkçe 403 ProblemDetails, <c>code: scope_missing</c>.
/// Kapsamı tanımlanmamış eski anahtarlar yalnızca sipariş kapsamlarını taşır (<see cref="ApiScopes.Legacy"/>).
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class RequireScopeAttribute(string scope) : Attribute, IAsyncAuthorizationFilter
{
    public const string ScopeMissing = "scope_missing";

    public string Scope { get; } = scope;

    public Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var user = context.HttpContext.User;
        if (user.Identity?.IsAuthenticated != true) return Task.CompletedTask;   // 401'i kimlik doğrulama verir
        if (user.HasClaim(ApiScopes.ClaimType, Scope)) return Task.CompletedTask;

        context.Result = Problems.Coded(context.HttpContext, StatusCodes.Status403Forbidden, "Yetki yok",
            $"Bu API anahtarında '{Scope}' kapsamı yok ({ApiScopes.Label(Scope)}). Yeni kapsamla anahtar üretin.", ScopeMissing);
        return Task.CompletedTask;
    }
}

/// <summary>Makinece okunur <c>code</c> alanı taşıyan Türkçe ProblemDetails.</summary>
public static class Problems
{
    public static ObjectResult Coded(HttpContext http, int status, string title, string? detail, string code)
    {
        var problem = new ProblemDetails { Status = status, Title = title, Detail = detail, Instance = http.Request.Path };
        problem.Extensions["code"] = code;
        return new ObjectResult(problem) { StatusCode = status, ContentTypes = { "application/problem+json" } };
    }
}
