using System.Text.Json;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Services.Admin;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Infrastructure;

/// <summary>Tarama betiği için somut adresler ve rol başına beklenen sonuç.</summary>
public sealed record CrawlTarget(string Path, string Route, IReadOnlyDictionary<string, string> Expect);

/// <summary>
/// Tarama planı (scripts/smoke-crawl.ps1): tüm GET eylemleri <see cref="RouteCatalog"/>'tan çıkar, yol parametrelerine gerçek
/// örnek değerler yazılır. Beklenen sonuç: "200", "200|404" (örnek kayıt olmayabilir), "login" (giriş sayfasına 302),
/// "denied" (erişim reddi sayfasına 302), "401", "403", "403|404".
/// Kullanıcının kayıtları (KO-30419, KO-30757) örnek olarak seçilmez; tarama yalnızca okur (GET).
/// </summary>
public static class CrawlPlan
{
    public static readonly string[] Roles = ["anon", Constants.Roles.Admin, Constants.Roles.Dispatcher, Constants.Roles.MerchantStaff, Constants.Roles.Courier,
        Constants.Roles.SeaOperator, Constants.Roles.AirOperator, Constants.Roles.RailOperator, Constants.Roles.CargoOperator, Constants.Roles.CargoCourier];
    private static readonly string[] UserOrders = ["KO-30419", "KO-30757"];

    public static async Task<IReadOnlyList<CrawlTarget>> BuildAsync(KuryeOpsDbContext db, AdminRegistry registry, int merchantId)
    {
        var order = await db.Orders.AsNoTracking().Where(o => o.MerchantId == merchantId && !UserOrders.Contains(o.OrderNo))
            .OrderBy(o => o.OrderId).Select(o => new { o.OrderId, o.OrderNo, o.TrackingToken }).FirstOrDefaultAsync();
        var deliveryId = await db.Deliveries.AsNoTracking().OrderBy(d => d.DeliveryId).Select(d => (int?)d.DeliveryId).FirstOrDefaultAsync() ?? 1;
        var courierDelivery = await db.Deliveries.AsNoTracking().Where(d => d.Courier != null && d.Courier.UserId != null)
            .OrderByDescending(d => d.DeliveryId).Select(d => (int?)d.DeliveryId).FirstOrDefaultAsync() ?? deliveryId;
        var documentId = await db.CourierDocuments.AsNoTracking().OrderBy(d => d.CourierDocumentId).Select(d => (int?)d.CourierDocumentId).FirstOrDefaultAsync() ?? 1;

        // Yük ekranları: mağazanın kendi deniz sevkiyatı (yoksa herhangi biri; mağaza için 404 beklenir).
        var shipment = await db.Shipments.AsNoTracking().Where(s => s.Mode == "sea" && s.Status != "Cancelled")
            .OrderBy(s => s.MerchantId == merchantId ? 0 : 1).ThenBy(s => s.ShipmentId)
            .Select(s => new { s.ReferenceNo, s.TrackingToken }).FirstOrDefaultAsync();

        var port = await db.Locations.AsNoTracking().Where(l => l.Kind == "Port").OrderBy(l => l.LocationId).Select(l => l.Code).FirstOrDefaultAsync() ?? "YOK";
        var airport = await db.Locations.AsNoTracking().Where(l => l.Kind == "Airport").OrderBy(l => l.LocationId).Select(l => l.Code).FirstOrDefaultAsync() ?? "YOK";

        var targets = new List<CrawlTarget>();
        foreach (var e in RouteCatalog.FromAssembly(typeof(CrawlPlan).Assembly).Where(e => e.Method == "GET"))
        {
            if (e.Controller == "Admin" && e.Template.Contains("{key}"))
            {
                foreach (var r in registry.All)
                {
                    var path = e.Template.Replace("{key}", r.Key).Replace("{id}", "1");
                    targets.Add(new(path, e.Key, Expect(e, role => AdminExpect(registry, r, e, role), true)));
                }
                continue;
            }
            if (e.Template.Contains("csv/{key}"))
            {
                foreach (var key in new[] { "gunluk", "kuryeler", "bolgeler", "nedenler", "magazalar", "saatlik", "hizmet" })
                    targets.Add(new(e.Template.Replace("{key}", key), e.Key, Expect(e, null, true)));
                continue;
            }

            if (e.Controller == "Admin" && e.Template == "Yonetim")
            {
                // Menüsü boş rol (kurye) eylem içinde 403 alır.
                targets.Add(new(e.Template, e.Key, Expect(e, role =>
                    registry.MenuFor(new AdminScope("crawl", role == Constants.Roles.Admin, role == Constants.Roles.Dispatcher,
                        role == Constants.Roles.MerchantStaff ? 1 : null)).Count == 0 ? "403" : "200", false)));
                continue;
            }

            var p = e.Template
                .Replace("{mode}", "sea")
                .Replace("{lang}", "tr")
                .Replace("{code}", e.Template.Contains("havalimani") ? airport : port)
                .Replace("{reference}", Uri.EscapeDataString(shipment?.ReferenceNo ?? "YOK"))
                .Replace("{trackId}", "sim:air:1")
                .Replace("{token}", order?.TrackingToken ?? "yok")
                .Replace("{orderNo}", order?.OrderNo ?? "KO-0")
                .Replace("{id:int}", (e.Controller switch { "Courier" => courierDelivery, "Documents" => documentId, _ => deliveryId }).ToString())
                .Replace("{id}", (e.Controller == "Orders" ? order?.OrderId ?? 1 : 1).ToString());
            // Kurye belgesi yalnızca operasyon (Admin/Dispatcher) için; diğer girişliler eylem içinde 403.
            Func<string, string?>? inner = e.Controller switch
            {
                "Documents" => role => role is Constants.Roles.Admin or Constants.Roles.Dispatcher ? "200|404" : "403",
                // Mağaza personeli: paketinde olmayan mod 403 (yükseltme ekranı); başka firmanın sevkiyatı 404.
                // Mod işletmecisi: {mode} = sea olduğundan başka modun işletmecisi eylem içinde 403 alır.
                "Freight" => role => role == Constants.Roles.MerchantStaff ? "200|403|404"
                    : role is Constants.Roles.AirOperator or Constants.Roles.RailOperator && e.Template.Contains("{mode}") ? "403"
                    : e.Template.Contains("{reference}") || e.Template.Contains("{trackId}") ? "200|404" : "200",
                _ => null
            };
            targets.Add(new(p, e.Key, Expect(e, inner, p != e.Template)));
        }
        return targets;
    }

    private static string? AdminExpect(AdminRegistry registry, IAdminResource resource, RouteEntry e, string role)
    {
        var scope = new AdminScope("crawl", role == Constants.Roles.Admin, role == Constants.Roles.Dispatcher, role == Constants.Roles.MerchantStaff ? 1 : null);
        var visible = registry.MenuFor(scope).SelectMany(g => g).Any(r => r.Key == resource.Key);
        if (!visible) return "403|404";
        return e.Template.EndsWith("{key}") ? "200" : "200|404";
    }

    private static IReadOnlyDictionary<string, string> Expect(RouteEntry e, Func<string, string?>? inner, bool hasParams) =>
        Roles.ToDictionary(r => r, r =>
        {
            var role = r == "anon" ? null : r;
            if (e.Template.Equals("Account/AccessDenied", StringComparison.OrdinalIgnoreCase)) return "403";
            if (e.ApiKey) return "401";
            if (e.Anonymous) return e.Template.StartsWith("t/") ? "200" : "200|302|login";
            if (role is null) return e.IsApi ? "401" : "login";
            if (!e.Allows(role)) return e.IsApi ? "403" : "denied";
            return inner?.Invoke(role) ?? (hasParams ? "200|404" : "200");
        });

    public static string ToJson(IReadOnlyList<CrawlTarget> targets) =>
        JsonSerializer.Serialize(targets, new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
}
