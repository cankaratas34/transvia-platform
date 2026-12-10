using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class ApiKey
{
    public int ApiKeyId { get; set; }

    public int MerchantId { get; set; }

    public string Name { get; set; } = null!;

    public string KeyPrefix { get; set; } = null!;

    public string KeyHash { get; set; } = null!;

    public bool IsActive { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? LastUsedAt { get; set; }

    public string? Scopes { get; set; }

    public virtual Merchant Merchant { get; set; } = null!;
}
