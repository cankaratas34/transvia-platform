using System.Text.RegularExpressions;
using KuryeOps.Web.Services.Demo;
using Microsoft.EntityFrameworkCore;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Infrastructure;

/// <summary>
/// Yalnızca Development'ta çalışan komut satırı işleri: `dotnet run --project KuryeOps.Web -- &lt;komut&gt;`.
/// Komut çalışırsa uygulama sunucuyu başlatmadan çıkar.
/// </summary>
public static partial class DevCommands
{
    public static readonly string[] Names = ["provision-demo-store", "generate-er", "crawl-plan", "record-feeds", "seed-demo", "seed-yemek", "provision-sicak-sepet", "provision-moda-kitabevi", "vitrin-tazele"];

    /// <summary>Kapsayıcıda ve uzak veritabanında da çalışabilen komutlar (yalnızca ekler ya da kendi anahtarını üretir).</summary>
    private static readonly string[] DeployCommands = ["seed-demo", "seed-yemek", "provision-sicak-sepet", "provision-moda-kitabevi", "vitrin-tazele"];

    /// <summary>Development dışında yalnızca Commands:AllowOutsideDevelopment=true ile (ortam değişkeni Commands__AllowOutsideDevelopment).</summary>
    private static bool Allowed(WebApplication app, string command) =>
        app.Environment.IsDevelopment()
        || (DeployCommands.Contains(command) && app.Configuration.GetValue("Commands:AllowOutsideDevelopment", false));

    public static async Task<bool> TryRunAsync(WebApplication app, string[] args)
    {
        var command = args.FirstOrDefault(a => Names.Contains(a));
        if (command is null) return false;
        if (!Allowed(app, command))
        {
            Console.Error.WriteLine($"'{command}' yalnızca Development ortamında ya da Commands__AllowOutsideDevelopment=true ile çalışır.");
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
                case "record-feeds":
                    // Canlı akıştan kayıt: `-- record-feeds <sea|air|rail> [dakika]` → data/replay/<mod>.json
                    await RecordFeedsAsync(scope.ServiceProvider, app.Environment.ContentRootPath, args.SkipWhile(a => a != "record-feeds").Skip(1).ToArray());
                    break;
                case "seed-demo":
                    // Demo seed: `-- seed-demo [dosya.json]`; yalnızca ekler, ikinci çalıştırmada satır eklenmez.
                    await SeedDemoAsync(scope.ServiceProvider, app.Environment.ContentRootPath, args.SkipWhile(a => a != "seed-demo").Skip(1).FirstOrDefault());
                    break;
                case "seed-yemek":
                    // Yemek kuryesi seed'i: `-- seed-yemek [dosya.json]`; yalnızca ekler.
                    await SeedFoodAsync(scope.ServiceProvider, app.Environment.ContentRootPath, args.SkipWhile(a => a != "seed-yemek").Skip(1).FirstOrDefault());
                    break;
                case "provision-sicak-sepet":
                    await ProvisionFoodSiteAsync(scope.ServiceProvider, app.Environment.ContentRootPath, args.SkipWhile(a => a != "provision-sicak-sepet").Skip(1).ToArray());
                    break;
                case "provision-moda-kitabevi":
                    await ProvisionModaAsync(scope.ServiceProvider, app.Environment.ContentRootPath, args.SkipWhile(a => a != "provision-moda-kitabevi").Skip(1).ToArray());
                    break;
                case "vitrin-tazele":
                    // Yemek vitrininin saatleri "şimdi"ye göre: `-- vitrin-tazele [--tampon dakika]`
                    await RefreshFoodShowcaseAsync(scope.ServiceProvider, app.Environment.ContentRootPath, args.SkipWhile(a => a != "vitrin-tazele").Skip(1).ToArray());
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

    private static async Task SeedFoodAsync(IServiceProvider sp, string contentRoot, string? path)
    {
        path = Path.GetFullPath(path ?? KuryeOps.Web.Services.Food.FoodSeed.DefaultPath(contentRoot));
        if (!File.Exists(path)) throw new InvalidOperationException($"Seed dosyası bulunamadı: {path}");
        var password = KuryeOps.Web.Services.Demo.Seed.SeedPassword.Resolve(sp.GetRequiredService<IConfiguration>()["Seed:DemoPassword"],
            KuryeOps.Web.Services.Demo.Seed.SeedPassword.PathFor(contentRoot));
        var report = await sp.GetRequiredService<KuryeOps.Web.Services.Food.FoodSeedLoader>().LoadAsync(KuryeOps.Web.Services.Food.FoodSeed.Load(path), password);
        // Şifre ekrana yazılmaz.
        Console.WriteLine($"Yemek seed yüklendi: {report.Inserted.Values.Sum()} satır eklendi.");
        foreach (var (table, n) in report.Inserted.Where(x => x.Value > 0)) Console.WriteLine($"  {table}: {n}");
        foreach (var n in report.Notes) Console.WriteLine("  Not: " + n);
        Console.WriteLine("Yemek girişleri: " + string.Join(", ", report.DemoEmails));
        Console.WriteLine("Şifre: Seed:DemoPassword (user-secrets) ya da " + KuryeOps.Web.Services.Demo.Seed.SeedPassword.FileName);
    }

    private static async Task RefreshFoodShowcaseAsync(IServiceProvider sp, string contentRoot, string[] rest)
    {
        var buffer = KuryeOps.Web.Services.Food.FoodSeedLoader.ShowcaseBufferMinutes;
        var i = Array.IndexOf(rest, "--tampon");
        if (i >= 0 && (i + 1 >= rest.Length || !int.TryParse(rest[i + 1], out buffer) || buffer is < 0 or > 600))
            throw new InvalidOperationException("--tampon 0 ile 600 arasında bir dakika olmalı. Örnek: vitrin-tazele --tampon 45");
        var path = KuryeOps.Web.Services.Food.FoodSeed.DefaultPath(contentRoot);
        if (!File.Exists(path)) throw new InvalidOperationException($"Seed dosyası bulunamadı: {path}");
        var rows = await sp.GetRequiredService<KuryeOps.Web.Services.Food.FoodSeedLoader>()
            .RefreshShowcaseAsync(KuryeOps.Web.Services.Food.FoodSeed.Load(path).ShowcaseOrders, buffer);
        if (rows.Count == 0) throw new InvalidOperationException("Vitrin siparişi yok. Önce seed-yemek komutunu çalıştırın.");
        Console.WriteLine($"Yemek vitrini şimdiye göre kuruldu ({rows.Count} sipariş, tampon {buffer} dk).");
        foreach (var r in rows)
            Console.WriteLine($"  {r.TrackingNo}  {r.Status,-16} verildi {r.CreatedAt:HH:mm}  söz {r.PromisedAt:HH:mm}");
        if (KuryeOps.Web.Services.Food.FoodSeedLoader.FreshUntil(rows) is { } until)
            Console.WriteLine($"Gecikmesiz görünme sınırı: {until:HH:mm}");
    }

    /// <summary>
    /// Sıcak Sepet sitesinin user-secrets'ına Transvia adresi, platform API anahtarı ve demo şifresini yazar.
    /// Hiçbiri ekrana yazılmaz; şifre seed-yemek ile aynı kaynaktan (Seed:DemoPassword ya da yerel dosya).
    /// </summary>
    private static async Task ProvisionFoodSiteAsync(IServiceProvider sp, string contentRoot, string[] rest)
    {
        if (DeploySecrets.Wants(rest))
        {
            await ProvisionFoodSiteForDeployAsync(sp, contentRoot, rest);
            return;
        }
        var csproj = Path.GetFullPath(Path.Combine(contentRoot, "..", "KuryeOps.SicakSepet", "KuryeOps.SicakSepet.csproj"));
        if (!File.Exists(csproj)) throw new InvalidOperationException($"Sıcak Sepet projesi bulunamadı: {csproj}");
        var secretsId = UserSecretsIdRegex().Match(await File.ReadAllTextAsync(csproj)).Groups[1].Value;
        if (string.IsNullOrEmpty(secretsId)) throw new InvalidOperationException("Sıcak Sepet projesinde UserSecretsId yok.");

        var config = sp.GetRequiredService<IConfiguration>();
        var (merchantId, apiKey) = await sp.GetRequiredService<KuryeOps.Web.Services.Food.FoodSiteProvisioner>().ProvisionAsync();
        var password = KuryeOps.Web.Services.Demo.Seed.SeedPassword.Resolve(config["Seed:DemoPassword"], KuryeOps.Web.Services.Demo.Seed.SeedPassword.PathFor(contentRoot));
        UserSecretsFile.Merge(UserSecretsFile.PathFor(secretsId), new Dictionary<string, string>
        {
            ["Transvia:BaseUrl"] = (KuryeOps.Web.Services.PublicUrl.Base(config, null) ?? "http://localhost:5005") + "/",
            ["Transvia:ApiKey"] = apiKey,
            ["Seed:DemoPassword"] = password
        });
        Console.WriteLine($"Sıcak Sepet sitesi bağlandı (firma #{merchantId}).");
        Console.WriteLine($"  Transvia adresi, API anahtarı ve demo şifresi sitenin user-secrets'ına yazıldı ({secretsId}).");
        Console.WriteLine("  Siteyi başlatın: dotnet run --project KuryeOps.SicakSepet --launch-profile http (http://localhost:5200)");
    }

    private static async Task SeedDemoAsync(IServiceProvider sp, string contentRoot, string? path)
    {
        path = Path.GetFullPath(path ?? KuryeOps.Web.Services.Demo.Seed.DemoSeedFile.DefaultPath(contentRoot));
        if (!File.Exists(path)) throw new InvalidOperationException($"Seed dosyası bulunamadı: {path}");
        var configured = sp.GetRequiredService<IConfiguration>()["Seed:DemoPassword"];
        var passwordFile = KuryeOps.Web.Services.Demo.Seed.SeedPassword.PathFor(contentRoot);
        var password = KuryeOps.Web.Services.Demo.Seed.SeedPassword.Resolve(configured, passwordFile);
        var report = await sp.GetRequiredService<KuryeOps.Web.Services.Demo.Seed.IDemoSeedLoader>()
            .LoadAsync(KuryeOps.Web.Services.Demo.Seed.DemoSeedFile.Load(path), password);

        // Şifre ekrana yazılmaz; yalnızca nerede olduğu söylenir.
        Console.WriteLine($"Demo seed yüklendi: {report.Inserted.Values.Sum()} satır eklendi.");
        foreach (var (table, n) in report.Inserted.Where(x => x.Value > 0)) Console.WriteLine($"  {table}: {n}");
        foreach (var s in report.Skipped) Console.WriteLine("  Atlandı: " + s);
        foreach (var n in report.Notes) Console.WriteLine("  Not: " + n);
        Console.WriteLine("Demo girişleri: " + string.Join(", ", report.DemoEmails));
        Console.WriteLine(string.IsNullOrWhiteSpace(configured)
            ? $"Şifre {Path.GetFileName(passwordFile)} dosyasında (gitignore'da)."
            : "Şifre: Seed:DemoPassword ayarı (user-secrets).");
    }

    /// <summary>
    /// Sıcak Sepet'i dağıtım için bağlar: ayrı bir API anahtarı üretir, değerleri ekrana yazmaz; yerel, gitignore'lu
    /// deploy/azure-secrets.local.txt dosyasına yazar. Kullanım: provision-sicak-sepet --dagitim [--transvia-url URL] [--cikti DOSYA]
    /// </summary>
    private static async Task ProvisionFoodSiteForDeployAsync(IServiceProvider sp, string contentRoot, string[] rest)
    {
        var config = sp.GetRequiredService<IConfiguration>();
        var (merchantId, apiKey) = await sp.GetRequiredService<KuryeOps.Web.Services.Food.FoodSiteProvisioner>()
            .ProvisionAsync(default, KuryeOps.Web.Services.Food.FoodSiteProvisioner.DeployKeyName);
        var password = KuryeOps.Web.Services.Demo.Seed.SeedPassword.Resolve(config["Seed:DemoPassword"], KuryeOps.Web.Services.Demo.Seed.SeedPassword.PathFor(contentRoot));
        var file = DeploySecrets.Write(contentRoot, rest, new Dictionary<string, string>
        {
            ["SICAKSEPET:Transvia__BaseUrl"] = DeploySecrets.TransviaUrl(config, rest),
            ["SICAKSEPET:Transvia__ApiKey"] = apiKey,
            ["SICAKSEPET:Seed__DemoPassword"] = password
        });
        Console.WriteLine($"Sıcak Sepet dağıtım anahtarı üretildi (firma #{merchantId}). Değerler yerel dosyaya yazıldı: {file}");
    }

    /// <summary>
    /// Moda Kitabevi'ni dağıtım için bağlar: ayrı API anahtarı + webhook sırrı üretir, ekrana yazmaz; deploy/azure-secrets.local.txt'ye yazar.
    /// Yerel user-secrets anahtarına ve deneme1 anahtarına dokunmaz. Kullanım: provision-moda-kitabevi --webhook-url URL [--transvia-url URL] [--cikti DOSYA]
    /// </summary>
    private static async Task ProvisionModaAsync(IServiceProvider sp, string contentRoot, string[] rest)
    {
        var config = sp.GetRequiredService<IConfiguration>();
        var merchant = config["SeedDemo:StoreMerchantName"] ?? "Moda Kitabevi";
        var webhookUrl = DeploySecrets.Option(rest, "--webhook-url") ?? "http://modakitabevi:8080/webhooks/kuryeops";
        var credentials = await sp.GetRequiredService<DemoStoreProvisioner>()
            .ProvisionAsync(merchant, webhookUrl, default, DemoStoreProvisioner.DeployKeyName);
        var file = DeploySecrets.Write(contentRoot, rest, new Dictionary<string, string>
        {
            ["MODA:KuryeOps__BaseUrl"] = DeploySecrets.TransviaUrl(config, rest),
            ["MODA:KuryeOps__ApiKey"] = credentials.ApiKey,
            ["MODA:KuryeOps__WebhookSecret"] = credentials.WebhookSecret
        });
        Console.WriteLine($"Moda Kitabevi dağıtım anahtarı üretildi (mağaza #{credentials.MerchantId}). Webhook adresi: {webhookUrl}");
        Console.WriteLine($"  Değerler yerel dosyaya yazıldı: {file}");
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
            ["KuryeOps:BaseUrl"] = (KuryeOps.Web.Services.PublicUrl.Base(config, null) ?? "http://localhost:5005") + "/",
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
        await File.WriteAllTextAsync(path, ErDiagram.Generate(db.Model, TrTime.Now(TimeProvider.System)));
        var tables = db.Model.GetEntityTypes().Count(e => e.GetViewName() is null);
        Console.WriteLine($"ER diyagramı yazıldı: {path} ({tables} tablo).");
    }

    [GeneratedRegex("<UserSecretsId>([^<]+)</UserSecretsId>")]
    private static partial Regex UserSecretsIdRegex();

    private static async Task RecordFeedsAsync(IServiceProvider sp, string root, string[] rest)
    {
        var mode = rest.FirstOrDefault() ?? throw new InvalidOperationException("Kullanım: record-feeds <sea|air|rail> [dakika]");
        if (!KuryeOps.Web.Services.Freight.TransportModes.IsValid(mode)) throw new InvalidOperationException($"Bilinmeyen mod: {mode}");
        var minutes = rest.Length > 1 && int.TryParse(rest[1], out var m) ? Math.Clamp(m, 1, 60) : 10;
        var feed = sp.GetRequiredService<KuryeOps.Web.Services.Feeds.ILiveFeedFactory>().Create(mode)
            ?? throw new InvalidOperationException($"{mode} için canlı kaynak kurulamadı (anahtar eksik olabilir; docs/KANAL_KURULUMU.md).");
        var options = sp.GetRequiredService<KuryeOps.Web.Services.Feeds.FeedOptions>();
        var path = Path.Combine(root, options.ReplayDirectory, mode + ".json");
        Console.WriteLine($"{feed.Name} akışından {minutes} dakika kayıt alınıyor → {path}");
        var count = await KuryeOps.Web.Services.Feeds.FeedRecorder.RecordAsync(feed, TimeSpan.FromMinutes(minutes), path, CancellationToken.None);
        Console.WriteLine($"{count} konum yazıldı. Kullanmak için: Feeds:{char.ToUpperInvariant(mode[0])}{mode[1..]}=Replay");
    }
}
