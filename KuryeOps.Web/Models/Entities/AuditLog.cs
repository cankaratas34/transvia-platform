using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class AuditLog
{
    public long AuditLogId { get; set; }

    public string? UserId { get; set; }

    public string ActionName { get; set; } = null!;

    public string EntityName { get; set; } = null!;

    public string? EntityId { get; set; }

    public string? Detail { get; set; }

    public DateTime CreatedAt { get; set; }
}
