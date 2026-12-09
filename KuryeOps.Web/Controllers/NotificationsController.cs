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
public sealed class NotificationsController(KuryeOpsDbContext db) : Controller
{
    private const int Limit = 100;

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var scope = PanelScope.For(User)!;
        var query = db.Notifications.AsNoTracking().Where(n => n.Channel != "InApp");
        if (scope.MerchantId is { } m) query = query.Where(n => n.Order != null && n.Order.MerchantId == m);

        var rows = await query
            .OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.NotificationId)
            .Take(Limit)
            .Select(n => new NotificationRow(n.CreatedAt, n.Channel, n.Recipient, n.Title, n.Body,
                n.Order != null ? n.Order.OrderNo : null, n.DeliveryStatus))
            .ToListAsync(ct);
        return View(rows);
    }
}
