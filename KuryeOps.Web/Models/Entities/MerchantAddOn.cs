using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class MerchantAddOn
{
    public int MerchantAddOnId { get; set; }

    public int MerchantId { get; set; }

    public string AddOnCode { get; set; } = null!;

    public bool IsEnabled { get; set; }

    public string? ChangedBy { get; set; }

    public DateTime ChangedAt { get; set; }

    public virtual Merchant Merchant { get; set; } = null!;
}
