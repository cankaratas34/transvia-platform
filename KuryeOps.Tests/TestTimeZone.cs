using System.Reflection;
using System.Runtime.CompilerServices;

namespace KuryeOps.Tests;

/// <summary>
/// Testleri farklı bir makine saat diliminde koşturmak için: <c>TZ=UTC dotnet test</c>.
/// Linux'ta .NET TZ değişkenini kendisi okur. Windows'ta okumaz; bu başlatıcı TZ doluysa
/// TimeZoneInfo.Local'ı yansımayla o bölgeye çevirir (yalnızca test işlemi, makineye dokunmaz).
/// Uygulama, veritabanı zamanlarını makine saatinden değil TrTime (Europe/Istanbul) üzerinden hesaplamalı.
/// </summary>
internal static class TestTimeZone
{
    [ModuleInitializer]
    internal static void Apply()
    {
        var tz = Environment.GetEnvironmentVariable("TZ");
        if (string.IsNullOrWhiteSpace(tz) || !OperatingSystem.IsWindows()) return;
        var zone = tz is "UTC" or "Etc/UTC" ? TimeZoneInfo.Utc : TimeZoneInfo.FindSystemTimeZoneById(tz);
        var cached = typeof(TimeZoneInfo).GetField("s_cachedData", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        cached.GetType().GetField("_localTimeZone", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(cached, zone);
    }

    /// <summary>Test çıktısında hangi bölgede koşulduğunu görmek için.</summary>
    public static string Current => TimeZoneInfo.Local.Id;
}
