using KuryeOps.Web.Constants;
using KuryeOps.Web.Infrastructure;
using KuryeOps.Web.Services.Demo.Seed;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Web.Controllers;

/// <summary>
/// Demo verisini yükle (docs/seed/demo-seed.json): yalnızca ekler, var olan kayda dokunmaz; ikinci kez basınca satır eklenmez.
/// Development'ta Demo kontrol ekranında; canlıda yalnızca Demo:EnableSeedButton=true iken /DemoVerisi'nde. Her durumda yalnızca Admin.
/// </summary>
[DemoSeedEnabled]
[Authorize(Roles = Roles.Admin)]
public sealed class DemoSeedController : Controller
{
    [HttpGet("/DemoVerisi")]
    public IActionResult Index() => View();

    [HttpPost("/DemoKontrol/seed-yukle"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Load([FromServices] IDemoSeedLoader loader, [FromServices] IConfiguration config,
        [FromServices] IWebHostEnvironment env, CancellationToken ct)
    {
        var path = DemoSeedFile.DefaultPath(env.ContentRootPath);
        if (!System.IO.File.Exists(path)) return Back("Seed dosyası bulunamadı: docs/seed/demo-seed.json", ok: false, env);
        var password = SeedPassword.Resolve(config["Seed:DemoPassword"], SeedPassword.PathFor(env.ContentRootPath));
        var report = await loader.LoadAsync(DemoSeedFile.Load(path), password, ct);
        return Back(DemoSeedFile.Summary(report), ok: true, env);
    }

    /// <summary>Yemek kuryesi seed'i (docs/seed/yemek-seed.json): aynı kural, yalnızca ekler.</summary>
    [HttpPost("/DemoKontrol/seed-yemek"), ValidateAntiForgeryToken]
    public async Task<IActionResult> LoadFood([FromServices] KuryeOps.Web.Services.Food.FoodSeedLoader loader, [FromServices] IConfiguration config,
        [FromServices] IWebHostEnvironment env, CancellationToken ct)
    {
        var path = KuryeOps.Web.Services.Food.FoodSeed.DefaultPath(env.ContentRootPath);
        if (!System.IO.File.Exists(path)) return Back("Seed dosyası bulunamadı: docs/seed/yemek-seed.json", ok: false, env);
        var password = SeedPassword.Resolve(config["Seed:DemoPassword"], SeedPassword.PathFor(env.ContentRootPath));
        var report = await loader.LoadAsync(KuryeOps.Web.Services.Food.FoodSeed.Load(path), password, ct);
        return Back($"Yemek verisi: {report.Inserted.Values.Sum()} satır eklendi.", ok: true, env);
    }

    /// <summary>Development'ta Demo kontrol ekranına, canlıda /DemoVerisi'ne döner.</summary>
    private IActionResult Back(string message, bool ok, IWebHostEnvironment env)
    {
        TempData["Flash"] = message;
        TempData["FlashKind"] = ok ? "ok" : "bad";
        return Redirect(env.IsDevelopment() ? "/DemoKontrol" : "/DemoVerisi");
    }
}
