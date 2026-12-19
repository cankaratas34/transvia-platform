using System.Globalization;
using System.Text;
using KuryeOps.Web.Services.Site;

namespace KuryeOps.Web.Services.Reports;

/// <summary>
/// Rapor hücre biçimi: ekrandaki tablo ve CSV aynı yöntemden geçer (TUR3 madde 15).
/// Sayılar istek dilinin kültürüyle (tr: 12,5 / en: 12.5), binlik ayırıcı yok; tarih yyyy-MM-dd, zaman yyyy-MM-dd HH:mm (İstanbul).
/// Boş değer CSV'de boş, ekranda "-".
/// </summary>
public static class ReportFormat
{
    public static string Cell(object? v, ColKind kind, CultureInfo culture) => v switch
    {
        null => "",
        DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        DateTime d => d.ToString(kind == ColKind.Date ? "yyyy-MM-dd" : "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
        int i => i.ToString(CultureInfo.InvariantCulture),
        long l => l.ToString(CultureInfo.InvariantCulture),
        decimal m => m.ToString(kind == ColKind.Int ? "0" : "0.##", culture),
        double x => x.ToString(kind == ColKind.Int ? "0" : "0.#", culture),
        string s => s,
        IFormattable f => f.ToString(null, culture),
        _ => v.ToString() ?? ""
    };

    public static string Screen(object? v, ColKind kind, CultureInfo culture) => v is null ? "-" : Cell(v, kind, culture);

    /// <summary>Sütun başlığı istek dilinde; yüzde sütununda "(%)".</summary>
    public static string Header(PanelStrings tx, ColumnDef col) => tx["col." + col.Key] + (col.Kind == ColKind.Percent ? " (%)" : "");

    /// <summary>transvia-{rapor-kodu}-{baslangic}-{bitis}.csv</summary>
    public static string FileName(string code, ReportRange r, string ext = "csv") =>
        $"transvia-{code}-{r.From:yyyy-MM-dd}-{r.To:yyyy-MM-dd}.{ext}";
}

/// <summary>
/// CSV yazıcı: UTF-8 BOM, ';' ayırıcı, CRLF, RFC 4180 tırnaklama. Metin sütununda =, +, -, @ (ve sekme, satır başı) ile başlayan
/// hücrenin başına ' eklenir: Excel formül olarak çalıştırmaz. Satırlar akış olarak yazılır, en fazla <see cref="MaxRows"/>.
/// </summary>
public static class ReportCsvWriter
{
    public const int MaxRows = 50_000;
    private static readonly UTF8Encoding Utf8Bom = new(encoderShouldEmitUTF8Identifier: true);

    public static async Task WriteAsync(Stream output, ReportResult report, PanelStrings tx, CancellationToken ct)
    {
        await using var w = new StreamWriter(output, Utf8Bom, bufferSize: 16 * 1024, leaveOpen: true) { NewLine = "\r\n" };
        await w.WriteLineAsync(string.Join(';', report.Def.Columns.Select(c => Quote(ReportFormat.Header(tx, c)))));
        var n = 0;
        foreach (var row in report.Rows)
        {
            if (++n > MaxRows) break;
            ct.ThrowIfCancellationRequested();
            await w.WriteLineAsync(string.Join(';', report.Def.Columns.Select((c, i) => Escape(ReportFormat.Cell(row[i], c.Kind, tx.Culture), c.Kind))));
        }
        await w.FlushAsync(ct);
    }

    public static async Task<byte[]> ToBytesAsync(ReportResult report, PanelStrings tx, CancellationToken ct)
    {
        using var ms = new MemoryStream();
        await WriteAsync(ms, report, tx, ct);
        return ms.ToArray();
    }

    public static string Escape(string s, ColKind kind)
    {
        if (kind == ColKind.Text && s.Length > 0 && "=+-@\t\r".Contains(s[0])) s = "'" + s;
        return Quote(s);
    }

    private static string Quote(string s) =>
        s.IndexOfAny([';', '"', '\r', '\n']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
}
