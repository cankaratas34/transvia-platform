using System.Security.Claims;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.ViewModels;
using KuryeOps.Web.Services.Orders;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Controllers;

/// <summary>Müşteriye giden (simüle) e-posta ve SMS'ler. Mağaza personeli yalnızca kendi siparişlerininkini görür.</summary>
[Authorize(Roles = Roles.Admin + "," + Roles.Dispatcher + "," + Roles.MerchantStaff)]
public sealed class NotificationsController(KuryeOpsDbContext db, KuryeOps.Web.Services.Notifications.IInbox inbox) : Controller
{
    private const int Limit = 100;

    [HttpGet("/Notifications")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var scope = PanelScope.For(User)!;
        var query = db.Notifications.AsNoTracking().Where(n => n.Channel != "InApp");
        if (scope.MerchantId is { } m) query = query.Where(n => n.Order != null && n.Order.MerchantId == m);

        var rows = await query
            .OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.NotificationId)
            .Take(Limit)
            .Select(n => new NotificationRow(n.CreatedAt, n.Channel, n.Recipient, n.Title, n.Body,
                n.Order != null ? (n.Order.FoodOrder != null ? n.Order.FoodOrder.TrackingNo : n.Order.OrderNo) : null, n.DeliveryStatus))
            .ToListAsync(ct);
        var me = User.FindFirstValue(System.Security.Claims.ClaimTypes.NameIdentifier) ?? "";
        ViewData["Inbox"] = await inbox.ListAsync(me, ct: ct);
        ViewData["Unread"] = await inbox.UnreadAsync(me, ct);
        return View(rows);
    }

    /// <summary>Oturumdaki kullanıcının uygulama içi bildirimlerini okundu yapar (başkasınınkine dokunmaz).</summary>
    [HttpPost("/Notifications/okundu"), ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkRead(CancellationToken ct)
    {
        await inbox.MarkAllReadAsync(User.FindFirstValue(System.Security.Claims.ClaimTypes.NameIdentifier) ?? "", ct);
        return Redirect("/Notifications");
    }
}
