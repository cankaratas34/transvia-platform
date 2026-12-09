using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class Merchant
{
    public int MerchantId { get; set; }

    public string MerchantName { get; set; } = null!;

    public string? Phone { get; set; }

    public int ZoneId { get; set; }

    public string? AddressLine { get; set; }

    public bool IsActive { get; set; }

    public virtual ICollection<Order> Orders { get; set; } = new List<Order>();

    public virtual ICollection<Product> Products { get; set; } = new List<Product>();

    public virtual Zone Zone { get; set; } = null!;
}
