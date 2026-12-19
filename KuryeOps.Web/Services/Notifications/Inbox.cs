using KuryeOps.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Notifications;

public sealed record InboxItem(int Id, DateTime CreatedAt, string Title, string? Body, int? OrderId, string? OrderNo, bool IsRead);

/// <summary>
/// Kullanıcıya gelen uygulama içi bildirimler (Channel = InApp, UserId = oturumdaki kullanıcı):
/// yeniden planlama talepleri ve kararları, yeni teklif talebi, sevkiyat olayları. Başkasının bildirimi hiçbir yoldan dönmez.
/// </summary>
public interface IInbox
{
    Task<IReadOnlyList<InboxItem>> ListAsync(string userId, int take = 30, CancellationToken ct = default);
    Task<int> UnreadAsync(string userId, CancellationToken ct = default);
    Task MarkAllReadAsync(string userId, CancellationToken ct = default);
}

public sealed class Inbox(KuryeOpsDbContext db) : IInbox
{
    public const string Channel = "InApp";

    private IQueryable<KuryeOps.Web.Models.Entities.Notification> Mine(string userId) =>
        db.Notifications.Where(n => n.Channel == Channel && n.UserId != null && n.UserId == userId);

    public async Task<IReadOnlyList<InboxItem>> ListAsync(string userId, int take = 30, CancellationToken ct = default) =>
        string.IsNullOrEmpty(userId) ? [] : await Mine(userId).AsNoTracking()
            .OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.NotificationId).Take(take)
            .Select(n => new InboxItem(n.NotificationId, n.CreatedAt, n.Title, n.Body, n.OrderId, n.Order != null ? (n.Order.FoodOrder != null ? n.Order.FoodOrder.TrackingNo : n.Order.OrderNo) : null, n.IsRead))
            .ToListAsync(ct);

    public async Task<int> UnreadAsync(string userId, CancellationToken ct = default) =>
        string.IsNullOrEmpty(userId) ? 0 : await Mine(userId).CountAsync(n => !n.IsRead, ct);

    public async Task MarkAllReadAsync(string userId, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(userId)) return;
        foreach (var n in await Mine(userId).Where(n => !n.IsRead).ToListAsync(ct)) n.IsRead = true;
        await db.SaveChangesAsync(ct);
    }
}
