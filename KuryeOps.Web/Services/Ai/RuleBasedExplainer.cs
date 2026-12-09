using System.Globalization;
using KuryeOps.Web.Services.Sla;

namespace KuryeOps.Web.Services.Ai;

/// <summary>
/// Model yokken (anahtar yok, zaman aşımı, günlük sınır) deterministik Türkçe açıklama: SLA seviyesi, bölge trafiği,
/// kurye yükü ve aynı verilerle hesaplanan kurye değişikliği önerisi. Aynı girdi her zaman aynı metni verir.
/// </summary>
public sealed class RuleBasedExplainer(AssistantTools tools)
{
    private static readonly CultureInfo Tr = new("tr-TR");

    public static string Factor(decimal f) => "x" + f.ToString("0.0#", Tr);

    private static string TrafficPhrase(string zone, decimal f) => f switch
    {
        >= 1.3m => $"{zone} bölgesinde trafik yoğun ({Factor(f)})",
        >= 1.1m => $"{zone} bölgesinde trafik orta ({Factor(f)})",
        _ => $"{zone} bölgesinde trafik akıcı ({Factor(f)})"
    };

    private static string SlaPhrase(SlaLevel level, int? minutes) => (level, minutes) switch
    {
        (_, null) => "söz verilen teslim saati yok",
        (SlaLevel.Late, { } m) => $"söz verilen saat {Math.Abs(m)} dk önce geçti (gecikmiş)",
        (SlaLevel.Risk, { } m) => $"söz verilen saate {m} dk kaldı (riskli)",
        (_, { } m) => $"zamanında görünüyor, söz verilen saate {m} dk var"
    };

    public async Task<(string Text, IReadOnlyList<SuggestedAction> Actions)> ExplainAsync(AssistantContext ctx, OrderFacts f, CancellationToken ct)
    {
        var parts = new List<string> { $"{f.OrderNo}: {SlaPhrase(f.Level, f.MinutesToPromise)}.", TrafficPhrase(f.Zone, f.TrafficFactor) + "." };
        parts.Add(f.Courier is null
            ? "Henüz kurye atanmadı."
            : $"Kurye {f.Courier} üzerinde {f.CourierLoad} teslimat taşıyor.");

        IReadOnlyList<SuggestedAction> actions = [];
        var r = await tools.SuggestReassignmentAsync(f, ct);
        if (r.To is { } to)
        {
            parts.Add(f.Courier is null
                ? $"Kurye {to.Name} aynı bölgede ve vardiyada ({to.Load} teslimat); ona atanabilir."
                : $"Kurye {to.Name} aynı bölgede ve vardiyada ({to.Load} teslimat); ona aktarmak tahmini teslimi ~{r.MinutesSaved} dk kısaltabilir.");
            if (ctx.CanAssign) actions = [new SuggestedAction(f.OrderId, f.OrderNo, to.CourierId, to.Name, r.MinutesSaved)];
        }
        else if (f.Level != SlaLevel.OnTime && r.Reason is not null)
        {
            parts.Add(r.Reason);
        }
        return (string.Join(" ", parts), actions);
    }

    public async Task<string> SummaryAsync(AssistantContext ctx, CancellationToken ct)
    {
        var late = await tools.LateOrdersAsync(ctx, ct);
        var couriers = await tools.CourierLoadAsync(ctx, ct);
        var zones = await tools.ZoneTrafficAsync(ct);

        var lateCount = late.Count(o => o.Level == SlaLevel.Late);
        var riskCount = late.Count(o => o.Level == SlaLevel.Risk);
        var parts = new List<string>
        {
            lateCount + riskCount == 0
                ? "Şu an gecikmiş ya da riskli sipariş yok."
                : $"Şu an {lateCount} gecikmiş, {riskCount} riskli sipariş var: {string.Join(", ", late.Take(3).Select(o => o.OrderNo))}."
        };
        if (couriers.FirstOrDefault(c => c.Load > 0) is { } busiest)
            parts.Add($"En yüklü kurye {busiest.Name} ({busiest.Load}/{busiest.Max}).");
        if (zones.FirstOrDefault() is { } zone)
            parts.Add($"En yoğun trafik {zone.Zone} bölgesinde ({Factor(zone.Factor)}).");
        if (late.Count > 0)
            parts.Add("Ayrıntı için sipariş detayındaki \"Neden riskli?\" düğmesini kullanın.");
        return string.Join(" ", parts);
    }
}
