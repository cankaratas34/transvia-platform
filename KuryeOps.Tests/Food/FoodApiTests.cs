using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using KuryeOps.Web.Api;
using KuryeOps.Web.Api.V1;
using KuryeOps.Web.Data;
using KuryeOps.Web.Infrastructure;
using KuryeOps.Web.Services;
using KuryeOps.Web.Services.Api;
using KuryeOps.Web.Services.Billing;
using KuryeOps.Web.Services.Site;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace KuryeOps.Tests.Food;

/// <summary>Yemek API'si HTTP üzerinden: yaka dışı 422, minimum sepet 422, modül kapalı 403, başka müşteri 404.</summary>
public class FoodApiTests
{
    private sealed class Links : ITrackingLinks
    {
        public string For(string token) => "http://test/t/" + token;
    }

    private sealed record Host(HttpClient Client, FoodFixture Fixture, string Key) : IDisposable
    {
        public void Dispose() => Fixture.Dispose();
    }

    private static async Task<Host> Start(bool moduleOn = true)
    {
        var f = new FoodFixture();
        await f.SeedAsync(MiniFoodSeed.Create());
        var merchant = f.Db.Merchants.Single(m => m.Slug == "sicak-sepet");
        merchant.FoodModuleEnabled = moduleOn;
        f.Db.SaveChanges();
        var (_, key) = await new ApiKeyService(f.Db, TimeProvider.System).CreateAsync(merchant.MerchantId, "sicak-sepet");

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddControllers().AddApplicationPart(typeof(FoodController).Assembly);
        builder.Services.AddDbContext<KuryeOpsDbContext>(o => o
            .UseInMemoryDatabase(f.DbName, x => x.EnableNullChecks(false))
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
        builder.Services.AddSingleton<TimeProvider>(f.Clock);
        builder.Services.AddMemoryCache();
        builder.Services.AddScoped<IApiKeyService, ApiKeyService>();
        builder.Services.AddScoped<IPlanService, PlanService>();
        builder.Services.AddScoped<IFeatureGate, FeatureGate>();
        builder.Services.AddScoped<IQuotaService, QuotaService>();
        builder.Services.AddSingleton<MerchantRateLimiter>();
        builder.Services.AddScoped<PlanLimitFilter>();
        builder.Services.AddSingleton<ITrackingLinks, Links>();
        builder.Services.AddSingleton<IPanelText, PanelText>();
        FoodFixture.AddFood(builder.Services);
        builder.Services.AddAuthentication()
            .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(ApiKeyAuthenticationHandler.SchemeName, null);
        builder.Services.AddAuthorization();
        var app = builder.Build();
        app.UseKuryeOpsStatusPages();
        app.UseRouting();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        await app.StartAsync();
        return new Host(app.GetTestClient(), f, key);
    }

    private static HttpRequestMessage Req(HttpMethod m, string url, string key, object? body = null)
    {
        var r = new HttpRequestMessage(m, url);
        r.Headers.Add("X-Api-Key", key);
        if (body is not null) r.Content = JsonContent.Create(body);
        return r;
    }

    private static int Item(Host h, string name) => h.Fixture.Db.MenuItems.Single(m => m.ItemName == name).MenuItemId;

    [Fact]
    public async Task Order_Is_Created_And_Readable_By_Its_Customer_Only()
    {
        using var h = await Start();
        var res = await h.Client.SendAsync(Req(HttpMethod.Post, "/api/v1/food/orders", h.Key,
            new { customerEmail = "elif@sicak-sepet.example", restaurantCode = "YR-A01", items = new[] { new { menuItemId = Item(h, "Adana kebap"), quantity = 1 } } }));
        Assert.Equal(HttpStatusCode.Created, res.StatusCode);
        var no = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("trackingNo").GetString()!;
        Assert.StartsWith("YM-", no);

        var mine = await h.Client.SendAsync(Req(HttpMethod.Get, $"/api/v1/food/orders/{no}?customer=elif@sicak-sepet.example", h.Key));
        Assert.Equal(HttpStatusCode.OK, mine.StatusCode);
        Assert.Equal("Received", (await mine.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
        var other = await h.Client.SendAsync(Req(HttpMethod.Get, $"/api/v1/food/orders/{no}?customer=mert@sicak-sepet.example", h.Key));
        Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);
    }

    [Fact]
    public async Task Other_Side_And_Small_Basket_Return_422_With_A_Code()
    {
        using var h = await Start();
        var side = await h.Client.SendAsync(Req(HttpMethod.Post, "/api/v1/food/orders", h.Key,
            new { customerEmail = "elif@sicak-sepet.example", restaurantCode = "YR-E01", items = new[] { new { menuItemId = Item(h, "Urfa kebap"), quantity = 1 } } }));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, side.StatusCode);
        var body = await side.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("food.err.side", body.GetProperty("code").GetString());
        Assert.Contains("yaka", body.GetProperty("detail").GetString());

        var small = await h.Client.SendAsync(Req(HttpMethod.Post, "/api/v1/food/orders", h.Key,
            new { customerEmail = "elif@sicak-sepet.example", restaurantCode = "YR-A01", items = new[] { new { menuItemId = Item(h, "Ayran"), quantity = 1 } } }));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, small.StatusCode);
        Assert.Equal("food.err.min_basket", (await small.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        Assert.Empty(h.Fixture.Db.FoodOrders.AsNoTracking());
    }

    [Fact]
    public async Task Restaurants_Are_Filtered_By_Side()
    {
        using var h = await Start();
        var res = await h.Client.SendAsync(Req(HttpMethod.Get, "/api/v1/food/restaurants?side=Avrupa", h.Key));
        var list = await res.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(["YR-E01"], list.EnumerateArray().Select(r => r.GetProperty("code").GetString()));
        Assert.Equal(HttpStatusCode.BadRequest, (await h.Client.SendAsync(Req(HttpMethod.Get, "/api/v1/food/restaurants?side=Ege", h.Key))).StatusCode);
    }

    [Fact]
    public async Task Firm_Without_Food_Module_Gets_403()
    {
        using var h = await Start(moduleOn: false);
        var res = await h.Client.SendAsync(Req(HttpMethod.Get, "/api/v1/food/districts", h.Key));
        Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await h.Client.GetAsync("/api/v1/food/districts")).StatusCode);
    }
}
