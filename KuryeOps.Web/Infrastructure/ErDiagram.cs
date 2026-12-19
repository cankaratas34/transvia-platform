using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace KuryeOps.Web.Infrastructure;

/// <summary>
/// EF modelinden (tablolar, anahtarlar, yabancı anahtarlar) Mermaid erDiagram üretir: önce konu gruplarına
/// göre küçük diyagramlar, en sonda tüm tablolar. `dotnet run --project KuryeOps.Web -- generate-er` ile yazılır.
/// </summary>
public static class ErDiagram
{
    public static readonly (string Title, string[] Tables)[] Groups =
    [
        ("Sipariş ve teslimat", ["Orders", "OrderItems", "OrderStatuses", "OrderStatusTransitions", "Deliveries", "DeliveryEvents", "FailureReasons",
            "SlaPolicies", "Customers", "CustomerAddresses", "ReturnRequests", "Ratings", "Incidents", "IncidentTypes", "Compensations", "Notifications"]),
        ("Filo", ["VehicleTypes", "Vehicles", "Couriers", "CourierZones", "Shifts", "CourierShifts", "VehicleMaintenance", "FuelLogs", "CourierDocuments", "Hubs"]),
        ("Katalog ve ticari", ["Merchants", "Products", "ProductCategories", "Carts", "CartItems", "PackageTypes", "PaymentMethods", "Payments", "Invoices",
            "PricingRules", "Coupons", "SectorProfiles"]),
        ("Paket ve abonelik", ["Plans", "Subscriptions", "MerchantAddOns", "UsageCounters"]),
        ("Konum ve trafik", ["Zones", "CourierLocations", "RoutePlans", "RouteStops", "TrafficSnapshots"]),
        ("Entegrasyon ve denetim", ["ApiKeys", "WebhookEndpoints", "WebhookDeliveries", "AuditLogs"]),
        ("Yük taşımacılığı (deniz, hava, demiryolu)", ["Shipments", "ShipmentLegs", "ShipmentEquipment", "ShipmentDocuments", "ShipmentMilestones",
            "MilestoneTemplates", "ShipmentCharges", "Locations", "Carriers", "TransportUnits", "PositionSnapshots"]),
        ("Kargo ve dağıtım", ["CargoHubs", "DistributionZones", "DistributionZoneAreas", "CargoCourierZones", "CargoShipments", "CargoEvents", "MerchantCargoHubs", "CargoVehicles"]),
        ("Yemek kuryesi", ["FoodDistricts", "FoodNeighborhoods", "Restaurants", "MenuItems", "FoodCustomers", "FoodCouriers", "FoodOrders", "FoodOrderItems"]),
        ("Teslimat yeniden planlama", ["DeliveryRescheduleRequests"]),
        ("Açılış sitesi ve servis durumu", ["QuoteRequests", "ServiceHealthSamples", "ServiceIncidents"])
    ];

    public static string? GroupOf(string table) => Groups.FirstOrDefault(g => g.Tables.Contains(table)).Title;

    private static List<IEntityType> Tables(IModel model) =>
        model.GetEntityTypes().Where(e => e.GetViewName() is null && e.GetTableName() is not null).OrderBy(e => e.GetTableName()).ToList();

    public static string Generate(IModel model, DateTime? generatedAt = null)
    {
        var tables = Tables(model);
        var sb = new StringBuilder();
        sb.AppendLine("# ER diyagramı");
        sb.AppendLine();
        sb.AppendLine($"EF Core modelinden otomatik üretildi{(generatedAt is { } at ? $" ({at:dd.MM.yyyy HH:mm})" : "")}: `dotnet run --project KuryeOps.Web -- generate-er`. " +
                      $"{tables.Count} alan tablosu, {tables.Sum(t => t.GetForeignKeys().Count())} yabancı anahtar. Identity tabloları (`auth` şeması) ayrı DbContext'te olduğundan dahil değildir; görünümler (view) gösterilmez.");
        sb.AppendLine();
        sb.AppendLine("Gösterim: `||--o{` bire-çok (zorunlu), `|o--o{` bire-çok (isteğe bağlı yabancı anahtar), `||--o|` bire-bir. Grup diyagramlarında başka gruptan gelen tablolar yalnızca adıyla görünür.");
        sb.AppendLine();

        foreach (var (title, names) in Groups)
        {
            var inGroup = tables.Where(t => names.Contains(t.GetTableName())).ToList();
            if (inGroup.Count == 0) continue;
            sb.AppendLine($"## {title}");
            sb.AppendLine();
            Diagram(sb, inGroup, tables);
        }

        sb.AppendLine("## Tüm tablolar");
        sb.AppendLine();
        Diagram(sb, tables, tables);
        return sb.ToString();
    }

    private static void Diagram(StringBuilder sb, List<IEntityType> shown, List<IEntityType> all)
    {
        var names = shown.Select(t => t.GetTableName()).ToHashSet();
        sb.AppendLine("```mermaid");
        sb.AppendLine("erDiagram");
        foreach (var t in shown)
        {
            sb.AppendLine($"    {t.GetTableName()} {{");
            var pk = t.FindPrimaryKey()?.Properties.ToHashSet() ?? [];
            var fks = t.GetForeignKeys().SelectMany(f => f.Properties).ToHashSet();
            foreach (var p in t.GetProperties())
            {
                var keys = string.Join(", ", new[] { pk.Contains(p) ? "PK" : null, fks.Contains(p) ? "FK" : null }.OfType<string>());
                sb.AppendLine($"        {TypeOf(p)} {p.GetColumnName()}{(keys.Length > 0 ? " " + keys : "")}");
            }
            sb.AppendLine("    }");
        }
        var lines = all.SelectMany(t => t.GetForeignKeys())
            .Where(f => names.Contains(f.DeclaringEntityType.GetTableName()) || names.Contains(f.PrincipalEntityType.GetTableName()))
            .Select(f =>
            {
                var left = f.IsRequired ? "||" : "|o";
                var right = f.IsUnique ? "o|" : "o{";
                return $"    {f.PrincipalEntityType.GetTableName()} {left}--{right} {f.DeclaringEntityType.GetTableName()} : \"{string.Join(", ", f.Properties.Select(p => p.GetColumnName()))}\"";
            })
            .Distinct().OrderBy(l => l, StringComparer.Ordinal);
        foreach (var l in lines) sb.AppendLine(l);
        sb.AppendLine("```");
        sb.AppendLine();
    }

    private static string TypeOf(IProperty p)
    {
        var t = Nullable.GetUnderlyingType(p.ClrType) ?? p.ClrType;
        return t switch
        {
            _ when t == typeof(int) => "int",
            _ when t == typeof(long) => "bigint",
            _ when t == typeof(short) => "smallint",
            _ when t == typeof(byte) => "tinyint",
            _ when t == typeof(string) => "nvarchar",
            _ when t == typeof(decimal) => "decimal",
            _ when t == typeof(double) => "float",
            _ when t == typeof(bool) => "bit",
            _ when t == typeof(DateTime) => "datetime2",
            _ when t == typeof(DateOnly) => "date",
            _ when t == typeof(TimeOnly) => "time",
            _ when t == typeof(Guid) => "uniqueidentifier",
            _ when t == typeof(byte[]) => "varbinary",
            _ => t.Name.ToLowerInvariant()
        };
    }
}
