using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class Plan
{
    public int PlanId { get; set; }

    public string Code { get; set; } = null!;

    public string PlanName { get; set; } = null!;

    public decimal MonthlyPriceUsd { get; set; }

    public int MonthlyOrderQuota { get; set; }

    public int RequestsPerMinute { get; set; }

    public decimal OverageUsdPerOrder { get; set; }

    public string FeaturesJson { get; set; } = null!;

    public bool IsActive { get; set; }

    public virtual ICollection<Subscription> Subscriptions { get; set; } = new List<Subscription>();
}
