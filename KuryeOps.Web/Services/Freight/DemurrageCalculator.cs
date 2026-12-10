namespace KuryeOps.Web.Services.Freight;

/// <summary>
/// Demuraj: konteyner boşaltıldıktan sonra serbest gün bitince günlük ücret. Demo oranları (USD/gün):
/// 20 ft 45, 40 ft HC 75. Konteyner olmayan ekipmanda (ULD, vagon) demuraj yok.
/// Gün = boşaltmadan bu yana geçen tam 24 saat sayısı.
/// </summary>
public static class DemurrageCalculator
{
    public const string Currency = "USD";

    public static decimal DailyRate(string equipmentKind) => equipmentKind switch
    {
        "Container20" => 45m,
        "Container40HC" => 75m,
        _ => 0m
    };

    public static int ElapsedDays(DateTime dischargedAtUtc, DateTime nowUtc) =>
        nowUtc <= dischargedAtUtc ? 0 : (int)Math.Floor((nowUtc - dischargedAtUtc).TotalDays);

    public static decimal Accrued(DateTime dischargedAtUtc, int freeDays, string equipmentKind, DateTime nowUtc)
    {
        var chargeable = ElapsedDays(dischargedAtUtc, nowUtc) - Math.Max(0, freeDays);
        return chargeable <= 0 ? 0m : chargeable * DailyRate(equipmentKind);
    }

    /// <summary>Kalan serbest gün; aşılmışsa eksi (ör. -2 = iki gündür ücret işliyor).</summary>
    public static int FreeDaysLeft(DateTime dischargedAtUtc, int freeDays, DateTime nowUtc) =>
        Math.Max(0, freeDays) - ElapsedDays(dischargedAtUtc, nowUtc);
}
