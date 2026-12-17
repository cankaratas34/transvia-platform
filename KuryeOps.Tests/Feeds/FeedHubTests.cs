using System.Security.Claims;
using KuryeOps.Tests.Freight;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Billing;
using KuryeOps.Web.Services.Feeds;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;

namespace KuryeOps.Tests.Feeds;

public class FeedHubTests
{
    private sealed class Ctx(ClaimsPrincipal user) : HubCallerContext
    {
        public override string ConnectionId => "c1";
        public override string? UserIdentifier => null;
        public override ClaimsPrincipal? User => user;
        public override IDictionary<object, object?> Items { get; } = new Dictionary<object, object?>();
        public override IFeatureCollection Features { get; } = new FeatureCollection();
        public override CancellationToken ConnectionAborted => CancellationToken.None;
        public override void Abort() { }
    }

    private static ClaimsPrincipal User(string role, int? merchant = null) => new(new ClaimsIdentity(
        new[] { new Claim(ClaimTypes.Role, role) }.Concat(merchant is { } m ? [new Claim(AppClaims.MerchantId, m.ToString())] : []), "test"));

    private static (FeedHub Hub, FeedSubscriptions Subs) Hub(string plan, ClaimsPrincipal user)
    {
        var db = FreightTestDb.Create(plan);
        var subs = new FeedSubscriptions();
        return (new FeedHub(subs, new KuryeOps.Web.Services.Modes.ModeAccess(new FeatureGate(db, FreightTestDb.Plans(db)))) { Context = new Ctx(user) }, subs);
    }

    [Fact]
    public async Task Merchant_cannot_subscribe_to_mode_outside_plan()
    {
        var (hub, subs) = Hub("growth", User(Roles.MerchantStaff, 1));
        Assert.True(await hub.Subscribe("sea", 30, 0, 50, 40));
        Assert.False(await hub.Subscribe("rail", 30, 0, 50, 40));
        Assert.Equal("sea", subs.All().Single().Value.Mode);
    }

    [Fact]
    public async Task Staff_without_merchant_and_unknown_mode_are_rejected()
    {
        var (hub, subs) = Hub("scale", User(Roles.MerchantStaff));
        Assert.False(await hub.Subscribe("sea", 30, 0, 50, 40));
        var (ops, _) = Hub("starter", User(Roles.Admin));
        Assert.False(await ops.Subscribe("space", 30, 0, 50, 40));
        Assert.True(await ops.Subscribe("rail", double.NaN, 0, 50, 40));   // bozuk kutu → tüm dünya
        Assert.Equal(0, subs.Count);
    }
}
