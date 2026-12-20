using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Sla;

namespace KuryeOps.Web.Services.Ai;

/// <summary>Soruyu soran: kullanıcı, en yetkili rolü ve (mağaza personeliyse) mağazası.</summary>
public sealed record AssistantContext(string UserId, string Role, int? MerchantId)
{
    public bool IsOperations => Role is Roles.Admin or Roles.Dispatcher;

    /// <summary>Kurye atayabilen roller; yalnızca onlara "Bu öneriyi uygula" düğmesi verilir.</summary>
    public bool CanAssign => IsOperations;

    /// <summary>Günlük sınır ve denetim anahtarı: mağaza numarası, operasyon ekibi için "platform".</summary>
    public string UsageKey => IsOperations ? "platform" : (MerchantId ?? 0).ToString();
}

public enum AssistantStatus { Ok, Forbidden, NotFound }

/// <summary>Asistanın önerdiği kurye değişikliği. Asistan uygulamaz; kullanıcı kendi yetkisiyle "uygula"ya basar.</summary>
public sealed record SuggestedAction(int OrderId, string OrderNo, int CourierId, string CourierName, int MinutesSaved);

public sealed record AssistantAnswer(AssistantStatus Status, string Text, bool UsedAi, IReadOnlyList<SuggestedAction> SuggestedActions, IReadOnlyList<string> ToolsUsed)
{
    public static AssistantAnswer Forbidden { get; } = new(AssistantStatus.Forbidden, "Yapay zeka asistanı ek pakettir (+$79/ay). Mağazanız için açık değil.", false, [], []);
    public static AssistantAnswer NotFound { get; } = new(AssistantStatus.NotFound, "Sipariş bulunamadı.", false, [], []);
}

public sealed record TimelineEntry(DateTime At, string Status, string? Note);

/// <summary>Bir siparişin risk açıklaması için gereken, kişisel veri içermeyen bilgiler.</summary>
public sealed record OrderFacts(int OrderId, string OrderNo, string Status, string StatusLabel, int ZoneId, string Zone, decimal TrafficFactor,
    SlaLevel Level, int? MinutesToPromise, int? CourierId, string? Courier, int CourierLoad, string? Note, IReadOnlyList<TimelineEntry> Events,
    string? TrackingToken = null, DateTime? DeliveredAt = null);

public sealed record CourierLoadRow(int CourierId, string Name, string Status, int Load, int Max, IReadOnlyList<string> Zones);

public sealed record LateOrderRow(string OrderNo, string Zone, string StatusLabel, SlaLevel Level, int MinutesToPromise, string? Courier);

public sealed record ZoneTrafficRow(string Zone, decimal Factor);

/// <summary>Kurye değişikliği önerisi; aday yoksa <see cref="To"/> null ve <see cref="Reason"/> dolu.</summary>
public sealed record Reassignment(int OrderId, string OrderNo, string? From, int FromLoad, CourierLoadRow? To, int MinutesSaved, string? Reason);

public interface IOperationsAssistant
{
    Task<AssistantAnswer> AskAsync(AssistantContext ctx, string question, CancellationToken ct = default);
    Task<AssistantAnswer> ExplainOrderRiskAsync(AssistantContext ctx, string orderNo, CancellationToken ct = default);

    /// <summary>Asistan bu kullanıcı için açık mı (arayüz düğmeyi mi, ek paket kartını mı gösterecek)?</summary>
    Task<bool> IsAvailableAsync(AssistantContext ctx, CancellationToken ct = default);
}
