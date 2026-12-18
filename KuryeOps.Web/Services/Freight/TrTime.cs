using System.Globalization;

namespace KuryeOps.Web.Services.Freight;

/// <summary>
/// Europe/Istanbul saati. İki kural: (1) sipariş alanı tabloları (Orders, Deliveries, DeliveryEvents, AuditLogs,
/// Notifications...) İstanbul yerel saatini tutar ve "şimdi" her zaman <see cref="Now"/> ile alınır, makinenin saat
/// dilimiyle (makine saatini okuyan çağrılar) değil: uygulama UTC çalışan Docker/Azure'da da aynı değeri yazar.
/// (2) Yük, kargo ve yeniden planlama tabloları UTC tutar; ekranda <see cref="Short"/> ile İstanbul'a çevrilir.
/// </summary>
public static class TrTime
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
    private static readonly TimeZoneInfo Zone = Find();

    private static TimeZoneInfo Find()
    {
        foreach (var id in new[] { "Europe/Istanbul", "Turkey Standard Time" })
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch (TimeZoneNotFoundException) { } catch (InvalidTimeZoneException) { }
        return TimeZoneInfo.CreateCustomTimeZone("TR", TimeSpan.FromHours(3), "Türkiye", "Türkiye");
    }

    /// <summary>Şu an, İstanbul yerel saati (Kind = Unspecified); sunucunun saat diliminden bağımsız.</summary>
    public static DateTime Now(TimeProvider clock) => DateTime.SpecifyKind(Local(clock.GetUtcNow().UtcDateTime), DateTimeKind.Unspecified);

    /// <summary>İstanbul'a göre bugün.</summary>
    public static DateOnly Today(TimeProvider clock) => DateOnly.FromDateTime(Now(clock));

    /// <summary>Formdan gelen İstanbul saatini UTC'ye çevirir.</summary>
    public static DateTime ToUtc(DateTime local) => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), Zone);

    public static DateTime Local(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone);

    /// <summary>"10 Ara 12:05"</summary>
    public static string Short(DateTime? utc) => utc is { } u ? Local(u).ToString("dd MMM HH:mm", Tr) : "";

    /// <summary>"10 Ara"</summary>
    public static string Day(DateTime? utc) => utc is { } u ? Local(u).ToString("dd MMM", Tr) : "";

    public static string Km(double km) => Math.Round(km).ToString("N0", Tr) + " km";
}
