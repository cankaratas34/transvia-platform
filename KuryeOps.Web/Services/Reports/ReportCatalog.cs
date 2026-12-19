using KuryeOps.Web.Services.Modes;

namespace KuryeOps.Web.Services.Reports;

/// <summary>Sütun türü: biçim (ekran ve CSV) buna göre seçilir. Percent: 0-100 ondalık sayı, başlıkta "(%)".</summary>
public enum ColKind { Text, Int, Number, Percent, Hours, Minutes, Date, DateTime }

public sealed record ColumnDef(string Key, ColKind Kind);

/// <summary>Bir rapor kartı. Metinler panel kaynaklarında: rep.{Code}.title / .what / .how, sütunlar col.{Key}.
/// ChartValue: grafikte çizilen sütun (null = grafik yok, yalnız tablo); grafik etiketi ilk sütundur.</summary>
public sealed record ReportDef(string Code, string Mode, IReadOnlyList<ColumnDef> Columns, int? ChartValue = null);

/// <summary>Özet kartı: sum.{Code}.label / .meaning.</summary>
public sealed record SummaryDef(string Code, ColKind Kind);

/// <summary>
/// Raporların tek tanım tablosu (TUR3 madde 15). Ekrandaki kart, tablo başlıkları, "Nasıl hesaplanır" satırı ve CSV başlığı buradan üretilir.
/// Hesap <see cref="ReportEngine"/>'dedir; satırlar buradaki sütun sırasıyla gelir.
/// </summary>
public static class ReportCatalog
{
    private static ColumnDef C(string key, ColKind kind = ColKind.Text) => new(key, kind);

    public static readonly IReadOnlyDictionary<string, IReadOnlyList<SummaryDef>> Summaries = new Dictionary<string, IReadOnlyList<SummaryDef>>
    {
        [OpsModes.Courier] = [new("k-orders", ColKind.Int), new("k-delivered", ColKind.Int), new("k-sla", ColKind.Percent), new("k-avg", ColKind.Minutes), new("k-problem", ColKind.Int)],
        [OpsModes.Cargo] = [new("g-count", ColKind.Int), new("g-delivered", ColKind.Int), new("g-ontime", ColKind.Percent), new("g-transit", ColKind.Hours), new("g-late", ColKind.Int)],
        [OpsModes.Sea] = [new("d-count", ColKind.Int), new("d-onboard", ColKind.Int), new("d-done", ColKind.Int), new("d-delay", ColKind.Hours), new("d-containers", ColKind.Int)],
        [OpsModes.Air] = [new("h-count", ColKind.Int), new("h-inflight", ColKind.Int), new("h-done", ColKind.Int), new("h-weight", ColKind.Number), new("h-ontime", ColKind.Percent)],
        [OpsModes.Rail] = [new("r-count", ColKind.Int), new("r-moving", ColKind.Int), new("r-done", ColKind.Int), new("r-border", ColKind.Int), new("r-wait", ColKind.Hours)],
    };

    public static readonly IReadOnlyList<ReportDef> Reports =
    [
        new("k1", OpsModes.Courier, [C("day", ColKind.Date), C("orders", ColKind.Int), C("delivered", ColKind.Int), C("cancelled", ColKind.Int), C("problem", ColKind.Int)], 2),
        new("k2", OpsModes.Courier, [C("day", ColKind.Date), C("delivered", ColKind.Int), C("ontime", ColKind.Int), C("compliance", ColKind.Percent)], 3),
        new("k3", OpsModes.Courier, [C("courier"), C("assigned", ColKind.Int), C("delivered", ColKind.Int), C("avgmin", ColKind.Minutes), C("compliance", ColKind.Percent), C("problem", ColKind.Int)], 2),
        new("k4", OpsModes.Courier, [C("district"), C("orders", ColKind.Int), C("avgmin", ColKind.Minutes)], 1),
        new("k5", OpsModes.Courier, [C("orderno"), C("date", ColKind.DateTime), C("courier"), C("reason")]),

        new("g1", OpsModes.Cargo, [C("status"), C("count", ColKind.Int)], 1),
        new("g2", OpsModes.Cargo, [C("originhub"), C("desthub"), C("count", ColKind.Int)], 2),
        new("g3", OpsModes.Cargo, [C("hubpair"), C("avghours", ColKind.Hours), C("maxhours", ColKind.Hours)], 1),
        new("g4", OpsModes.Cargo, [C("trackingno"), C("hubpair"), C("delayhours", ColKind.Hours)]),

        new("d1", OpsModes.Sea, [C("originport"), C("destport"), C("bookings", ColKind.Int)], 2),
        new("d2", OpsModes.Sea, [C("containertype"), C("count", ColKind.Int)], 1),
        new("d3", OpsModes.Sea, [C("stage"), C("measured", ColKind.Int), C("avghours", ColKind.Hours)], 2),
        new("d4", OpsModes.Sea, [C("bookingno"), C("vessel"), C("delayhours", ColKind.Hours)]),

        new("h1", OpsModes.Air, [C("fromairport"), C("toairport"), C("awbs", ColKind.Int)], 2),
        new("h2", OpsModes.Air, [C("day", ColKind.Date), C("kg", ColKind.Number)], 1),
        new("h3", OpsModes.Air, [C("measured", ColKind.Int), C("avghours", ColKind.Hours)]),
        new("h4", OpsModes.Air, [C("awb"), C("flight"), C("delayhours", ColKind.Hours)]),

        new("r1", OpsModes.Rail, [C("originstation"), C("deststation"), C("shipments", ColKind.Int)], 2),
        new("r2", OpsModes.Rail, [C("stop"), C("measured", ColKind.Int), C("avghours", ColKind.Hours)], 2),
        new("r3", OpsModes.Rail, [C("refno"), C("borderat", ColKind.DateTime), C("reconsignat", ColKind.DateTime), C("releasedat", ColKind.DateTime), C("waithours", ColKind.Hours)]),
        new("r4", OpsModes.Rail, [C("refno"), C("train"), C("delayhours", ColKind.Hours)]),
    ];

    /// <summary>Kayıt listesi (aralıktaki tüm kayıtlar), mod başına.</summary>
    public static readonly IReadOnlyDictionary<string, ReportDef> Records = new Dictionary<string, ReportDef>
    {
        [OpsModes.Courier] = new("kayit-kurye", OpsModes.Courier, [C("orderno"), C("date", ColKind.DateTime), C("status"), C("district"), C("courier"), C("promised", ColKind.DateTime), C("deliveredat", ColKind.DateTime)]),
        [OpsModes.Cargo] = new("kayit-kargo", OpsModes.Cargo, [C("trackingno"), C("date", ColKind.DateTime), C("status"), C("originhub"), C("desthub"), C("deliveredat", ColKind.DateTime)]),
        [OpsModes.Sea] = new("kayit-deniz", OpsModes.Sea, [C("bookingno"), C("date", ColKind.DateTime), C("status"), C("originport"), C("destport"), C("vessel"), C("kg", ColKind.Number)]),
        [OpsModes.Air] = new("kayit-hava", OpsModes.Air, [C("awb"), C("date", ColKind.DateTime), C("status"), C("fromairport"), C("toairport"), C("flight"), C("kg", ColKind.Number)]),
        [OpsModes.Rail] = new("kayit-demiryolu", OpsModes.Rail, [C("refno"), C("date", ColKind.DateTime), C("status"), C("originstation"), C("deststation"), C("train"), C("kg", ColKind.Number)]),
    };

    public static IReadOnlyList<ReportDef> ForMode(string mode) => Reports.Where(r => r.Mode == mode).ToList();

    /// <summary>Kod → tanım (kart raporları ve kayıt listeleri).</summary>
    public static ReportDef? Find(string code) =>
        Reports.FirstOrDefault(r => r.Code == code) ?? Records.Values.FirstOrDefault(r => r.Code == code);
}
