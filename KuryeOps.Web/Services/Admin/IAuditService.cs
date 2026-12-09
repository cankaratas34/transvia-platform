namespace KuryeOps.Web.Services.Admin;

/// <summary>Yönetim işlemlerinin denetim kaydı (AuditLogs): kim, ne yaptı, hangi kayıt, kısa özet.</summary>
public interface IAuditService
{
    Task LogAsync(string? userId, string action, string entity, string entityId, string summary, CancellationToken ct = default);
}
