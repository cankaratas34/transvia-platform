using System.Text.RegularExpressions;
using KuryeOps.Web.Services.Demo;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Infrastructure;

/// <summary>
/// Yalnızca Development'ta çalışan komut satırı işleri: `dotnet run --project KuryeOps.Web -- &lt;komut&gt;`.
/// Komut çalışırsa uygulama sunucuyu başlatmadan çıkar.
/// </summary>
public static partial class DevCommands
{
    public static readonly string[] Names = ["provision-demo-store", "generate-er", "crawl-plan"];

    public static async Task<bool> TryRunAsync(WebApplication app, string[] args)
    {
        var command = args.FirstOrDefault(a => Names.Contains(a));
        if (command is null) return false;
        if (!app.Environment.IsDevelopment())
        {
            Console.Error.WriteLine($"'{command}' yalnızca Development ortamında çalışır.");
            Environment.ExitCode = 1;
            return true;
        }

        using var scope = app.Services.CreateScope();
        try
        {
            switch (command)
            {
                case "provision-demo-store":
                    await ProvisionDemoStoreAsync(scope.ServiceProvider, app.Environment.ContentRootPath);
                    break;
                case "generate-er":
                    await GenerateErAsync(scope.ServiceProvider, app.Environment.ContentRootPath);
                    break;
                case "crawl-plan":
                    // Tarama betiği için plan: `-- crawl-plan <dosya.json>`
                    var outPath = args.SkipWhile(a => a != "crawl-plan").Skip(1).FirstOrDefault()
                        ?? throw new InvalidOperationException("Kullanım: crawl-plan <dosya.json>");
                    var targets = await CrawlPlan.BuildAsync(scope.ServiceProvider.GetRequiredService<KuryeOps.Web.Data.KuryeOpsDbContext>(),
                        scope.ServiceProvider.GetRequiredService<KuryeOps.Web.Services.Admin.AdminRegistry>(), merchantId: 1);
                    await File.WriteAllTextAsync(outPath, CrawlPlan.ToJson(targets));
                    Console.WriteLine($"Tarama planı yazıldı: {outPath} ({targets.Count} adres).");
                    break;
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException)
        {
            Console.Error.WriteLine("Hata: " + ex.Message);
            Environment.ExitCode = 1;
        }
        return true;
    }

    private static async Task ProvisionDemoStoreAsync(IServiceProvider sp, string contentRoot)
    {
        var csproj = Path.GetFullPath(Path.Combine(contentRoot, "..", "KuryeOps.DemoStore", "KuryeOps.DemoStore.csproj"));
        if (!File.Exists(csproj)) throw new InvalidOperationException($"DemoStore projesi bulunamadı: {csproj}");
        var secretsId = UserSecretsIdRegex().Match(await File.ReadAllTextAsync(csproj)).Groups[1].Value;
        if (string.IsNullOrEmpty(secretsId)) throw new InvalidOperationException("DemoStore projesinde UserSecretsId yok.");

        var config = sp.GetRequiredService<IConfiguration>();
        var merchant = config["SeedDemo:StoreMerchantName"] ?? "Moda Kitabevi";
        var credentials = await sp.GetRequiredService<DemoStoreProvisioner>().ProvisionAsync(merchant, DemoStoreProvisioner.DefaultWebhookUrl);

        var path = UserSecretsFile.PathFor(secretsId);
        UserSecretsFile.Merge(path, new Dictionary<string, string>
        {
            ["KuryeOps:BaseUrl"] = config["App:PublicBaseUrl"] ?? "http://localhost:5005/",
            ["KuryeOps:ApiKey"] = credentials.ApiKey,
            ["KuryeOps:WebhookSecret"] = credentials.WebhookSecret
        });

        // Ham anahtar ve sır ekrana yazılmaz; yalnızca DemoStore'un user-secrets dosyasına gider.
        Console.WriteLine($"Demo mağaza bağlandı: {credentials.MerchantName} (mağaza #{credentials.MerchantId}).");
        Console.WriteLine($"  API anahtarı ve webhook sırrı DemoStore user-secrets'ına yazıldı ({secretsId}).");
        Console.WriteLine($"  Webhook adresi: {credentials.WebhookUrl}. Önceki otomatik anahtar varsa iptal edildi.");
        Console.WriteLine("  DemoStore açıksa yeniden başlatın.");
    }

    private static async Task GenerateErAsync(IServiceProvider sp, string contentRoot)
    {
        var db = sp.GetRequiredService<KuryeOps.Web.Data.KuryeOpsDbContext>();
        var path = Path.GetFullPath(Path.Combine(contentRoot, "..", "docs", "ER_DIYAGRAMI.md"));
        await File.WriteAllTextAsync(path, ErDiagram.Generate(db.Model, DateTime.Now));
        var tables = db.Model.GetEntityTypes().Count(e => e.GetViewName() is null);
        Console.WriteLine($"ER diyagramı yazıldı: {path} ({tables} tablo).");
    }

    [GeneratedRegex("<UserSecretsId>([^<]+)</UserSecretsId>")]
    private static partial Regex UserSecretsIdRegex();
}
