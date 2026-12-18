using System.Security.Claims;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Infrastructure;
using KuryeOps.Web.Services.Demo;
using KuryeOps.Web.Services.Demo.Seed;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Web.Controllers;

/// <summary>Sunum için olay simülatörü. Yalnızca Development'ta ve yalnızca Admin; başka ortamda her uç nokta 404.</summary>
[DevelopmentOnly]
[Authorize(Roles = Roles.Admin)]
[Route("DemoKontrol")]
public sealed class DemoControlController(IIncidentSimulator simulator) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct) => View(await simulator.OverviewAsync(ct));

    [HttpPost("trafik"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Congestion(int zoneId, CancellationToken ct)
    {
        var c = await simulator.StartCongestionAsync(zoneId, ct);
        return c is null
            ? Flash("Bölge bulunamadı.", ok: false)
            : Flash($"Trafik sıkışıklığı başladı: katsayı {c.Multiplier:0.0}× ({c.ExpiresAt:HH:mm}'e kadar). Haritada tahmini süreler uzar, SLA riski artar.");
    }

    [HttpPost("ariza"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Breakdown(int courierId, CancellationToken ct)
    {
        var actor = User.FindFirstValue(ClaimTypes.Email) ?? User.Identity?.Name ?? Roles.Admin;
        var r = await simulator.BreakdownAsync(courierId, $"Demo: {actor}", ct);
        if (r is null) return Flash("Kurye bulunamadı.", ok: false);
        if (r.Moves.Count == 0) return Flash($"{r.CourierName} çevrimdışı. Üzerinde aktif teslimat yoktu.");
        var text = $"{r.CourierName} çevrimdışı. {r.Reassigned} teslimat başka kuryeye geçti"
            + (r.Stranded > 0 ? $", {r.Stranded} sipariş için uygun kurye yok: \"Paketlendi\"ye döndü ve olay açıldı." : ".");
        return Flash(text, ok: r.Stranded == 0);
    }

    [HttpPost("hiz"), ValidateAntiForgeryToken]
    public IActionResult Speed(double factor) =>
        simulator.SetSpeed(factor) ? Flash($"Simülasyon hızı {factor:0}×.") : Flash("Hız 1, 4 ya da 8 olabilir.", ok: false);

    [HttpPost("sifirla"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Reset(CancellationToken ct)
    {
        await simulator.ResetAsync(ct);
        return Flash("Demo sıfırlandı: örnek veri şimdiki saate göre yeniden kuruldu, sıkışıklıklar kaldırıldı.");
    }

    /// <summary>docs/seed/demo-seed.json'u yükler: yalnızca ekler, var olan kayda dokunmaz; ikinci kez basınca satır eklenmez.</summary>
    [HttpPost("seed-yukle"), ValidateAntiForgeryToken]
    public async Task<IActionResult> LoadSeed([FromServices] IDemoSeedLoader loader, [FromServices] IConfiguration config,
        [FromServices] IWebHostEnvironment env, CancellationToken ct)
    {
        var path = DemoSeedFile.DefaultPath(env.ContentRootPath);
        if (!System.IO.File.Exists(path)) return Flash("Seed dosyası bulunamadı: docs/seed/demo-seed.json", ok: false);
        var password = SeedPassword.Resolve(config["Seed:DemoPassword"], SeedPassword.PathFor(env.ContentRootPath));
        var report = await loader.LoadAsync(DemoSeedFile.Load(path), password, ct);
        return Flash(DemoSeedFile.Summary(report));
    }

    private IActionResult Flash(string message, bool ok = true)
    {
        TempData["Flash"] = message;
        TempData["FlashKind"] = ok ? "ok" : "bad";
        return RedirectToAction(nameof(Index));
    }
}
