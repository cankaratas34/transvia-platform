using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Services.Freight;
using KuryeOps.Web.Services.Reports;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Food;

public static class FoodTabs
{
    public const string Incoming = "gelen";
    public const string Active = "hazir";
    public const string History = "gecmis";
    public static string Normalize(string? t) => t is Active or History ? t : Incoming;
}

public sealed record FoodRestaurantOption(string Code, string Name, string Side, int PrepMinutes);

public sealed record FoodIncomingRow(string TrackingNo, string RestaurantName, string CustomerName, string District, string Neighborhood,
    string Items, decimal Total, DateTime CreatedAt, int ElapsedMinutes, int DefaultPrep, string? Phone = null);

public sealed record FoodActiveRow(string TrackingNo, string RestaurantName, string Status, string District, string? CourierName,
    double? CourierKm, bool Searching, DateTime? PromisedAt, bool Late, int? PrepMinutes, DateTime? AcceptedAt, int? EtaMinutes = null,
    string? Phone = null);

public sealed record FoodHistoryRow(string TrackingNo, DateTime CreatedAt, string RestaurantName, string District, string CustomerName,
    string Status, DateTime? DeliveredAt, decimal Total, bool Late, string? CancelReason);

public sealed record FoodBoard(string Tab, bool CanChooseRestaurant, IReadOnlyList<FoodRestaurantOption> Restaurants, string? Selected,
    IReadOnlyList<FoodIncomingRow> Incoming, IReadOnlyList<FoodActiveRow> Active, IReadOnlyList<FoodHistoryRow> History,
    int IncomingCount, int ActiveCount, ReportRange Range, string? RangeErrorKey, DateTime NowLocal);

/// <summary>
/// /Yemek ekranının verisi. Kapsam sunucuda uygulanır (<see cref="FoodScope"/>): restoran personeli yalnızca kendi restoranını,
/// firma kullanıcısı firmasının restoranlarını, Admin hepsini görür. Restoran seçimi kapsamın içinde daraltır, genişletmez.
/// </summary>
public sealed class FoodBoardService(KuryeOpsDbContext db, TimeProvider clock, FoodLiveService? live = null)
{
    public const int HistoryLimit = 500;

    public static readonly ReportDef HistoryReport = new("yemek-gecmis", Home.PanelHomeService.FoodMode,
    [
        new("trackingno", ColKind.Text), new("date", ColKind.DateTime), new("restaurant", ColKind.Text), new("district", ColKind.Text),
        new("customer", ColKind.Text), new("status", ColKind.Text), new("deliveredat", ColKind.DateTime), new("total", ColKind.Number),
        new("late", ColKind.Text)
    ]);

    public async Task<IReadOnlyList<FoodRestaurantOption>> RestaurantsAsync(FoodScope scope, CancellationToken ct) =>
        (await scope.Restaurants(db).AsNoTracking().OrderBy(r => r.Code)
            .Select(r => new FoodRestaurantOption(r.Code, r.RestaurantName, r.Side, r.PrepMinutes)).ToListAsync(ct))
            .Select(r => r with { PrepMinutes = FoodPrep.Round(r.PrepMinutes) }).ToList();

    private IQueryable<Models.Entities.FoodOrder> Orders(FoodScope scope, string? code)
    {
        var allowed = scope.Restaurants(db).Where(r => code == null || r.Code == code).Select(r => r.RestaurantId);
        return db.FoodOrders.AsNoTracking().Where(f => allowed.Contains(f.RestaurantId));
    }

    public async Task<FoodBoard> BuildAsync(FoodScope scope, string? tab, string? restaurant, string? from, string? to, CancellationToken ct)
    {
        tab = FoodTabs.Normalize(tab);
        var restaurants = await RestaurantsAsync(scope, ct);
        var selected = restaurants.Any(r => r.Code == restaurant) ? restaurant : null;
        var now = TrTime.Now(clock);
        var orders = Orders(scope, selected);
        var range = ReportRules.Parse(from, to, ReportRules.TodayIstanbul(clock));

        var incomingCount = await orders.CountAsync(f => f.Status == FoodStatuses.Received, ct);
        var activeStatuses = FoodStatuses.Open.Where(s => s != FoodStatuses.Received).ToArray();
        var activeCount = await orders.CountAsync(f => activeStatuses.Contains(f.Status), ct);

        IReadOnlyList<FoodIncomingRow> incoming = [];
        IReadOnlyList<FoodActiveRow> active = [];
        IReadOnlyList<FoodHistoryRow> history = [];
        if (tab == FoodTabs.Incoming)
        {
            var rows = await orders.Where(f => f.Status == FoodStatuses.Received).OrderBy(f => f.CreatedAt)
                .Select(f => new
                {
                    f.TrackingNo, f.Restaurant.RestaurantName, f.FoodCustomer.FullName, District = f.FoodNeighborhood.FoodDistrict.DistrictName,
                    Hood = f.FoodNeighborhood.NeighborhoodName, f.TotalAmount, f.CreatedAt, f.Restaurant.PrepMinutes, f.FoodCustomer.Phone,
                    Items = f.FoodOrderItems.OrderBy(i => i.FoodOrderItemId).Select(i => new { i.Quantity, i.ItemName }).ToList()
                }).ToListAsync(ct);
            incoming = rows.Select(r => new FoodIncomingRow(r.TrackingNo, r.RestaurantName, r.FullName, r.District, r.Hood,
                string.Join(", ", r.Items.Select(i => $"{i.Quantity}× {i.ItemName}")), r.TotalAmount, r.CreatedAt,
                Math.Max(0, (int)(now - r.CreatedAt).TotalMinutes), FoodPrep.Round(r.PrepMinutes), PhoneFormat.Display(r.Phone))).ToList();
        }
        else if (tab == FoodTabs.Active)
        {
            var rows = await orders.Where(f => activeStatuses.Contains(f.Status)).OrderBy(f => f.AcceptedAt ?? f.CreatedAt)
                .Select(f => new
                {
                    f.FoodOrderId, f.TrackingNo, f.Restaurant.RestaurantName, f.Status, District = f.FoodNeighborhood.FoodDistrict.DistrictName,
                    f.FoodCourierId, Courier = f.FoodCourier != null ? f.FoodCourier.Courier.FullName : null, f.PromisedAt, f.PrepMinutes, f.AcceptedAt,
                    RLat = f.Restaurant.Lat, RLng = f.Restaurant.Lng, f.FoodCustomer.Phone
                }).ToListAsync(ct);
            // Kuryenin kapıya kalan yolu ve süresi: takip sayfası ve kurye ekranıyla aynı hesap (FoodLiveService).
            var states = await (live ?? new FoodLiveService(db, clock)).ForFoodOrdersAsync(rows.Select(r => r.FoodOrderId).ToList(), ct);
            active = rows.Select(r =>
            {
                var st = states.GetValueOrDefault(r.FoodOrderId);
                double? km = r.FoodCourierId is not null && st?.RemainingKm is { } rk ? Math.Round(rk, 1) : null;
                return new FoodActiveRow(r.TrackingNo, r.RestaurantName, r.Status, r.District, r.Courier, km,
                    r.Status == FoodStatuses.Preparing && r.FoodCourierId is null, r.PromisedAt, r.PromisedAt < now, r.PrepMinutes, r.AcceptedAt,
                    st?.EtaMinutes, PhoneFormat.Display(r.Phone));
            }).ToList();
        }
        else
        {
            history = await HistoryAsync(scope, selected, range.Range, ct);
        }
        return new FoodBoard(tab, scope.All || scope.RestaurantId is null, restaurants, selected, incoming, active, history,
            incomingCount, activeCount, range.Range, range.ErrorKey, now);
    }

    /// <summary>Geçmiş: aralıkta oluşturulmuş, kapanmış siparişler (Teslim edildi / İptal edildi), en yenisi önce.</summary>
    public async Task<IReadOnlyList<FoodHistoryRow>> HistoryAsync(FoodScope scope, string? restaurant, ReportRange range, CancellationToken ct, int limit = HistoryLimit)
    {
        var start = range.From.ToDateTime(TimeOnly.MinValue);
        var end = range.To.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var rows = await Orders(scope, restaurant)
            .Where(f => (f.Status == FoodStatuses.Delivered || f.Status == FoodStatuses.Cancelled) && f.CreatedAt >= start && f.CreatedAt < end)
            .OrderByDescending(f => f.CreatedAt).Take(limit)
            .Select(f => new FoodHistoryRow(f.TrackingNo, f.CreatedAt, f.Restaurant.RestaurantName, f.FoodNeighborhood.FoodDistrict.DistrictName,
                f.FoodCustomer.FullName, f.Status, f.DeliveredAt, f.TotalAmount, f.DeliveredAt != null && f.PromisedAt != null && f.DeliveredAt > f.PromisedAt,
                f.CancelReason))
            .ToListAsync(ct);
        return rows;
    }

    /// <summary>CSV için rapor biçimi (ReportCsvWriter). Durum ve gecikme istek dilinde.</summary>
    public static ReportResult ToReport(IReadOnlyList<FoodHistoryRow> rows, Site.PanelStrings tx) =>
        new(HistoryReport, rows.Select(r => new object?[]
        {
            r.TrackingNo, r.CreatedAt, r.RestaurantName, r.District, r.CustomerName, tx[FoodStatuses.LabelKey(r.Status)], r.DeliveredAt, r.Total,
            r.Late ? tx["food.late_yes"] : tx["food.late_no"]
        }).ToList());
}
