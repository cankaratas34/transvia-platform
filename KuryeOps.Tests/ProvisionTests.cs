using KuryeOps.Web.Services.Api;
using KuryeOps.Web.Services.Demo;
using KuryeOps.Web.Models.Entities;

namespace KuryeOps.Tests;

public class ProvisionTests
{
    [Fact]
    public async Task Provision_Is_Idempotent_And_Revokes_Previous_Key()
    {
        using var db = TestDb.Create();
        TestDb.SeedOrderScenario(db);
        // Kullanıcının kendi anahtarı (dokunulmamalı).
        db.ApiKeys.Add(new ApiKey { ApiKeyId = 50, MerchantId = 1, Name = "deneme1", KeyPrefix = "ko_live_AAAA", KeyHash = "x", IsActive = true, CreatedAt = DateTime.Now });
        db.SaveChanges();
        var service = new DemoStoreProvisioner(db, new ApiKeyService(db, TimeProvider.System), new IntegrationService(db, TimeProvider.System));

        var first = await service.ProvisionAsync("Moda Kitabevi", DemoStoreProvisioner.DefaultWebhookUrl);
        var second = await service.ProvisionAsync("Moda Kitabevi", DemoStoreProvisioner.DefaultWebhookUrl);

        Assert.Equal(1, first.MerchantId);
        Assert.NotEqual(first.ApiKey, second.ApiKey);
        Assert.NotEqual(first.WebhookSecret, second.WebhookSecret);
        var keys = new ApiKeyService(db, TimeProvider.System);
        Assert.Null(await keys.ValidateAsync(first.ApiKey));            // önceki iptal
        Assert.Equal(1, await keys.ValidateAsync(second.ApiKey));
        Assert.Single(db.ApiKeys.Where(k => k.Name == DemoStoreProvisioner.KeyName && k.IsActive));
        Assert.True(db.ApiKeys.Single(k => k.Name == "deneme1").IsActive);
        Assert.Single(db.WebhookEndpoints.Where(w => w.Url == DemoStoreProvisioner.DefaultWebhookUrl && w.IsActive));
        Assert.Equal(second.WebhookSecret, db.WebhookEndpoints.Single(w => w.IsActive).Secret);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ProvisionAsync("Olmayan Mağaza", DemoStoreProvisioner.DefaultWebhookUrl));
    }

    [Fact]
    public void UserSecrets_Writer_Merges_Keys()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "secrets.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, """{"Baska:Ayar":"kalsin","KuryeOps:ApiKey":"eski"}""");

        UserSecretsFile.Merge(path, new Dictionary<string, string> { ["KuryeOps:ApiKey"] = "yeni", ["KuryeOps:BaseUrl"] = "http://localhost:5005/" });

        var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path)).RootElement;
        Assert.Equal("kalsin", json.GetProperty("Baska:Ayar").GetString());
        Assert.Equal("yeni", json.GetProperty("KuryeOps:ApiKey").GetString());
        Assert.Equal("http://localhost:5005/", json.GetProperty("KuryeOps:BaseUrl").GetString());
        Directory.Delete(Path.GetDirectoryName(path)!, true);
    }
}
