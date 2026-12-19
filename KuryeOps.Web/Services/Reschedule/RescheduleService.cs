using System.Collections.Concurrent;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Freight;
using KuryeOps.Web.Services.Notifications;
using KuryeOps.Web.Services.Realtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuryeOps.Web.Services.Reschedule;

/// <summary>Teslimatı yeniden planlama kuralları: saat aralıkları, nedenler, tarih penceresi (İstanbul saatiyle).</summary>
public static class RescheduleRules
{
    public static readonly string[] Windows = ["09:00-12:00", "12:00-15:00", "15:00-18:00", "18:00-21:00"];
    public static readonly string[] Reasons = ["not_home", "other_address", "other_day", "other"];
    public const int MaxDaysAhead = 7;
    public const int NoteMax = 500;
    public const int RejectReasonMax = 300;
    public static readonly string[] FinalStatuses = ["Delivered", "Cancelled", "Returned"];

    public static DateOnly TodayIstanbul(TimeProvider clock) => DateOnly.FromDateTime(TrTime.Local(clock.GetUtcNow().UtcDateTime));

    public static bool TryParseWindow(string? window, out TimeOnly start, out TimeOnly end)
    {
        start = end = default;
        if (window is null || !Windows.Contains(window)) return false;
        var parts = window.Split('-');
        return TimeOnly.TryParse(parts[0], out start) && TimeOnly.TryParse(parts[1], out end);
    }

    /// <summary>Bugün (dahil) ile bugün + 7 gün arası; bugünse aralık henüz başlamamış olmalı.</summary>
    public static bool IsDateAllowed(DateOnly date, DateOnly today) => date >= today && date <= today.AddDays(MaxDaysAhead);

    public static string ReasonLabel(string code) => code switch
    {
        "not_home" => "Evde olmayacağım", "other_address" => "Başka adrese", "other_day" => "Başka gün", "other" => "Diğer", _ => code
    };

    public static string StatusLabel(string status) => status switch
    {
        "Pending" => "Bekliyor", "Approved" => "Onaylandı", "Rejected" => "Reddedildi", _ => status
    };

    /// <summary>Telefonun yalnızca rakamlarının son 4 hanesi.</summary>
    public static string? Last4(string? phone)
    {
        var digits = new string((phone ?? "").Where(char.IsDigit).ToArray());
        return digits.Length >= 4 ? digits[^4..] : null;
    }
}

/// <summary>
/// Sipariş başına yanlış telefon denemesi sayacı: 5 yanlışta 15 dk kilit. Bellekte tutulur (uygulama yeniden
/// başlayınca sıfırlanır); IP başına sınır ayrıca hız sınırlayıcıda (HttpPipeline.ReschedulePolicy).
/// </summary>
public sealed class RescheduleLockout(TimeProvider clock)
{
    public const int MaxFailures = 5;
    public static readonly TimeSpan LockFor = TimeSpan.FromMinutes(15);
    private readonly ConcurrentDictionary<int, (int Failures, DateTime? LockedUntil)> state = new();

    public bool IsLocked(int orderId) =>
        state.TryGetValue(orderId, out var s) && s.LockedUntil is { } until && until > clock.GetUtcNow().UtcDateTime;

    public void Fail(int orderId)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        state.AddOrUpdate(orderId, _ => (1, null), (_, s) =>
        {
            if (s.LockedUntil is { } until && until <= now) s = (0, null);   // kilit süresi doldu: sayaç baştan
            var failures = s.Failures + 1;
            return (failures, failures >= MaxFailures ? now + LockFor : s.LockedUntil);
        });
    }

    public void Reset(int orderId) => state.TryRemove(orderId, out _);
}

public enum RescheduleLookup { Empty, Found, NotFound, NotEligible, Mismatch, Locked }
public enum RescheduleCreateResult { Created, AlreadyPending, InvalidDate, InvalidWindow, InvalidReason, NotEligible }
public enum RescheduleDecision { Done, NotFound, AlreadyDecided, InvalidReason, OrderClosed, Expired }

public sealed record RescheduleTicket(int OrderId, string OrderNo, string TrackingToken);

/// <summary>Talebi karara bağlayan: Admin/Dispatcher hepsini görür, firma kullanıcısı yalnızca kendi firmasını.</summary>
public sealed record RescheduleActor(string UserName, bool SeesAll, int? MerchantId)
{
    /// <summary>Firması tanımsız personel hiçbir talebi görmez (MerchantId 0).</summary>
    public static RescheduleActor For(System.Security.Claims.ClaimsPrincipal user)
    {
        var name = user.Identity?.Name ?? user.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "panel";
        if (user.IsInRole(Constants.Roles.Admin) || user.IsInRole(Constants.Roles.Dispatcher)) return new(name, true, null);
        return new(name, false, int.TryParse(user.FindFirst(Constants.AppClaims.MerchantId)?.Value, out var m) ? m : 0);
    }
}

public sealed record RescheduleRow(int Id, int OrderId, string OrderNo, string? MerchantName, DateOnly RequestedDate, string Window,
    string ReasonCode, string? Note, string Status, string? RejectReason, DateTime CreatedAt, DateTime? DecidedAt, string? DecidedBy);

public interface IRescheduleService
{
    Task<RescheduleLookup> FindAsync(string? number, CancellationToken ct = default);
    Task<(RescheduleLookup Result, RescheduleTicket? Ticket)> VerifyAsync(string? number, string? last4, CancellationToken ct = default);
    Task<RescheduleCreateResult> CreateAsync(int orderId, DateOnly date, string? window, string? reason, string? note, CancellationToken ct = default);
    Task<RescheduleDecision> DecideAsync(int requestId, bool approve, string? rejectReason, RescheduleActor actor, CancellationToken ct = default);
    Task<IReadOnlyList<RescheduleRow>> ListAsync(RescheduleActor actor, string? status, CancellationToken ct = default);
    Task<RescheduleRow?> LatestForOrderAsync(int orderId, CancellationToken ct = default);
    /// <summary>Takip sayfası için: token'ın siparişindeki son talep (kişisel veri yok).</summary>
    Task<RescheduleRow?> LatestForTokenAsync(string token, CancellationToken ct = default);
    /// <summary>Sipariş detayı için: siparişin tüm talepleri (kapsam dışıysa boş).</summary>
    Task<IReadOnlyList<RescheduleRow>> ForOrderAsync(int orderId, RescheduleActor actor, CancellationToken ct = default);
    Task<string?> TrackingTokenAsync(int orderId, CancellationToken ct = default);
}

/// <summary>
/// Bekleyen talebi tek deyimle sonuçlandırır: UPDATE ... SET Status=... WHERE Id=@id AND Status='Pending'.
/// Etkilenen satır yoksa (başka biri önce karar verdi) false döner. Şema değişikliği gerektirmez.
/// </summary>
public interface IRescheduleClaim
{
    Task<bool> TryDecideAsync(int requestId, string status, string? rejectReason, DateTime decidedAt, string decidedBy, CancellationToken ct);
}

public sealed class SqlRescheduleClaim(KuryeOpsDbContext db) : IRescheduleClaim
{
    public async Task<bool> TryDecideAsync(int requestId, string status, string? rejectReason, DateTime decidedAt, string decidedBy, CancellationToken ct) =>
        await db.DeliveryRescheduleRequests
            .Where(r => r.DeliveryRescheduleRequestId == requestId && r.Status == "Pending")
            .ExecuteUpdateAsync(u => u
                .SetProperty(r => r.Status, status)
                .SetProperty(r => r.RejectReason, rejectReason)
                .SetProperty(r => r.DecidedAt, decidedAt)
                .SetProperty(r => r.DecidedBy, decidedBy), ct) == 1;
}

public sealed class RescheduleService(KuryeOpsDbContext db, RescheduleLockout lockout, IRescheduleNotifier notifier, TimeProvider clock,
    IRescheduleClaim? claim = null, ILogger<RescheduleService>? logger = null)
    : IRescheduleService
{
    public const int MaxNumberLength = 40;
    public const string PendingIndex = "UX_DeliveryRescheduleRequests_Pending";
    private readonly IRescheduleClaim claims = claim ?? new SqlRescheduleClaim(db);
    private readonly ILogger log = (ILogger?)logger ?? NullLogger.Instance;

    /// <summary>Kaydetme hatası "bir siparişte tek bekleyen talep" tekil indeksinden mi geliyor (aynı anda iki talep)?</summary>
    public static bool IsPendingConflict(DbUpdateException ex)
    {
        for (Exception? e = ex; e is not null; e = e.InnerException)
            if (e.Message.Contains(PendingIndex, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static string? Normalize(string? number) =>
        number?.Trim().ToUpperInvariant() is { Length: > 0 and <= MaxNumberLength } n ? n : null;

    private async Task<(int OrderId, string OrderNo, string Token, string Status, string? Phone, bool Food)?> LoadAsync(string number, CancellationToken ct)
    {
        var o = await db.Orders.AsNoTracking().Where(x => x.OrderNo == number)
            // Önce siparişte verilen alıcı telefonu; eski siparişlerde (v8 öncesi) boşsa müşteri kartındaki telefon.
            .Select(x => new { x.OrderId, x.OrderNo, x.TrackingToken, Status = x.OrderStatus.Code, Phone = x.RecipientPhone ?? x.Customer.Phone,
                Food = x.FoodOrder != null })
            .FirstOrDefaultAsync(ct);
        return o is null ? null : (o.OrderId, o.OrderNo, o.TrackingToken, o.Status, o.Phone, o.Food);
    }

    /// <summary>Kapanmış sipariş ve yemek siparişi yeniden planlanamaz (yemek sıcak teslim edilir, ileri tarihe alınmaz).</summary>
    private static bool Closed(string status, bool food) => food || RescheduleRules.FinalStatuses.Contains(status);

    public async Task<RescheduleLookup> FindAsync(string? number, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(number)) return RescheduleLookup.Empty;
        if (Normalize(number) is not { } n || await LoadAsync(n, ct) is not { } o) return RescheduleLookup.NotFound;
        return Closed(o.Status, o.Food) ? RescheduleLookup.NotEligible : RescheduleLookup.Found;
    }

    public async Task<(RescheduleLookup Result, RescheduleTicket? Ticket)> VerifyAsync(string? number, string? last4, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(number)) return (RescheduleLookup.Empty, null);
        // Bilinmeyen numara ile yanlış telefon aynı sonucu verir: numaranın var olup olmadığı sızmaz.
        if (Normalize(number) is not { } n || await LoadAsync(n, ct) is not { } o) return (RescheduleLookup.Mismatch, null);
        if (lockout.IsLocked(o.OrderId)) return (RescheduleLookup.Locked, null);
        var given = new string((last4 ?? "").Where(char.IsDigit).ToArray());
        if (given.Length != 4 || RescheduleRules.Last4(o.Phone) != given)
        {
            lockout.Fail(o.OrderId);
            return (lockout.IsLocked(o.OrderId) ? RescheduleLookup.Locked : RescheduleLookup.Mismatch, null);
        }
        if (Closed(o.Status, o.Food)) return (RescheduleLookup.NotEligible, null);
        lockout.Reset(o.OrderId);
        return (RescheduleLookup.Found, new RescheduleTicket(o.OrderId, o.OrderNo, o.Token));
    }

    public async Task<RescheduleCreateResult> CreateAsync(int orderId, DateOnly date, string? window, string? reason, string? note,
        CancellationToken ct = default)
    {
        var today = RescheduleRules.TodayIstanbul(clock);
        if (!RescheduleRules.IsDateAllowed(date, today)) return RescheduleCreateResult.InvalidDate;
        if (!RescheduleRules.TryParseWindow(window, out var start, out var end)) return RescheduleCreateResult.InvalidWindow;
        if (date == today && start <= TimeOnly.FromDateTime(TrTime.Local(clock.GetUtcNow().UtcDateTime)))
            return RescheduleCreateResult.InvalidWindow;
        if (reason is null || !RescheduleRules.Reasons.Contains(reason)) return RescheduleCreateResult.InvalidReason;

        var order = await db.Orders.Where(o => o.OrderId == orderId).Select(o => new { o.OrderStatus.Code, Food = o.FoodOrder != null }).FirstOrDefaultAsync(ct);
        if (order is null || Closed(order.Code, order.Food)) return RescheduleCreateResult.NotEligible;
        if (await db.DeliveryRescheduleRequests.AnyAsync(r => r.OrderId == orderId && r.Status == "Pending", ct))
            return RescheduleCreateResult.AlreadyPending;

        var request = new DeliveryRescheduleRequest
        {
            OrderId = orderId, RequestedDate = date, WindowStart = start, WindowEnd = end, ReasonCode = reason,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim()[..Math.Min(note.Trim().Length, RescheduleRules.NoteMax)],
            Status = "Pending", CreatedAt = clock.GetUtcNow().UtcDateTime
        };
        db.DeliveryRescheduleRequests.Add(request);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (IsPendingConflict(ex))
        {
            return RescheduleCreateResult.AlreadyPending;   // aynı anda iki talep: filtreli tekil indeks
        }
        catch (DbUpdateException ex)
        {
            log.LogError(ex, "Yeniden planlama talebi kaydedilemedi (sipariş {OrderId}).", orderId);
            throw;
        }
        await notifier.NotifyAsync(request, "created", ct);
        return RescheduleCreateResult.Created;
    }

    public async Task<RescheduleDecision> DecideAsync(int requestId, bool approve, string? rejectReason, RescheduleActor actor,
        CancellationToken ct = default)
    {
        var request = await Scoped(actor).AsNoTracking().FirstOrDefaultAsync(r => r.DeliveryRescheduleRequestId == requestId, ct);
        if (request is null) return RescheduleDecision.NotFound;
        if (request.Status != "Pending") return RescheduleDecision.AlreadyDecided;
        var reason = string.IsNullOrWhiteSpace(rejectReason) ? null : rejectReason.Trim();
        if (reason is { Length: > RescheduleRules.RejectReasonMax }) return RescheduleDecision.InvalidReason;

        // Sipariş alanı (PromisedAt, DeliveryEvents, AuditLogs) İstanbul yerel saati tutar; talebin kendi alanları UTC.
        var now = clock.GetUtcNow().UtcDateTime;
        var localNow = TrTime.Now(clock);
        Order? order = null;
        if (approve)
        {
            order = await db.Orders.Include(o => o.OrderStatus).Include(o => o.Deliveries)
                .FirstAsync(o => o.OrderId == request.OrderId, ct);
            if (RescheduleRules.FinalStatuses.Contains(order.OrderStatus.Code)) return RescheduleDecision.OrderClosed;
            if (request.RequestedDate.ToDateTime(request.WindowEnd) <= localNow) return RescheduleDecision.Expired;
        }

        request.Status = approve ? "Approved" : "Rejected";
        request.RejectReason = approve ? null : reason;
        request.DecidedAt = now;
        request.DecidedBy = actor.UserName;

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Tek deyim: yalnızca hâlâ bekliyorsa. Aynı anda gelen ikinci karar burada kaybeder; siparişe dokunmaz, bildirim göndermez.
        if (!await claims.TryDecideAsync(request.DeliveryRescheduleRequestId, request.Status, request.RejectReason, now, actor.UserName, ct))
            return RescheduleDecision.AlreadyDecided;
        if (order is not null)
        {
            order.PromisedAt = request.RequestedDate.ToDateTime(request.WindowEnd);
            var note = $"Teslimat yeniden planlandı: {request.RequestedDate:dd.MM.yyyy} {request.WindowStart:HH\\:mm}-{request.WindowEnd:HH\\:mm} ({actor.UserName})";
            // Sipariş geçmişi teslimat olaylarında; henüz teslimat kaydı yoksa denetim kaydına yazılır.
            if (order.Deliveries.OrderByDescending(d => d.DeliveryId).FirstOrDefault() is { } delivery)
                db.DeliveryEvents.Add(new DeliveryEvent
                {
                    DeliveryId = delivery.DeliveryId, OldStatus = delivery.Status, NewStatus = delivery.Status, Note = note,
                    CreatedAt = localNow, CreatedBy = actor.UserName
                });
            else
                db.AuditLogs.Add(new AuditLog
                {
                    ActionName = "Reschedule", EntityName = "Order", EntityId = request.OrderId.ToString(), Detail = note, CreatedAt = localNow
                });
            await db.SaveChangesAsync(ct);
        }
        await tx.CommitAsync(ct);
        await notifier.NotifyAsync(request, approve ? "approved" : "rejected", ct);
        return RescheduleDecision.Done;
    }

    private IQueryable<DeliveryRescheduleRequest> Scoped(RescheduleActor actor) =>
        actor.SeesAll ? db.DeliveryRescheduleRequests
        : actor.MerchantId is { } m ? db.DeliveryRescheduleRequests.Where(r => r.Order.MerchantId == m)
        : db.DeliveryRescheduleRequests.Where(_ => false);

    public Task<IReadOnlyList<RescheduleRow>> ListAsync(RescheduleActor actor, string? status, CancellationToken ct = default) =>
        RowsAsync(actor, status, null, ct);

    /// <summary>Süzme (durum, sipariş) sorguda yapılır; 500 satır sınırı süzmeden sonra uygulanır.</summary>
    private async Task<IReadOnlyList<RescheduleRow>> RowsAsync(RescheduleActor actor, string? status, int? orderId, CancellationToken ct)
    {
        var q = Scoped(actor).AsNoTracking();
        if (!string.IsNullOrEmpty(status)) q = q.Where(r => r.Status == status);
        if (orderId is { } oid) q = q.Where(r => r.OrderId == oid);
        var rows = await q.OrderBy(r => r.Status == "Pending" ? 0 : 1).ThenByDescending(r => r.CreatedAt).Take(500)
            .Select(r => new
            {
                r.DeliveryRescheduleRequestId, r.OrderId, r.Order.OrderNo, MerchantName = r.Order.Merchant != null ? r.Order.Merchant.MerchantName : null,
                r.RequestedDate, r.WindowStart, r.WindowEnd, r.ReasonCode, r.Note, r.Status, r.RejectReason, r.CreatedAt, r.DecidedAt, r.DecidedBy
            }).ToListAsync(ct);
        return rows.Select(r => new RescheduleRow(r.DeliveryRescheduleRequestId, r.OrderId, r.OrderNo, r.MerchantName, r.RequestedDate,
            $"{r.WindowStart:HH\\:mm}-{r.WindowEnd:HH\\:mm}", r.ReasonCode, r.Note, r.Status, r.RejectReason, r.CreatedAt, r.DecidedAt, r.DecidedBy)).ToList();
    }

    public async Task<RescheduleRow?> LatestForTokenAsync(string token, CancellationToken ct = default) =>
        await db.Orders.AsNoTracking().Where(o => o.TrackingToken == token).Select(o => (int?)o.OrderId).FirstOrDefaultAsync(ct) is { } id
            ? await LatestForOrderAsync(id, ct) : null;

    public Task<IReadOnlyList<RescheduleRow>> ForOrderAsync(int orderId, RescheduleActor actor, CancellationToken ct = default) =>
        RowsAsync(actor, null, orderId, ct);

    public Task<string?> TrackingTokenAsync(int orderId, CancellationToken ct = default) =>
        db.Orders.AsNoTracking().Where(o => o.OrderId == orderId).Select(o => (string?)o.TrackingToken).FirstOrDefaultAsync(ct);

    public async Task<RescheduleRow?> LatestForOrderAsync(int orderId, CancellationToken ct = default)
    {
        var r = await db.DeliveryRescheduleRequests.AsNoTracking().Where(x => x.OrderId == orderId)
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.DeliveryRescheduleRequestId).FirstOrDefaultAsync(ct);
        return r is null ? null : new RescheduleRow(r.DeliveryRescheduleRequestId, r.OrderId, "", null, r.RequestedDate,
            $"{r.WindowStart:HH\\:mm}-{r.WindowEnd:HH\\:mm}", r.ReasonCode, null, r.Status, r.RejectReason, r.CreatedAt, r.DecidedAt, null);
    }
}

/// <summary>Her adımda firma yöneticilerine ve atanmış kuryeye bildirim (panel içi) + operasyon ekranına canlı dürtü.</summary>
public interface IRescheduleNotifier
{
    Task NotifyAsync(DeliveryRescheduleRequest request, string eventCode, CancellationToken ct = default);
}

public sealed class RescheduleNotifier(KuryeOpsDbContext db, IUserDirectory users, IRealtimePublisher realtime, TimeProvider clock)
    : IRescheduleNotifier
{
    public async Task NotifyAsync(DeliveryRescheduleRequest request, string eventCode, CancellationToken ct = default)
    {
        var order = await db.Orders.AsNoTracking().Where(o => o.OrderId == request.OrderId)
            .Select(o => new { o.OrderNo, o.MerchantId, o.TrackingToken, Status = o.OrderStatus.Code }).FirstAsync(ct);
        var courierUser = await db.Deliveries.AsNoTracking().Where(d => d.OrderId == request.OrderId && d.Courier != null)
            .OrderByDescending(d => d.DeliveryId).Select(d => d.Courier!.UserId).FirstOrDefaultAsync(ct);
        var recipients = new HashSet<string>();
        if (order.MerchantId is { } m) recipients.UnionWith(await users.CompanyManagerIdsAsync(m, ct));
        if (!string.IsNullOrEmpty(courierUser)) recipients.Add(courierUser);

        var window = $"{request.RequestedDate:dd.MM.yyyy} {request.WindowStart:HH\\:mm}-{request.WindowEnd:HH\\:mm}";
        var (title, body) = eventCode switch
        {
            "approved" => ("Yeniden planlama onaylandı", $"{order.OrderNo}: yeni teslimat {window}."),
            "rejected" => ("Yeniden planlama reddedildi", $"{order.OrderNo}: {window} talebi reddedildi." + (request.RejectReason is { } r ? $" Neden: {r}" : "")),
            _ => ("Yeni yeniden planlama talebi", $"{order.OrderNo}: alıcı {window} için teslimat istiyor ({RescheduleRules.ReasonLabel(request.ReasonCode)}).")
        };
        var now = TrTime.Now(clock);
        foreach (var user in recipients)
            db.Notifications.Add(new Notification
            {
                UserId = user, OrderId = request.OrderId, Title = title, Body = body, Channel = "InApp", Recipient = user,
                DeliveryStatus = "Sent", IsRead = false, CreatedAt = now
            });
        await db.SaveChangesAsync(ct);
        await realtime.OrderChangedAsync(order.MerchantId, order.OrderNo, order.Status, order.TrackingToken, ct);
    }
}
