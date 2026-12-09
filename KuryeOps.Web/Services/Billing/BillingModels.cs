namespace KuryeOps.Web.Services.Billing;

/// <summary>Paket özellik kodları (Plans.FeaturesJson anahtarları) ve ek paket özelliği.</summary>
public static class Features
{
    public const string Webhooks = "webhooks";
    public const string Reports = "reports";
    public const string Sla = "sla";
    public const string PriorityAssignment = "priority_assignment";
    /// <summary>Paketten bağımsız ek paket (MerchantAddOns.AI_ASSISTANT).</summary>
    public const string AiAssistant = "ai_assistant";

    public static readonly string[] All = [Webhooks, Reports, Sla, PriorityAssignment, AiAssistant];

    public static string Label(string code) => code switch
    {
        Webhooks => "Webhook bildirimleri",
        Reports => "Raporlar",
        Sla => "SLA izleme",
        PriorityAssignment => "Öncelikli kurye atama",
        AiAssistant => "Yapay zeka asistanı",
        _ => code
    };
}

/// <summary>Ek paket kataloğu (tek ek paket var; fiyat demo değeridir).</summary>
public static class AddOnCatalog
{
    public const string AiAssistant = "AI_ASSISTANT";
    public const decimal AiAssistantMonthlyUsd = 79m;
}

public sealed record PlanInfo(int PlanId, string Code, string Name, decimal MonthlyPriceUsd, int MonthlyOrderQuota, int RequestsPerMinute,
    decimal OverageUsdPerOrder, IReadOnlyDictionary<string, bool> Features);

public sealed record QuotaDecision(bool Allowed, bool IsOverage, int Used, int Limit);

public interface IPlanService
{
    /// <summary>Mağazanın aktif aboneliğinin paketi; aboneliği yoksa null. 1 dk önbellekte.</summary>
    Task<PlanInfo?> GetPlanAsync(int merchantId, CancellationToken ct = default);
    Task<IReadOnlyList<PlanInfo>> AllAsync(CancellationToken ct = default);
    void Invalidate(int merchantId);
}

public interface IFeatureGate
{
    Task<bool> IsEnabledAsync(int merchantId, string featureCode, CancellationToken ct = default);
}

public interface IQuotaService
{
    /// <summary>Siparişi bu ayın sayacına yazar. Kota aşılsa da sipariş reddedilmez; fazla kullanım olarak işaretlenir.</summary>
    Task<QuotaDecision> CountOrderAsync(int merchantId, CancellationToken ct = default);
    Task CountApiCallAsync(int merchantId, CancellationToken ct = default);
    Task CountAiCallAsync(int merchantId, CancellationToken ct = default);
}

public interface IBillingService
{
    /// <summary>Dönemin (ayın) abonelik faturası: paket ücreti + fazla kullanım + açık ek paket. Dönem başına bir kez; tekrar çağrı aynı faturayı döner.</summary>
    Task<int> GenerateMonthlyInvoiceAsync(int merchantId, DateOnly periodStart, CancellationToken ct = default);
}
