using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class Zone
{
    public int ZoneId { get; set; }

    public string ZoneName { get; set; } = null!;

    public string City { get; set; } = null!;

    public decimal CenterLat { get; set; }

    public decimal CenterLng { get; set; }

    public bool IsActive { get; set; }

    public decimal TrafficFactor { get; set; }

    public virtual ICollection<CustomerAddress> CustomerAddresses { get; set; } = new List<CustomerAddress>();

    public virtual ICollection<Hub> Hubs { get; set; } = new List<Hub>();

    public virtual ICollection<Merchant> Merchants { get; set; } = new List<Merchant>();

    public virtual ICollection<PricingRule> PricingRules { get; set; } = new List<PricingRule>();

    public virtual ICollection<TrafficSnapshot> TrafficSnapshots { get; set; } = new List<TrafficSnapshot>();

    public virtual ICollection<Courier> Couriers { get; set; } = new List<Courier>();
}
