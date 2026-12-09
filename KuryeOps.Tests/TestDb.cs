using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Tests;

/// <summary>Testler için bellek içi veritabanı. Her çağrı ayrı (benzersiz adlı) veritabanı açar.</summary>
public static class TestDb
{
    public static KuryeOpsDbContext Create(string? name = null)
    {
        var options = new DbContextOptionsBuilder<KuryeOpsDbContext>()
            .UseInMemoryDatabase(name ?? Guid.NewGuid().ToString("N"))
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
}
