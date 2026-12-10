using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Tests.Freight;

public class DemurrageTests
{
    private static readonly DateTime Discharged = new(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Demurrage_zero_within_free_days_then_daily_rate()
    {
        Assert.Equal(0m, DemurrageCalculator.Accrued(Discharged, 7, "Container40HC", Discharged.AddDays(7)));
        Assert.Equal(75m, DemurrageCalculator.Accrued(Discharged, 7, "Container40HC", Discharged.AddDays(8)));
        Assert.Equal(225m, DemurrageCalculator.Accrued(Discharged, 7, "Container40HC", Discharged.AddDays(10).AddHours(5)));
        Assert.Equal(135m, DemurrageCalculator.Accrued(Discharged, 7, "Container20", Discharged.AddDays(10)));
    }

    [Fact]
    public void Non_container_and_future_discharge_accrue_nothing()
    {
        Assert.Equal(0m, DemurrageCalculator.Accrued(Discharged, 0, "Wagon", Discharged.AddDays(30)));
        Assert.Equal(0m, DemurrageCalculator.Accrued(Discharged, 0, "Container20", Discharged.AddDays(-2)));
    }

    [Fact]
    public void Free_days_left_counts_down_and_goes_negative()
    {
        Assert.Equal(7, DemurrageCalculator.FreeDaysLeft(Discharged, 7, Discharged.AddHours(3)));
        Assert.Equal(4, DemurrageCalculator.FreeDaysLeft(Discharged, 7, Discharged.AddDays(3)));
        Assert.Equal(-2, DemurrageCalculator.FreeDaysLeft(Discharged, 7, Discharged.AddDays(9)));
    }
}

public class GeofenceTests
{
    private static Location Loc(string kind, decimal km) => new() { Kind = kind, Code = "X", LocationName = "X", Country = "TR", Lat = 40m, Lon = 30m, GeofenceKm = km };

    // 1° enlem ≈ 111,2 km → 0,1° ≈ 11,1 km
    private static PositionSnapshot At(double lat, double lon) => new() { Lat = (decimal)lat, Lon = (decimal)lon };

    [Fact]
    public void Geofence_port_15km_airport_8km_border_10km()
    {
        Assert.True(GeofenceEvaluator.Inside(At(40.12, 30), Loc("Port", 15)));       // ~13,3 km
        Assert.False(GeofenceEvaluator.Inside(At(40.15, 30), Loc("Port", 15)));      // ~16,7 km
        Assert.True(GeofenceEvaluator.Inside(At(40.07, 30), Loc("Airport", 8)));     // ~7,8 km
        Assert.False(GeofenceEvaluator.Inside(At(40.08, 30), Loc("Airport", 8)));    // ~8,9 km
        Assert.True(GeofenceEvaluator.Inside(At(40.085, 30), Loc("Border", 10)));    // ~9,5 km
        Assert.False(GeofenceEvaluator.Inside(At(40.1, 30), Loc("Border", 10)));     // ~11,1 km
    }

    [Fact]
    public void Out_of_range_coordinates_are_never_inside()
    {
        Assert.False(GeofenceEvaluator.Inside(At(95, 30), Loc("Port", 15)));
        Assert.False(GeofenceEvaluator.Inside(At(40, 200), Loc("Port", 15)));
    }

    [Fact]
    public void Distance_across_antimeridian_is_short()
    {
        Assert.True(Geo.DistanceKm(0, 179.95, 0, -179.95) < 12);
    }
}
