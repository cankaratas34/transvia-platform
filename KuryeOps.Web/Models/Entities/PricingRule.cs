using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class PricingRule
{
    public int PricingRuleId { get; set; }

    public string RuleName { get; set; } = null!;

    public int? ZoneId { get; set; }

    public decimal BaseFee { get; set; }

    public decimal PerKmFee { get; set; }

    public decimal PerKgFee { get; set; }

    public decimal MinFee { get; set; }

    public bool IsActive { get; set; }

    public virtual Zone? Zone { get; set; }
}
