using System.Security.Cryptography;
using System.Text;
using KuryeOps.Web.Services.Api;

namespace KuryeOps.Tests;

public class ApiKeyServiceTests
{
    private static readonly FixedTime Clock = new(new DateTime(2026, 12, 9, 10, 0, 0));

    [Fact]
    public async Task Create_Returns_Key_With_ko_Prefix_And_Stores_Only_Hash()
    {
        using var db = TestDb.Create();
        TestDb.SeedOrderScenario(db);
        var service = new ApiKeyService(db, Clock);

        var (id, raw) = await service.CreateAsync(1, "Demo mağaza");

        Assert.StartsWith("ko_live_", raw);
        Assert.Equal(8 + 32, raw.Length);
        var stored = db.ApiKeys.Single(k => k.ApiKeyId == id);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(raw))), stored.KeyHash);
        Assert.Equal(raw[..12], stored.KeyPrefix);
        Assert.DoesNotContain(raw, stored.KeyHash + stored.KeyPrefix + stored.Name);
        Assert.True(stored.IsActive);
    }

    [Fact]
    public async Task Validate_Returns_MerchantId_For_Valid_Key()
    {
        using var db = TestDb.Create();
        TestDb.SeedOrderScenario(db);
        var service = new ApiKeyService(db, Clock);
        var (id, raw) = await service.CreateAsync(1, "Demo mağaza");

        var merchantId = await service.ValidateAsync(raw);

        Assert.Equal(1, merchantId);
        Assert.Equal(Clock.GetLocalNow().DateTime, db.ApiKeys.Single(k => k.ApiKeyId == id).LastUsedAt);
    }

    [Fact]
    public async Task Validate_Returns_Null_For_Inactive_Or_Unknown_Key()
    {
        using var db = TestDb.Create();
        TestDb.SeedOrderScenario(db);
        var service = new ApiKeyService(db, Clock);
        var (id, raw) = await service.CreateAsync(1, "Demo mağaza");
        db.ApiKeys.Single(k => k.ApiKeyId == id).IsActive = false;
        db.SaveChanges();

        Assert.Null(await service.ValidateAsync(raw));
        Assert.Null(await service.ValidateAsync("ko_live_" + new string('x', 32)));
        Assert.Null(await service.ValidateAsync(""));
        Assert.Null(await service.ValidateAsync("bozuk"));
    }
}
