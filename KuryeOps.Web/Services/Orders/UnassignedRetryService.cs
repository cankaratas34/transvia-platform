using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Orders;

/// <summary>
/// "Paketlendi" durumunda kuryesiz kalan siparişler için 30 saniyede bir atama dener
/// (o an uygun kurye yoksa sipariş Packed'te bekler; panelde "Atama bekliyor").
/// </summary>
public sealed class UnassignedRetryService(IServiceScopeFactory scopes, ILogger<UnassignedRetryService> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Bekleyen siparişler için atama turu başarısız.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>Tek tur: kuryesiz Packed siparişleri sırayla (en eski önce) dener. Atanan sayısını döner.</summary>
    public async Task<int> RunOnceAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KuryeOpsDbContext>();
        var assignment = scope.ServiceProvider.GetRequiredService<ICourierAssignmentService>();
        var machine = scope.ServiceProvider.GetRequiredService<IOrderStateMachine>();

        var waiting = await db.Orders.AsNoTracking()
            .Where(o => o.OrderStatus.Code == DeliveryStatuses.Packed)
            .OrderBy(o => o.CreatedAt)
            .Select(o => o.OrderId)
            .Take(50)
            .ToListAsync(ct);

        var assigned = 0;
        foreach (var orderId in waiting)
        {
            if (await assignment.AssignAsync(orderId, ct) is null) continue;
            var result = await machine.TransitionAsync(orderId, DeliveryStatuses.Assigned, Roles.System, null, "Otomatik atama (yeniden deneme)", ct);
            if (result.Ok) assigned++;
        }

        if (assigned > 0) logger.LogInformation("Bekleyen {Count} sipariş kuryeye atandı.", assigned);
        return assigned;
    }
}
