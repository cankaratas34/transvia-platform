using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class Hub
{
    public int HubId { get; set; }

    public string HubName { get; set; } = null!;

    public int ZoneId { get; set; }

    public string? AddressLine { get; set; }

    public decimal Lat { get; set; }

    public decimal Lng { get; set; }

    public bool IsActive { get; set; }

    public virtual ICollection<Courier> Couriers { get; set; } = new List<Courier>();

    public virtual ICollection<Order> Orders { get; set; } = new List<Order>();

    public virtual ICollection<Vehicle> Vehicles { get; set; } = new List<Vehicle>();

    public virtual Zone Zone { get; set; } = null!;
}
