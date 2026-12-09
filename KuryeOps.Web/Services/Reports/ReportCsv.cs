using System.Globalization;
using System.Text;

namespace KuryeOps.Web.Services.Reports;

/// <summary>
/// Türkçe Excel'in açtığı CSV: UTF-8 BOM, ';' ayırıcı, virgüllü ondalık. =, +, -, @ ile başlayan metin hücreleri
/// başına ' eklenerek formül olarak çalışmaz (CSV enjeksiyonu).
/// </summary>
public static class ReportCsv
{
    private static readonly CultureInfo Turkish = new("tr-TR");

    public static byte[] Write(ReportTable table)
    {
        var sb = new StringBuilder();
        sb.Append(string.Join(';', table.Columns.Select(Cell))).Append("\r\n");
        foreach (var row in table.Rows) sb.Append(string.Join(';', row.Select(Value))).Append("\r\n");
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(sb.ToString())];
    }

    private static string Value(object? v) => v switch
    {
        null => "",
        string s => Cell(s),
        DateOnly d => d.ToString("dd.MM.yyyy", Turkish),
        DateTime d => d.ToString("dd.MM.yyyy HH:mm", Turkish),
        IFormattable f => Cell(f.ToString(null, Turkish)),
        _ => Cell(v.ToString() ?? "")
    };

    private static string Cell(string s)
    {
        if (s.Length > 0 && "=+-@\t\r".Contains(s[0]) && !double.TryParse(s, NumberStyles.Any, Turkish, out _)) s = "'" + s;
        return s.IndexOfAny([';', '"', '\r', '\n']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
    }

    /// <summary>Raporun tüm tabloları (grafik altındaki tablo görünümü ve CSV aynı kaynaktan).</summary>
    public static IReadOnlyList<ReportTable> Tables(ReportBundle r) =>
    [
        new("gunluk", "Günlük teslimat trendi", ["Gün", "Oluşturulan", "Teslim edilen", "Sorunlu (edilemedi/iptal/iade)", "Zamanında %"],
            r.Daily.Select(d => (IReadOnlyList<object?>)[d.Date, d.Created, d.Delivered, d.Failed, d.OnTimePercent]).ToList()),
        new("kuryeler", "Kurye performansı", ["Kurye", "Teslim", "Teslim edilemedi", "Ort. süre (dk)", "Zamanında %"],
            r.Couriers.Select(c => (IReadOnlyList<object?>)[c.Name, c.Delivered, c.Failed, c.AvgMinutes, c.OnTimePercent]).ToList()),
        new("bolgeler", "Bölge yoğunluğu", ["Bölge", "Sipariş"], r.Zones.Select(z => (IReadOnlyList<object?>)[z.Label, z.Count]).ToList()),
        new("nedenler", "Olay ve teslim edilememe nedenleri", ["Neden", "Adet"], r.Reasons.Select(z => (IReadOnlyList<object?>)[z.Label, z.Count]).ToList()),
        new("magazalar", "Mağaza bazlı hacim", ["Mağaza", "Sipariş", "Ciro (₺)"], r.Merchants.Select(m => (IReadOnlyList<object?>)[m.Name, m.Orders, m.Revenue]).ToList()),
        new("saatlik", "Saatlik yoğunluk", ["Gün", .. Enumerable.Range(0, 24).Select(h => h.ToString("00"))],
            r.Heatmap.Select((row, i) => (IReadOnlyList<object?>)[Days[i], .. row.Cast<object?>()]).ToList()),
        new("hizmet", "Hizmet düzeyi dağılımı", ["Hizmet düzeyi", "Sipariş"], r.ServiceLevels.Select(z => (IReadOnlyList<object?>)[z.Label, z.Count]).ToList())
    ];

    public static readonly string[] Days = ["Pazartesi", "Salı", "Çarşamba", "Perşembe", "Cuma", "Cumartesi", "Pazar"];
}
