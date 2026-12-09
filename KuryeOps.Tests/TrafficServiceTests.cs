using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services;
using Microsoft.Extensions.Caching.Memory;

namespace KuryeOps.Tests;

public class TrafficServiceTests
{
    /// <summary>Bölge 1: 08:00 = 1,4, 09:00 = 2,0, 23:00 = 1,2, 00:00 = 1,0; 12:00 kaydı yok. Bölge 2: hiç kaydı yok, katsayısı 1,5.</summary>
    private static TrafficService Service()
    {
        var db = TestDb.Create();
        db.Zones.AddRange(
            new Zone { ZoneId = 1, ZoneName = "Kadıköy", City = "İstanbul", IsActive = true, TrafficFactor = 1.3m },
            new Zone { ZoneId = 2, ZoneName = "Beşiktaş", City = "İstanbul", IsActive = true, TrafficFactor = 1.5m });
        var hours = new Dictionary<byte, decimal> { [0] = 1.0m, [8] = 1.4m, [9] = 2.0m, [23] = 1.2m };
        foreach (var (h, f) in hours)
            db.TrafficSnapshots.Add(new TrafficSnapshot { ZoneId = 1, HourOfDay = h, TrafficFactor = f });
        db.SaveChanges();
        return new TrafficService(db, new MemoryCache(new MemoryCacheOptions()));
    }

    [Theory]
    [InlineData(8.0, 1.4)]
    [InlineData(8.5, 1.7)]
    [InlineData(8.25, 1.55)]
    [InlineData(9.0, 2.0)]
    public async Task Interpolates_Between_Hours(double hour, double expected) =>
        Assert.Equal((decimal)expected, await Service().GetFactorAsync(1, hour));

    [Theory]
    [InlineData(23.0, 1.2)]
    [InlineData(23.5, 1.1)]
    [InlineData(24.0, 1.0)]
    [InlineData(-0.5, 1.1)]
    public async Task Wraps_Around_Midnight(double hour, double expected) =>
        Assert.Equal((decimal)expected, await Service().GetFactorAsync(1, hour));

    [Fact]
    public async Task Missing_Snapshot_Hour_Uses_Zone_Factor()
    {
        var service = Service();
        Assert.Equal(1.3m, await service.GetFactorAsync(1, 12.0));
        // 09:00 kaydı var (2,0), 10:00 yok → bölge katsayısına (1,3) doğru geçer.
        Assert.Equal(1.65m, await service.GetFactorAsync(1, 9.5));
    }

    [Fact]
    public async Task Zone_Without_Snapshots_Uses_Zone_Factor_And_Unknown_Zone_Is_One()
    {
        var service = Service();
        Assert.Equal(1.5m, await service.GetFactorAsync(2, 17.0));
        Assert.Equal(1m, await service.GetFactorAsync(99, 17.0));
        var all = await service.GetFactorsAsync(12.0);
        Assert.Equal(1.3m, all[1]);
        Assert.Equal(1.5m, all[2]);
    }

    [Fact]
    public void Vehicle_Speed_Changes_Eta()
    {
        var service = Service();
        var motorbike = service.Estimate(10, 30, 1.5m);
        var bicycle = service.Estimate(10, 15, 1.5m);
        Assert.Equal((20, 30), (motorbike.BaseMinutes, motorbike.TotalMinutes));
        Assert.Equal((40, 60), (bicycle.BaseMinutes, bicycle.TotalMinutes));
        Assert.Equal(TrafficService.DefaultSpeedKmh, service.Estimate(10, 0, 1m).SpeedKmh);
    }

    [Fact]
    public void Zero_Distance_Gives_Zero_Eta() =>
        Assert.Equal((0, 0), (Service().Estimate(0, 30, 2m).BaseMinutes, Service().Estimate(0, 30, 2m).TotalMinutes));

    [Fact]
    public void Huge_Distance_Does_Not_Overflow()
    {
        var e = Service().Estimate(1e9, 1, 4m);
        Assert.True(e.BaseMinutes > 0 && e.TotalMinutes >= e.BaseMinutes);
        Assert.True(e.DelayMinutes >= 0);
        var nan = Service().Estimate(double.NaN, 30, 1m);
        Assert.Equal(0, nan.TotalMinutes);
    }

    [Theory]
    [InlineData(1.29, TrafficLevel.Free)]
    [InlineData(1.30, TrafficLevel.Busy)]
    [InlineData(1.70, TrafficLevel.Jammed)]
    public void Level_Thresholds(double factor, TrafficLevel level) => Assert.Equal(level, TrafficService.LevelOf((decimal)factor));
}
