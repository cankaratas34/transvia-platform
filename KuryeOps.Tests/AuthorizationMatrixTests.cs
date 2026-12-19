using System.Reflection;
using System.Text.RegularExpressions;
using KuryeOps.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Tests;

/// <summary>
/// Yetki matrisi: her eylemin yetkisi öznitelikle açıkça yazılı olmalı. Yeni bir korumasız eylem eklenirse bu testler kırılır.
/// Eylem içi ek kontroller (mağaza kapsamı, yönetim menüsü) ayrı testlerde; burada öznitelik düzeyi denetlenir.
/// </summary>
public class AuthorizationMatrixTests
{
    private static readonly IReadOnlyList<RouteEntry> Routes = RouteCatalog.FromAssembly(typeof(RouteCatalog).Assembly);

    /// <summary>Girişsiz açık olmasına izin verilen eylemler: giriş, hata sayfaları, müşteri takip bağlantısı.</summary>
    private static readonly HashSet<string> AnonymousAllowList =
    [
        // Geliştirici belgesi (/docs/api): herkese açık, mağazaya özel veri yok.
        "Account.Login", "Account.AccessDenied", "Home.Index", "Home.Status", "Home.Error",
        "Tracking.Index", "Tracking.Data", "Docs.Api",
        // Transvia açılış sitesi: dil seçimi, takip kutusu, kurumsal teklif formu (CSRF + bal küpü + hız sınırı).
        "Site.Language", "Site.Lookup", "Site.Quote", "Site.Thanks",
        // Ayrı herkese açık sayfalar: hizmetler, hizmet sayfaları, gönderi takibi, paketler, destek (yalnızca metin).
        "SitePages.Services", "SitePages.Service", "SitePages.Tracking", "SitePages.Plans", "SitePages.Support",
        // Teslimatı yeniden planla: telefonun son 4 hanesiyle doğrulama, sipariş başına kilit, IP başına hız sınırı, CSRF.
        "Reschedule.Index", "Reschedule.Find", "Reschedule.Verify", "Reschedule.Form", "Reschedule.Submit",
        // Servis Durumu: yalnızca hizmet durumları ve kamuya açık duyurular.
        "StatusPage.Index", "StatusPage.Json"
    ];

    /// <summary>Rol sınırı olmadan her girişli kullanıcıya açık eylemler.</summary>
    private static readonly HashSet<string> AnyAuthenticatedAllowList =
        ["Account.Logout", "AccountPage.Index", "AccountPage.Membership", "AccountPage.Password"];

    [Fact]
    public void Catalog_Finds_All_Controllers()
    {
        // Katalog boş dönerse diğer testler hiçbir şey denetlemeden geçer.
        Assert.True(Routes.Count > 50, $"Yalnızca {Routes.Count} eylem bulundu.");
        Assert.Contains(Routes, r => r.Key == "POST /api/v1/orders");
        Assert.Contains(Routes, r => r.Key == "GET /t/{token}");
    }

    [Fact]
    public void Anonymous_allow_list_has_no_stale_entries()
    {
        // B8: izin listesi yalnızca gerçekten açık olan eylemleri içerir; kaldırılan ya da korunan eylem listede kalmaz.
        var anonymous = Routes.Where(r => r.Anonymous).Select(r => $"{r.Controller}.{r.Action}").ToHashSet();
        var stale = AnonymousAllowList.Where(n => !anonymous.Contains(n)).ToList();
        Assert.True(stale.Count == 0, "Listede olup açık olmayan: " + string.Join(", ", stale));
    }

    [Fact]
    public void All_Controller_Actions_Have_Explicit_Authorization()
    {
        var problems = new List<string>();
        foreach (var r in Routes)
        {
            var name = $"{r.Controller}.{r.Action}";
            if (r.Anonymous)
            {
                if (!AnonymousAllowList.Contains(name)) problems.Add($"{r.Key} ({name}) izin listesinde olmadan [AllowAnonymous]");
            }
            else if (!r.HasAuthorizeAttribute)
                problems.Add($"{r.Key} ({name}) yetki özniteliği yok");
            else if (!r.ApiKey && r.Roles is null && !AnyAuthenticatedAllowList.Contains(name))
                problems.Add($"{r.Key} ({name}) rol belirtmeden [Authorize]");
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void All_Post_Actions_Have_Antiforgery_Except_Api()
    {
        var problems = new List<string>();
        foreach (var r in Routes.Where(r => r.Method is "POST" or "PUT" or "PATCH" or "DELETE"))
        {
            if (!r.IsApi)
            {
                if (!r.ValidatesAntiforgery) problems.Add($"{r.Key} ({r.Controller}.{r.Action}) [ValidateAntiForgeryToken] yok");
                continue;
            }
            // API: ya anahtarla kimlik (çerez yok, CSRF uygulanamaz) ya da yalnızca JSON kabul eder
            // (tarayıcı formu application/json gönderemez; başka kökenden JSON için CORS ön kontrolü gerekir).
            if (r.ApiKey) continue;
            var method = Type.GetType($"KuryeOps.Web.Controllers.{r.Controller}Controller, KuryeOps.Web")?
                .GetMethod(r.Action);
            var consumes = method?.GetCustomAttribute<ConsumesAttribute>() ?? method?.DeclaringType?.GetCustomAttribute<ConsumesAttribute>();
            if (consumes is null || consumes.ContentTypes.Any(t => !t.StartsWith("application/json")))
                problems.Add($"{r.Key} çerezle çalışan API; yalnızca [Consumes(\"application/json\")] olmalı");
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    /// <summary>Bağımsız incelemede belgede eksik bulunan uçlar matriste yer almalı (satırların doğruluğunu aşağıdaki test sınar).</summary>
    [Theory]
    [InlineData("GET /YenidenPlanlama")]
    [InlineData("POST /YenidenPlanlama/{id:int}/onayla")]
    [InlineData("POST /YenidenPlanlama/{id:int}/reddet")]
    [InlineData("GET /Kargo/araclar")]
    [InlineData("GET /Kargo/araclar/{id:int}")]
    [InlineData("POST /DemoKontrol/seed-yukle")]
    [InlineData("GET /Panel")]
    [InlineData("GET /Yemek")]
    [InlineData("POST /Yemek/{no}/kabul")]
    [InlineData("POST /Yemek/{no}/reddet")]
    [InlineData("POST /Yemek/{no}/kurye-adina")]
    [InlineData("POST /DemoKontrol/seed-yemek")]
    public void Matrix_lists_reviewed_endpoints(string key)
    {
        Assert.Contains(Routes, r => r.Key == key);
        var doc = File.ReadAllText(Path.Combine(RepoRoot(), "docs", "GUVENLIK.md"));
        Assert.Contains($"| `{key}` |", doc);
    }

    /// <summary>docs/GUVENLIK.md'deki rol × uç nokta tablosu koddaki özniteliklerle birebir aynı olmalı.</summary>
    [Fact]
    public void Role_Endpoint_Matrix_Matches_Documentation()
    {
        var doc = File.ReadAllText(Path.Combine(RepoRoot(), "docs", "GUVENLIK.md"));
        var block = Regex.Match(doc, "<!-- yetki-matrisi -->(.*?)<!-- /yetki-matrisi -->", RegexOptions.Singleline);
        Assert.True(block.Success, "GUVENLIK.md içinde yetki-matrisi bölümü yok.");

        // Sütunlar başlık satırından okunur ("Girişsiz" = anonim); mod rolleri eklendikçe tablo genişler.
        var header = block.Groups[1].Value.Split('\n').Select(l => l.Trim()).First(l => l.StartsWith("| Uç nokta"));
        var roles = header.Trim('|').Split('|').Skip(1).Select(c => c.Trim()).Select(c => c == "Girişsiz" ? "anon" : c).ToArray();
        string[] required = ["anon", "Admin", "Dispatcher", "MerchantStaff", "Courier", "SeaOperator", "AirOperator", "RailOperator", "CargoOperator", "CargoCourier", "RestaurantStaff"];
        Assert.True(required.All(roles.Contains), "Tabloda eksik rol sütunu: " + string.Join(", ", required.Except(roles)));
        var rows = block.Groups[1].Value.Split('\n')
            .Select(l => l.Trim()).Where(l => l.StartsWith("| `")).ToList();
        Assert.True(rows.Count >= 15, $"Tabloda yalnızca {rows.Count} satır var.");

        var mismatches = new List<string>();
        foreach (var row in rows)
        {
            var cells = row.Trim('|').Split('|').Select(c => c.Trim()).ToArray();
            var key = cells[0].Trim('`');
            var route = Routes.FirstOrDefault(r => r.Key == key);
            if (route is null) { mismatches.Add($"{key}: kodda böyle bir eylem yok"); continue; }
            for (var i = 0; i < roles.Length; i++)
            {
                var expected = cells[i + 1] switch { "✓" => true, "✗" => false, "anahtar" => false, var x => throw new InvalidOperationException($"{key}: bilinmeyen hücre '{x}'") };
                if (cells[i + 1] == "anahtar" && !route.ApiKey) mismatches.Add($"{key}: belgede API anahtarı, kodda değil");
                var actual = route.Allows(roles[i] == "anon" ? null : roles[i]);
                if (expected != actual) mismatches.Add($"{key} / {roles[i]}: belge {(expected ? "✓" : "✗")}, kod {(actual ? "✓" : "✗")}");
            }
        }
        Assert.True(mismatches.Count == 0, string.Join("\n", mismatches));
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "KuryeOps.slnx")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Depo kökü bulunamadı.");
    }
}
