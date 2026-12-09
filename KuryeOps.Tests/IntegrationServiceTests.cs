using KuryeOps.Web.Services.Api;

namespace KuryeOps.Tests;

public class IntegrationServiceTests
{
    private static readonly FixedTime Clock = new(new DateTime(2026, 12, 9, 10, 0, 0));

    [Fact]
    public async Task CreateWebhook_Generates_Secret_When_Blank_And_Keeps_Given_One()
    {
        using var db = TestDb.Create();
        TestDb.SeedOrderScenario(db);
        var service = new IntegrationService(db, Clock);

        var (_, generated) = await service.CreateWebhookAsync(1, "https://magaza.test/hook", null, default);
        var (_, given) = await service.CreateWebhookAsync(1, "https://magaza.test/hook2", "benim-sirrim-1234", default);

        Assert.StartsWith("whsec_", generated);
        Assert.True(generated.Length >= 30);
        Assert.Equal("benim-sirrim-1234", given);
        Assert.Equal(2, db.WebhookEndpoints.Count(e => e.IsActive));
    }

    [Fact]
    public async Task Deactivate_Key_Stops_Validation_And_Lists_It_As_Inactive()
    {
        using var db = TestDb.Create();
        TestDb.SeedOrderScenario(db);
        var keys = new ApiKeyService(db, Clock);
        var (id, raw) = await keys.CreateAsync(1, "Demo");
        var service = new IntegrationService(db, Clock);

        Assert.True(await service.DeactivateKeyAsync(id, default));

        Assert.Null(await keys.ValidateAsync(raw));
        var overview = await service.OverviewAsync(default);
        var row = Assert.Single(overview.Keys);
        Assert.False(row.IsActive);
        Assert.Equal(raw[..12], row.KeyPrefix);
        Assert.False(await service.DeactivateKeyAsync(999, default));
    }
}
