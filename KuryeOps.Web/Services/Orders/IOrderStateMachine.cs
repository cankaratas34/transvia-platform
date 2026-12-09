namespace KuryeOps.Web.Services.Orders;

/// <summary>Geçiş sonucu. Ok=false ise durum değişmemiştir ve Error Türkçe açıklamayı taşır.</summary>
public sealed record TransitionResult(bool Ok, string? Error, string? NewStatusCode)
{
    /// <summary>Hata, eşzamanlı güncellemeden mi kaynaklandı (API'de 409).</summary>
    public bool Conflict { get; init; }

    public static TransitionResult Success(string code) => new(true, null, code);
    public static TransitionResult Fail(string error, bool conflict = false) => new(false, error, null) { Conflict = conflict };
}

/// <summary>
/// Sipariş durumlarının tek giriş noktası. Geçiş kuralları OrderStatusTransitions tablosundan
/// (siparişin mağazasının sektör profili + rol) okunur; her geçiş DeliveryEvents'e yazılır.
/// </summary>
public interface IOrderStateMachine
{
    Task<TransitionResult> TransitionAsync(int orderId, string toStatusCode, string actorRole, string? actorUserId, string? note, CancellationToken ct = default);

    Task<IReadOnlyList<string>> AllowedNextAsync(int orderId, string actorRole, CancellationToken ct = default);
}
