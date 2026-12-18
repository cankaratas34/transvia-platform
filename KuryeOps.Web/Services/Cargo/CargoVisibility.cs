using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Cargo;

/// <summary>Kargo aracı satırı (liste ve detay).</summary>
public sealed record CargoVehicleRow(int Id, string PlateNo, string Kind, int CapacityKg, string Status, string StatusLabel,
    string? HubName, string? MerchantName);

/// <summary>
/// Kargo şube ve araç görünürlüğü.
/// Admin ve kargo operatörü hepsini görür. Firma kullanıcısı: sözleşmeli şubeleri (MerchantCargoHubs) ve kendi araçları.
/// Slug'ı olmayan eski firmalar (seed öncesi kayıtlar) eski davranışı korur: tüm şubeler, araç yok.
/// Kargocu: şubeleri harita için görür (sayı göstermeden), araç görmez.
/// </summary>
public static class CargoVisibility
{
    public static async Task<IQueryable<CargoHub>> HubsAsync(KuryeOpsDbContext db, CargoScope scope, CancellationToken ct)
    {
        var hubs = db.CargoHubs.Where(h => h.IsActive);
        if (scope.ActorRole != Roles.MerchantStaff) return hubs;
        var merchantId = scope.MerchantId ?? 0;
        if (await IsLegacyMerchantAsync(db, merchantId, ct)) return hubs;
        return hubs.Where(h => db.MerchantCargoHubs.Any(c => c.MerchantId == merchantId && c.CargoHubId == h.CargoHubId));
    }

    public static IQueryable<CargoVehicle> Vehicles(IQueryable<CargoVehicle> vehicles, CargoScope scope) => scope.ActorRole switch
    {
        Roles.Admin or Roles.CargoOperator => vehicles,
        Roles.MerchantStaff => vehicles.Where(v => v.MerchantId != null && v.MerchantId == scope.MerchantId),
        _ => vehicles.Where(_ => false)
    };

    /// <summary>Firmanın slug'ı yoksa eski kayıttır (Moda, Üsküdar, Şişli); bilinmeyen firma da eski sayılmaz.</summary>
    public static async Task<bool> IsLegacyMerchantAsync(KuryeOpsDbContext db, int merchantId, CancellationToken ct) =>
        await db.Merchants.AsNoTracking().AnyAsync(m => m.MerchantId == merchantId && m.Slug == null, ct);

    public static string StatusLabel(string status) => status switch
    {
        "Available" => "Uygun", "OnRoute" => "Yolda", "Maintenance" => "Bakımda", _ => status
    };
}
