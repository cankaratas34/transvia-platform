using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace KuryeOps.Tests;

/// <summary>Testler için bellek içi veritabanı. Her çağrı ayrı (benzersiz adlı) veritabanı açar.</summary>
public static class TestDb
{
    public static KuryeOpsDbContext Create(string? name = null)
    {
        var options = new DbContextOptionsBuilder<KuryeOpsDbContext>()
            // RowVersion gibi veritabanının ürettiği zorunlu kolonlar bellek içinde üretilmez; null denetimi kapalı.
            .UseInMemoryDatabase(name ?? Guid.NewGuid().ToString("N"), o => o.EnableNullChecks(false))
            // Bellek içi sağlayıcıda işlem (transaction) yoktur; kod SQL Server için açtığı işlemi burada yok sayar.
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new KuryeOpsDbContext(options);
    }

    /// <summary>Gerçek şemadaki sipariş durumları (scripts.sql + scripts_v2_api.sql).</summary>
    public static readonly (string Code, string Name, byte Sort, bool Final)[] Statuses =
    [
        ("Created", "Alındı", 1, false),
        ("Preparing", "Depoda hazırlanıyor", 2, false),
        ("Packed", "Paketlendi", 3, false),
        ("Assigned", "Kuryeye atandı", 4, false),
        ("PickedUp", "Kurye teslim aldı", 5, false),
        ("OnTheWay", "Yolda", 6, false),
        ("Delivered", "Teslim edildi", 7, true),
        ("Failed", "Teslim edilemedi", 8, false),
        ("Cancelled", "İptal", 9, true),
        ("Returned", "İade", 10, true)
    ];

    public static void SeedStatuses(KuryeOpsDbContext db)
    {
        var id = 1;
        foreach (var s in Statuses)
        {
            db.OrderStatuses.Add(new OrderStatus
            {
                OrderStatusId = id++,
                Code = s.Code,
                StatusName = s.Name,
                SortOrder = s.Sort,
                IsFinal = s.Final
            });
        }
        db.SaveChanges();
    }

    /// <summary>scripts_v2_api.sql'deki geçiş şablonunun aynısı.</summary>
    public static readonly (string From, string To, string Role)[] Rules =
    [
        ("Created", "Preparing", "MerchantStaff"), ("Created", "Preparing", "Dispatcher"), ("Created", "Preparing", "Admin"),
        ("Preparing", "Packed", "MerchantStaff"), ("Preparing", "Packed", "Dispatcher"), ("Preparing", "Packed", "Admin"),
        ("Packed", "Assigned", "System"), ("Packed", "Assigned", "Dispatcher"), ("Packed", "Assigned", "Admin"),
        ("Assigned", "PickedUp", "Courier"), ("Assigned", "PickedUp", "Dispatcher"), ("Assigned", "PickedUp", "Admin"),
        ("PickedUp", "OnTheWay", "Courier"), ("PickedUp", "OnTheWay", "Dispatcher"), ("PickedUp", "OnTheWay", "Admin"),
        ("OnTheWay", "Delivered", "Courier"), ("OnTheWay", "Delivered", "Dispatcher"), ("OnTheWay", "Delivered", "Admin"),
        ("OnTheWay", "Failed", "Courier"), ("OnTheWay", "Failed", "Dispatcher"), ("OnTheWay", "Failed", "Admin"),
        ("Failed", "Returned", "Dispatcher"), ("Failed", "Returned", "Admin"),
        ("Created", "Cancelled", "MerchantStaff"), ("Created", "Cancelled", "Dispatcher"), ("Created", "Cancelled", "Admin"),
        ("Preparing", "Cancelled", "MerchantStaff"), ("Preparing", "Cancelled", "Dispatcher"), ("Preparing", "Cancelled", "Admin"),
        ("Packed", "Cancelled", "MerchantStaff"), ("Packed", "Cancelled", "Dispatcher"), ("Packed", "Cancelled", "Admin")
    ];

    public static int StatusId(KuryeOpsDbContext db, string code) => db.OrderStatuses.Single(s => s.Code == code).OrderStatusId;

    /// <summary>Tek mağaza, tek bölge, tek müşteri ve verilen durumda bir sipariş.</summary>
    public static Scenario SeedOrderScenario(KuryeOpsDbContext db, string status = "Created")
    {
        SeedStatuses(db);
        db.SectorProfiles.Add(new SectorProfile
        {
            SectorProfileId = 1, Code = "courier", ProfileName = "Kurye", AccentColor = "#ff7a1a",
            UnitTerm = "Kurye", ItemTerm = "Sipariş", MapLayer = "city", IsActive = true
        });
        db.SaveChanges();

        var id = 1;
        foreach (var r in Rules)
        {
            db.OrderStatusTransitions.Add(new OrderStatusTransition
            {
                OrderStatusTransitionId = id++, SectorProfileId = 1,
                FromStatusId = StatusId(db, r.From), ToStatusId = StatusId(db, r.To), AllowedRole = r.Role
            });
        }

        db.Zones.Add(new Zone { ZoneId = 1, ZoneName = "Kadıköy", City = "İstanbul", CenterLat = 40.9901m, CenterLng = 29.0293m, IsActive = true });
        db.Merchants.Add(new Merchant { MerchantId = 1, MerchantName = "Moda Kitabevi", ZoneId = 1, IsActive = true, SectorProfileId = 1 });
        db.Customers.Add(new Customer { CustomerId = 1, FullName = "Elif Yıldız", Phone = "05330000001", CustomerType = "Individual", CreatedAt = DateTime.Now });
        db.CustomerAddresses.Add(new CustomerAddress { AddressId = 1, CustomerId = 1, ZoneId = 1, Title = "Ev", AddressLine = "Moda Cd. No: 24", Lat = 40.9874m, Lng = 29.0256m, IsDefault = true });
        db.PackageTypes.Add(new PackageType { PackageTypeId = 1, TypeName = "Küçük koli", MaxWeightKg = 5, IsFragile = false });
        db.SlaPolicies.Add(new SlaPolicy { SlaPolicyId = 1, PolicyName = "Ekspres", Code = "express", TargetMinutes = 30, WarnMinutes = 20 });
        db.Orders.Add(new Order
        {
            OrderId = 1, OrderNo = "KO-1", CustomerId = 1, MerchantId = 1, DeliveryAddressId = 1, PackageTypeId = 1,
            SlaPolicyId = 1, OrderStatusId = StatusId(db, status), WeightKg = 1, CreatedAt = DateTime.Now,
            PromisedAt = DateTime.Now.AddMinutes(30), TrackingToken = new string('a', 64), RowVersion = new byte[8]
        });
        db.SaveChanges();
        return new Scenario(OrderId: 1, MerchantId: 1, ZoneId: 1, CustomerId: 1, AddressId: 1);
    }
}

public sealed record Scenario(int OrderId, int MerchantId, int ZoneId, int CustomerId, int AddressId);
