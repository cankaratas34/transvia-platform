using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class CustomerAddress
{
    public int AddressId { get; set; }

    public int CustomerId { get; set; }

    public int ZoneId { get; set; }

    public string Title { get; set; } = null!;

    public string AddressLine { get; set; } = null!;

    public decimal? Lat { get; set; }

    public decimal? Lng { get; set; }

    public bool IsDefault { get; set; }

    public virtual Customer Customer { get; set; } = null!;

    public virtual ICollection<Order> Orders { get; set; } = new List<Order>();

    public virtual Zone Zone { get; set; } = null!;
}
