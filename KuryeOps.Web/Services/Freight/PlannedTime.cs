namespace KuryeOps.Web.Services.Freight;

/// <summary>
/// Gelecek anlamı taşıyan alanların (planlı kalkış, planlı teslim, tahmini varış) tek kuralı: İstanbul saatine göre
/// geçmiş bir zaman kabul edilmez. Formdaki değer dakika çözünürlüğünde geldiği için içinde bulunulan dakika geçerlidir.
/// Gerçekleşen zamanlar (gerçekleşen kalkış, durak varışı, seed) bu kurala tabi değildir.
/// Alan listesi: docs/GECE_RAPORU_8.md, madde 7.
/// </summary>
public static class PlannedTime
{
    /// <summary>Formdaki "min" değeri: şimdiki dakika, "yyyy-MM-ddTHH:mm".</summary>
    public static string Min(TimeProvider clock) => Floor(TrTime.Now(clock)).ToString("yyyy-MM-ddTHH:mm");

    /// <summary>Değer boşsa ya da şimdiki dakika veya sonrasıysa true.</summary>
    public static bool IsValid(DateTime? localValue, TimeProvider clock) =>
        localValue is not { } v || v >= Floor(TrTime.Now(clock));

    private static DateTime Floor(DateTime t) => new(t.Year, t.Month, t.Day, t.Hour, t.Minute, 0, DateTimeKind.Unspecified);
}
