namespace KuryeOps.Web.Services.Reports;

/// <summary>Rapor tarih aralığı (iki uç dahil). Ters verilirse çevrilir, en fazla 92 gün; boşsa son 7 gün.</summary>
public sealed record ReportRange(DateOnly From, DateOnly To)
{
    public const int MaxDays = ReportRules.MaxDays;
    public const int DefaultDays = 7;

    public int Days => To.DayNumber - From.DayNumber + 1;

    public static ReportRange Create(DateOnly? from, DateOnly? to, DateOnly today)
    {
        var end = to ?? today;
        var start = from ?? end.AddDays(-(DefaultDays - 1));
        if (start > end) (start, end) = (end, start);
        if (end.DayNumber - start.DayNumber + 1 > MaxDays) start = end.AddDays(-(MaxDays - 1));
        return new ReportRange(start, end);
    }
}

public sealed record ReportSummary(int Orders, int Delivered, int Problem, double? OnTimePercent, double? AvgDeliveryMinutes);

/// <summary>Gün bazında: o gün oluşturulan siparişler ve bugünkü sonuçları (kohort).</summary>
public sealed record DailyRow(DateOnly Date, int Created, int Delivered, int Failed, double? OnTimePercent);

public sealed record CourierRow(string Name, int Delivered, int Failed, double? AvgMinutes, double? OnTimePercent);

public sealed record CountRow(string Label, int Count);

public sealed record MerchantRow(string Name, int Orders, decimal Revenue);

public sealed record ReportBundle(
    ReportRange Range,
    ReportSummary Summary,
    IReadOnlyList<DailyRow> Daily,
    IReadOnlyList<CourierRow> Couriers,
    IReadOnlyList<CountRow> Zones,
    IReadOnlyList<CountRow> Reasons,
    IReadOnlyList<MerchantRow> Merchants,
    /// <summary>[gün 0=Pazartesi..6][saat 0..23] oluşturulan sipariş sayısı.</summary>
    int[][] Heatmap,
    IReadOnlyList<CountRow> ServiceLevels);

/// <summary>Bir grafiğin tablo görünümü ve CSV'si.</summary>
public sealed record ReportTable(string Key, string Title, IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<object?>> Rows);
