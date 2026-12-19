using System.Net.Http.Json;
using System.Text.Json;
using KuryeOps.Web.Api.V1;
using KuryeOps.Web.Controllers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace KuryeOps.Tests;

public class OpenApiTests
{
    private static async Task<JsonElement> Document()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddControllersWithViews().AddApplicationPart(typeof(HomeController).Assembly);
        builder.Services.AddKuryeOpsOpenApi();
        var app = builder.Build();
        app.MapOpenApi();
        app.MapControllers();
        await app.StartAsync();
        var response = await app.GetTestClient().GetAsync("/openapi/v1.json");
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Fact]
    public async Task OpenApi_Document_Lists_Orders_Endpoints_And_ApiKey_Scheme()
    {
        var doc = await Document();

        var paths = doc.GetProperty("paths").EnumerateObject().Select(p => p.Name).ToList();
        Assert.Equal(["/api/v1/food/customers/{email}", "/api/v1/food/districts", "/api/v1/food/orders", "/api/v1/food/orders/{trackingNo}",
            "/api/v1/food/restaurants", "/api/v1/food/restaurants/{code}", "/api/v1/orders", "/api/v1/orders/{orderNo}", "/api/v1/orders/{orderNo}/cancel",
            "/api/v1/shipments", "/api/v1/shipments/{reference}", "/api/v1/shipments/{reference}/milestones", "/api/v1/shipments/{reference}/position"],
            paths.Order(StringComparer.Ordinal));   // panelin iç uçları yok

        var scheme = doc.GetProperty("components").GetProperty("securitySchemes").GetProperty("ApiKey");
        Assert.Equal("apiKey", scheme.GetProperty("type").GetString());
        Assert.Equal("header", scheme.GetProperty("in").GetString());
        Assert.Equal("X-Api-Key", scheme.GetProperty("name").GetString());

        var create = doc.GetProperty("paths").GetProperty("/api/v1/orders").GetProperty("post");
        Assert.Equal("Sipariş oluştur", create.GetProperty("summary").GetString());
        Assert.Contains(create.GetProperty("parameters").EnumerateArray(), p => p.GetProperty("name").GetString() == "Idempotency-Key");
        var codes = create.GetProperty("responses").EnumerateObject().Select(r => r.Name).ToHashSet();
        Assert.Superset(new HashSet<string> { "200", "201", "400", "401", "413", "429" }, codes);

        var cancel = doc.GetProperty("paths").GetProperty("/api/v1/orders/{orderNo}/cancel").GetProperty("post").GetProperty("responses");
        Assert.True(cancel.TryGetProperty("409", out _));
        var notFound = cancel.GetProperty("404").GetProperty("content").GetProperty("application/problem+json").GetProperty("example");
        Assert.Equal("Sipariş bulunamadı", notFound.GetProperty("title").GetString());
    }

    [Fact]
    public async Task OpenApi_Shipments_Have_Turkish_Errors_And_Example()
    {
        var doc = await Document();
        var post = doc.GetProperty("paths").GetProperty("/api/v1/shipments/{reference}/milestones").GetProperty("post");
        var conflict = post.GetProperty("responses").GetProperty("409");
        Assert.Contains("milestone_conflict", conflict.GetProperty("description").GetString());
        Assert.Equal("DEP", post.GetProperty("requestBody").GetProperty("content").GetProperty("application/json").GetProperty("example").GetProperty("code").GetString());
    }
}
