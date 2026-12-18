using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services.Admin;

public sealed class AuditService(KuryeOpsDbContext db, TimeProvider clock) : IAuditService
{
    /// <summary>AuditLogs.Detail sütunu sınırı (nvarchar(500)).</summary>
    public const int MaxDetail = 500;

    public async Task LogAsync(string? userId, string action, string entity, string entityId, string summary, CancellationToken ct = default)
    {
        db.AuditLogs.Add(new AuditLog
        {
            UserId = userId,
            ActionName = action,
            EntityName = entity,
            EntityId = entityId,
            Detail = summary.Length > MaxDetail ? summary[..(MaxDetail - 1)] + "…" : summary,
            CreatedAt = TrTime.Now(clock)
        });
        await db.SaveChangesAsync(ct);
    }
}
