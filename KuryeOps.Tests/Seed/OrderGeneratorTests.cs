using KuryeOps.Tests.Freight;
using KuryeOps.Tests.Site;
using KuryeOps.Web.Services.Demo.Seed;

namespace KuryeOps.Tests.Seed;

/// <summary>Faz C: seed dosyası okunur, toplu kurye geçmişi rngSeed ile deterministik üretilir, gelecek tarih yok.</summary>
public class OrderGeneratorTests
{
    public static string SeedPath => Path.GetFullPath(Path.Combine(SiteFiles.Root, "..", "docs", "seed", "demo-seed.json"));
    public static readonly DateOnly Today = new(2026, 12, 18);
    public static readonly UtcFixedTime Clock = new(new DateTime(2026, 12, 18, 9, 0, 0, DateTimeKind.Utc));

    private static DemoSeed Seed => DemoSeedFile.Load(SeedPath);

    [Fact]
    public void Seed_file_loads_all_sections()
    {
        var s = Seed;
        Assert.Equal(7, s.Companies.Count);
        Assert.Equal(10, s.HubsNew.Count);
        Assert.Equal(13, s.Vehicles.Count);
        Assert.Equal(6, s.OrderProfiles.Count);
        Assert.Equal(8, s.ShowcaseOrders.Count);
        Assert.Equal(25, s.CargoShipments.Count);
        Assert.Equal("Lale Çiçekçilik", s.Companies.Single(c => c.Slug == "lale-cicekcilik").Name);
        Assert.Equal(["courier", "cargo", "sea", "air", "rail"], s.Checks.PlanRules["Scale"]);
    }

    [Fact]
    public void Same_seed_same_output()
    {
        var p = Seed.OrderProfiles[0];
        var a = OrderGenerator.Generate(p, Today, Clock);
        var b = OrderGenerator.Generate(p, Today, Clock);
        Assert.Equal(a, b);
        Assert.NotEqual(a, OrderGenerator.Generate(Seed.OrderProfiles[1], Today, Clock));
    }

    [Fact]
    public void No_future_timestamps_and_today_excluded()
    {
        var now = Clock.GetLocalNow().DateTime;
        foreach (var p in Seed.OrderProfiles)
            foreach (var o in OrderGenerator.Generate(p, Today, Clock))
            {
                Assert.True(o.CreatedAt < Today.ToDateTime(TimeOnly.MinValue), o.OrderNo);
                Assert.True((o.DeliveredAt ?? o.CreatedAt) <= now, o.OrderNo);
            }
    }

    [Fact]
    public void Counts_match_profile_per_day_type()
    {
        foreach (var p in Seed.OrderProfiles)
        {
            var orders = OrderGenerator.Generate(p, Today, Clock);
            for (var d = 1; d <= p.HistoryDays; d++)
            {
                var day = Today.AddDays(-d);
                var weekend = day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
                Assert.Equal(weekend ? p.PerWeekend : p.PerWeekday, orders.Count(o => DateOnly.FromDateTime(o.CreatedAt) == day));
            }
            Assert.All(orders, o => Assert.StartsWith(p.Prefix, o.OrderNo));
            Assert.Equal($"KO-{p.StartSeq}", orders[0].OrderNo);
            Assert.Equal(orders.Count, orders.Select(o => o.OrderNo).Distinct().Count());
        }
    }

    [Fact]
    public void Never_generates_protected_orders()
    {
        var all = Seed.OrderProfiles.SelectMany(p => OrderGenerator.Generate(p, Today, Clock)).Select(o => o.OrderNo).ToHashSet();
        Assert.DoesNotContain("KO-30419", all);
        Assert.DoesNotContain("KO-30757", all);
        Assert.Equal(1323, all.Count);
    }

    [Fact]
    public void Outcomes_follow_sla_and_ratings_only_on_delivered()
    {
        var p = Seed.OrderProfiles.Single(x => x.Company == "lezzet-duragi");
        var orders = OrderGenerator.Generate(p, Today, Clock);
        Assert.All(orders.Where(o => o.Outcome == "deliveredOnTime"), o => Assert.True(o.Minutes <= p.SlaMinutes));
        Assert.All(orders.Where(o => o.Outcome == "deliveredLate"), o => Assert.True(o.Minutes > p.SlaMinutes));
        Assert.All(orders.Where(o => !o.Outcome.StartsWith("delivered")), o => Assert.Null(o.Rating));
        Assert.All(orders, o => Assert.InRange(o.Value, p.OrderValueTry[0], p.OrderValueTry[1]));
        Assert.All(orders, o => Assert.Contains(o.Courier, p.CourierPool));
        var onTime = orders.Count(o => o.Outcome == "deliveredOnTime") / (double)orders.Count;
        Assert.InRange(onTime, 0.64, 0.84);   // profil 0,74
    }
}
