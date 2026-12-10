using System.Reflection;
using System.Security.Claims;
using KuryeOps.Web.Api;
using KuryeOps.Web.Api.V1;
using KuryeOps.Web.Services.Api;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;

namespace KuryeOps.Tests.Api;

public class ApiScopeTests
{
    [Fact]
    public void Every_api_v1_action_requires_a_scope()
    {
        var missing = typeof(OrdersController).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && t.GetCustomAttribute<RouteAttribute>()?.Template.StartsWith("api/v1") == true)
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Select(m => (t, m)))
            .Where(x => x.m.GetCustomAttributes<HttpMethodAttribute>().Any() && x.m.GetCustomAttribute<RequireScopeAttribute>() is null
                        && x.t.GetCustomAttribute<RequireScopeAttribute>() is null)
            .Select(x => $"{x.t.Name}.{x.m.Name}").ToList();
        Assert.True(missing.Count == 0, string.Join(", ", missing));
    }

    [Fact]
    public void Legacy_keys_keep_orders_and_new_keys_get_everything()
    {
        Assert.Equal([ApiScopes.OrdersRead, ApiScopes.OrdersWrite], ApiScopes.Effective(null));
        Assert.Equal(ApiScopes.All, ApiScopes.Effective(ApiScopes.Format(ApiScopes.All)));
        Assert.Equal([ApiScopes.ShipmentsRead], ApiScopes.Parse("shipments:read, bilinmeyen"));
    }

    [Fact]
    public async Task Shipment_only_key_cannot_create_orders()
    {
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ApiScopes.ClaimType, ApiScopes.ShipmentsRead)], "ApiKey"))
        };
        var ctx = new AuthorizationFilterContext(new ActionContext(http, new RouteData(), new ActionDescriptor()), []);
        await new RequireScopeAttribute(ApiScopes.OrdersWrite).OnAuthorizationAsync(ctx);
        var result = Assert.IsType<ObjectResult>(ctx.Result);
        Assert.Equal(403, result.StatusCode);
        Assert.Equal("scope_missing", ((ProblemDetails)result.Value!).Extensions["code"]);
    }
}
