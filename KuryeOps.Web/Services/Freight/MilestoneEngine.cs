using KuryeOps.Web.Constants;
using KuryeOps.Web.Models.Entities;

namespace KuryeOps.Web.Services.Freight;

/// <summary>
/// Kilometre taşı kuralları (veritabanından bağımsız, saf karar):
/// - Panelde yalnızca Admin ve Dispatcher işaretler; mağaza personeli görür ama işaretleyemez.
/// - Otomatik akış (System) yalnızca "Auto" şablonları yazar; elle şablonlara dokunamaz.
/// - Otomatik şablonu Admin/Dispatcher ya da API elle de yazabilir (canlı akış kesikse işi tıkamasın).
/// - Sıra atlanamaz: yalnızca en küçük sıradaki "Planned" satır yazılabilir; "Skipped" satırlar sırada sayılmaz.
/// </summary>
public static class MilestoneEngine
{
    public static bool CanRecord(MilestoneSource source, string actorRole, string templateSource) => source switch
    {
        MilestoneSource.Auto => actorRole == Roles.System && templateSource == nameof(MilestoneTemplateSource.Auto),
        MilestoneSource.Api => true,
        MilestoneSource.Manual => CanMarkInPanel(actorRole),
        _ => false
    };

    /// <summary>Paneldeki işaretleme düğmesini görebilecek roller.</summary>
    /// TUR3 madde 8: firma kullanıcısı (MerchantStaff) kendi sevkiyatını ilerletir; başka firmanın sevkiyatı kapsam sorgusunda bulunmaz.
    public static bool CanMarkInPanel(string? role) => role is Roles.Admin or Roles.Dispatcher or Roles.SeaOperator or Roles.AirOperator or Roles.RailOperator or Roles.MerchantStaff;

    /// <summary>Hedef satırın durumu ve sıradaki satıra göre karar. null = yazılabilir.</summary>
    public static MilestoneResult? Check(ShipmentMilestone target, IEnumerable<ShipmentMilestone> all)
    {
        if (target.Status == MilestoneStatus.Actual) return MilestoneResult.AlreadyRecorded;
        if (target.Status == MilestoneStatus.Skipped) return MilestoneResult.NotAllowed;
        var next = Next(all);
        return next is not null && next.ShipmentMilestoneId == target.ShipmentMilestoneId ? null : MilestoneResult.OutOfOrder;
    }

    public static ShipmentMilestone? Next(IEnumerable<ShipmentMilestone> all) =>
        all.Where(m => m.Status == MilestoneStatus.Planned).OrderBy(m => m.MilestoneTemplate.Seq).FirstOrDefault();
}

public static class MilestoneStatus
{
    public const string Planned = "Planned";
    public const string Actual = "Actual";
    public const string Skipped = "Skipped";
}

public static class ShipmentStatuses
{
    public const string Booked = "Booked";
    public const string InTransit = "InTransit";
    public const string Arrived = "Arrived";
    public const string Delivered = "Delivered";
    public const string Cancelled = "Cancelled";

    public static string Label(string status) => status switch
    {
        Booked => "Rezervasyon",
        InTransit => "Yolda",
        Arrived => "Varışta",
        Delivered => "Teslim edildi",
        Cancelled => "İptal",
        _ => status
    };
}
