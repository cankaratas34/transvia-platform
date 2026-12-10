namespace KuryeOps.Web.Services.Freight;

/// <summary>Taşıma modu kodları (Shipments.Mode, MilestoneTemplates.Mode, ekrandaki data-mode).</summary>
public static class TransportModes
{
    public const string Sea = "sea";
    public const string Air = "air";
    public const string Rail = "rail";
    public static readonly string[] All = [Sea, Air, Rail];

    public static bool IsValid(string? mode) => mode is Sea or Air or Rail;

    public static string Label(string mode) => mode switch
    {
        Sea => "Deniz",
        Air => "Hava",
        Rail => "Demiryolu",
        _ => mode
    };
}

public enum MilestoneTemplateSource { Manual, Auto }

/// <summary>Otomatik kilometre taşının tetiklenme kuralı (konum, coğrafi çit içinde mi).</summary>
public enum MilestoneAutoRule { None, PortCall, Arrival, BorderReached }

/// <summary>Kilometre taşı işaretlenince sevkiyatta olan yan etki.</summary>
public enum MilestoneEffect { None, Depart, Discharge, Release, Reconsign, Arrive, Deliver }

public sealed record MilestoneTemplateDef(
    string Mode, int Seq, string Code, string NameTr, MilestoneTemplateSource Source, MilestoneAutoRule AutoRule,
    MilestoneEffect Effect, string? ButtonTr = null, string? AutoLocationCode = null);

/// <summary>
/// Mod başına kilometre taşı şablonları. <c>scripts_v5_freight.sql</c> içindeki MilestoneTemplates tohumunun
/// birebir karşılığıdır (SeedTests ikisini karşılaştırır). Prototipteki S.sea.ms / S.air.ms / S.rail.ms listeleri.
/// </summary>
public static class MilestoneCatalog
{
    private const MilestoneTemplateSource M = MilestoneTemplateSource.Manual;
    private const MilestoneTemplateSource A = MilestoneTemplateSource.Auto;

    public static readonly IReadOnlyList<MilestoneTemplateDef> Sea =
    [
        new("sea", 1, "BKG", "Booking onaylandı", M, MilestoneAutoRule.None, MilestoneEffect.None, "Booking onaylandı işaretle"),
        new("sea", 2, "EMP", "Boş konteyner çıkışı", M, MilestoneAutoRule.None, MilestoneEffect.None, "Boş konteyner çıktı işaretle"),
        new("sea", 3, "GTI", "Limana giriş (gate-in)", M, MilestoneAutoRule.None, MilestoneEffect.None, "Limana giriş işaretle"),
        new("sea", 4, "LOD", "Gemiye yüklendi", M, MilestoneAutoRule.None, MilestoneEffect.None, "Gemiye yüklendi işaretle"),
        new("sea", 5, "DEP", "Gemi kalkışı", M, MilestoneAutoRule.None, MilestoneEffect.Depart, "Gemi kalktı olarak işaretle"),
        new("sea", 6, "PC1", "Pire limanı çağrısı", A, MilestoneAutoRule.PortCall, MilestoneEffect.None, null, "GRPIR"),
        new("sea", 7, "PC2", "Valencia limanı çağrısı", A, MilestoneAutoRule.PortCall, MilestoneEffect.None, null, "ESVLC"),
        new("sea", 8, "ARR", "Rotterdam varış", A, MilestoneAutoRule.Arrival, MilestoneEffect.Arrive),
        new("sea", 9, "DIS", "Boşaltma tamam", M, MilestoneAutoRule.None, MilestoneEffect.Discharge, "Boşaltıldı olarak işaretle"),
        new("sea", 10, "CUS", "Gümrük serbest", M, MilestoneAutoRule.None, MilestoneEffect.Release, "Gümrük serbest işaretle"),
        new("sea", 11, "DLV", "Teslim edildi", M, MilestoneAutoRule.None, MilestoneEffect.Deliver, "Teslim edildi işaretle"),
    ];

    public static readonly IReadOnlyList<MilestoneTemplateDef> Air =
    [
        new("air", 1, "FWB", "Belge ve rezervasyon", M, MilestoneAutoRule.None, MilestoneEffect.None, "Belgeyi onayla (FWB)"),
        new("air", 2, "RCS", "Kargo kabul edildi", M, MilestoneAutoRule.None, MilestoneEffect.None, "Kargo kabul (RCS)"),
        new("air", 3, "MAN", "Manifesto hazır", M, MilestoneAutoRule.None, MilestoneEffect.None, "Manifestoyu onayla (MAN)"),
        new("air", 4, "DEP", "Uçak kalktı", M, MilestoneAutoRule.None, MilestoneEffect.Depart, "Uçak kalktı (DEP) işaretle"),
        new("air", 5, "ARR", "Varış havalimanına indi", A, MilestoneAutoRule.Arrival, MilestoneEffect.Arrive),
        new("air", 6, "RCF", "Uçaktan teslim alındı", M, MilestoneAutoRule.None, MilestoneEffect.None, "Uçaktan alındı (RCF)"),
        new("air", 7, "NFD", "Alıcıya bildirim", M, MilestoneAutoRule.None, MilestoneEffect.None, "Alıcıya bildir (NFD)"),
        new("air", 8, "DLV", "Teslim edildi", M, MilestoneAutoRule.None, MilestoneEffect.Deliver, "Teslim edildi (DLV)"),
    ];

    public static readonly IReadOnlyList<MilestoneTemplateDef> Rail =
    [
        new("rail", 1, "CNT", "Taşıma senedi düzenlendi", M, MilestoneAutoRule.None, MilestoneEffect.None, "Senet düzenlendi işaretle"),
        new("rail", 2, "WGN", "Vagonlar teslim alındı", M, MilestoneAutoRule.None, MilestoneEffect.None, "Vagonlar alındı işaretle"),
        new("rail", 3, "DEP", "İstasyondan hareket", M, MilestoneAutoRule.None, MilestoneEffect.Depart, "Tren hareket etti işaretle"),
        new("rail", 4, "BRD", "Sınıra ulaştı: Ahılkelek", A, MilestoneAutoRule.BorderReached, MilestoneEffect.None, null, "GEAHK"),
        new("rail", 5, "RCN", "Yeniden konsinye: CIM → SMGS", M, MilestoneAutoRule.None, MilestoneEffect.Reconsign, "Yeniden konsinye yap"),
        new("rail", 6, "CUS", "Gümrük serbest", M, MilestoneAutoRule.None, MilestoneEffect.Release, "Gümrük serbest işaretle"),
        new("rail", 7, "ARR", "Bakü varış", A, MilestoneAutoRule.Arrival, MilestoneEffect.Arrive),
        new("rail", 8, "DLV", "Alıcıya teslim", M, MilestoneAutoRule.None, MilestoneEffect.Deliver, "Teslim edildi işaretle"),
    ];

    public static IReadOnlyList<MilestoneTemplateDef> For(string mode) => mode switch
    {
        TransportModes.Sea => Sea,
        TransportModes.Air => Air,
        TransportModes.Rail => Rail,
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Bilinmeyen taşıma modu.")
    };

    public static IEnumerable<MilestoneTemplateDef> All => Sea.Concat(Air).Concat(Rail);
}
