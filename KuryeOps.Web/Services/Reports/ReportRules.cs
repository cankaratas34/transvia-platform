using System.Globalization;
using KuryeOps.Web.Services.Freight;
using KuryeOps.Web.Services.Modes;

namespace KuryeOps.Web.Services.Reports;

/// <summary>Kurala aykırı girişte varsayılan aralık (son 7 gün) ve kullanıcıya gösterilen hata.</summary>
public sealed record ReportRangeResult(ReportRange Range, string? Error)
{
    /// <summary>Panel metin anahtarı (TR/EN): rep.err.format, rep.err.future, rep.err.order, rep.err.old, rep.err.long.</summary>
    public string? ErrorKey => Error switch
    {
        null => null,
        "Tarih biçimi geçersiz." => "rep.err.format",
        "Gelecek tarih seçilemez." => "rep.err.future",
        "Başlangıç tarihi bitiş tarihinden sonra olamaz." => "rep.err.order",
        _ when Error.Contains("yıl") => "rep.err.old",
        _ => "rep.err.long"
    };
}

/// <summary>
/// Rapor tarih kuralları; sayfa ve CSV aynı kuraldan geçer. "Bugün" İstanbul günüdür.
/// Gelecek tarih yok, başlangıç ≤ bitiş, en fazla 366 gün, en eski 2 yıl öncesi.
/// </summary>
public static class ReportRules
{
    public const int MaxDays = 366;
    public const int MaxYearsBack = 2;

    public static DateOnly TodayIstanbul(TimeProvider clock) => DateOnly.FromDateTime(TrTime.Local(clock.GetUtcNow().UtcDateTime));

    public static DateOnly Oldest(DateOnly today) => today.AddYears(-MaxYearsBack);

    public static ReportRangeResult Parse(string? from, string? to, DateOnly today)
    {
        var fallback = new ReportRange(today.AddDays(-(ReportRange.DefaultDays - 1)), today);
        if (!TryDate(from, out var f) || !TryDate(to, out var t))
            return new(fallback, "Tarih biçimi geçersiz.");
        var end = t ?? today;
        var start = f ?? end.AddDays(-(ReportRange.DefaultDays - 1));
        string? error =
            start > today || end > today ? "Gelecek tarih seçilemez." :
            start > end ? "Başlangıç tarihi bitiş tarihinden sonra olamaz." :
            start < Oldest(today) ? $"En fazla {MaxYearsBack} yıl öncesine kadar rapor alınabilir." :
            end.DayNumber - start.DayNumber + 1 > MaxDays ? $"En fazla {MaxDays} günlük aralık seçilebilir." :
            null;
        return error is null ? new(new ReportRange(start, end), null) : new(fallback, error);
    }

    /// <summary>Boş değer geçerlidir (varsayılan kullanılır); dolu ama yyyy-MM-dd olmayan değer geçersizdir.</summary>
    private static bool TryDate(string? s, out DateOnly? value)
    {
        value = null;
        if (string.IsNullOrWhiteSpace(s)) return true;
        if (!DateOnly.TryParseExact(s.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return false;
        value = d;
        return true;
    }
}

/// <summary>
/// Rapor kapsamı: firma kullanıcısında yalnızca kendi firması (oturumdaki claim; sorgu parametresi yok sayılır)
/// ve paketindeki modlar; Admin ve Dispatcher firma süzgeci olmadan, modları rolüne göre.
/// </summary>
public sealed record ReportScope(int? MerchantId, IReadOnlyList<string> Modes)
{
    public static readonly ReportScope All = new(null, OpsModes.All);
}
