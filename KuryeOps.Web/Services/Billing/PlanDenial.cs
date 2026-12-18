using KuryeOps.Web.Data;
using KuryeOps.Web.Services.Freight;
using KuryeOps.Web.Services.Modes;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Billing;

/// <summary>
/// Bir firmanın paketinde olmayan moda erişim reddinin kullanıcıya gösterilen açıklaması (panel ekranları).
/// API yanıtı değişmez: 403 <c>mode_not_in_plan</c> ve <see cref="FeatureGate.UpgradeMessage"/>.
/// </summary>
public sealed record PlanDenial(string Company, string CurrentPlan, string ModeLabel, string RequiredPlan, string ActionUrl, string ActionLabel)
{
    public string Message => CurrentPlan.Length == 0
        ? $"{Company} için etkin bir paket yok. {ModeLabel} taşımacılığı {RequiredPlan} paketinde kullanılabilir."
        : $"{Company} {CurrentPlan} paketinde. {ModeLabel} taşımacılığı {RequiredPlan} paketinde kullanılabilir.";
}

public interface IPlanDenialFactory
{
    /// <summary>Admin için bağlantı firmanın paket ayarına, firma kullanıcısı için gerekli paketin teklif formuna gider.</summary>
    Task<PlanDenial> CreateAsync(int merchantId, string mode, bool isAdmin, CancellationToken ct = default);

    /// <summary>Paketinde <paramref name="mode"/> olmayan firmaların kimlikleri ve ret bilgisi (Admin gönderi formu).</summary>
    Task<IReadOnlyDictionary<int, PlanDenial>> DeniedAsync(IEnumerable<int> merchantIds, string mode, CancellationToken ct = default);
}

public sealed class PlanDenialFactory(KuryeOpsDbContext db, IPlanService plans) : IPlanDenialFactory
{
    public static string ModeLabel(string mode) => OpsModes.Label(mode);

    public async Task<PlanDenial> CreateAsync(int merchantId, string mode, bool isAdmin, CancellationToken ct = default)
    {
        var company = await db.Merchants.AsNoTracking().Where(m => m.MerchantId == merchantId).Select(m => m.MerchantName).FirstOrDefaultAsync(ct) ?? "Firma";
        var current = await plans.GetPlanAsync(merchantId, ct);
        var required = await RequiredPlanAsync(mode, ct);
        return new PlanDenial(company, current?.Name ?? "", ModeLabel(mode), required.Name,
            isAdmin ? $"/Firmalar#co-{merchantId}" : $"/paketler?plan={required.Code}#teklif",
            isAdmin ? "Firmanın paketini değiştir" : $"{required.Name} paketi için teklif iste");
    }

    public async Task<IReadOnlyDictionary<int, PlanDenial>> DeniedAsync(IEnumerable<int> merchantIds, string mode, CancellationToken ct = default)
    {
        var result = new Dictionary<int, PlanDenial>();
        foreach (var id in merchantIds.Distinct())
        {
            var plan = await plans.GetPlanAsync(id, ct);
            if (plan?.Features.GetValueOrDefault(Features.ForMode(mode)) == true) continue;
            result[id] = await CreateAsync(id, mode, isAdmin: true, ct);
        }
        return result;
    }

    /// <summary>Modu içeren en ucuz etkin paket; paket tablosunda bulunamazsa kural: demiryolu Scale, diğerleri Growth.</summary>
    private async Task<(string Code, string Name)> RequiredPlanAsync(string mode, CancellationToken ct)
    {
        var all = await plans.AllAsync(ct);
        var plan = all.Where(p => p.Features.GetValueOrDefault(Features.ForMode(mode))).OrderBy(p => p.MonthlyPriceUsd).FirstOrDefault();
        return plan is not null ? (plan.Code, plan.Name) : mode == TransportModes.Rail ? ("scale", "Scale") : ("growth", "Growth");
    }
}
