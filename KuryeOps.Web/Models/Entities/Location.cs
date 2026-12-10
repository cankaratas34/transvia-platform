using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class Location
{
    public int LocationId { get; set; }

    public string Kind { get; set; } = null!;

    public string Code { get; set; } = null!;

    public string LocationName { get; set; } = null!;

    public string Country { get; set; } = null!;

    public decimal Lat { get; set; }

    public decimal Lon { get; set; }

    public decimal GeofenceKm { get; set; }

    public virtual ICollection<Shipment> ShipmentDestinationLocations { get; set; } = new List<Shipment>();

    public virtual ICollection<ShipmentLeg> ShipmentLegFromLocations { get; set; } = new List<ShipmentLeg>();

    public virtual ICollection<ShipmentLeg> ShipmentLegToLocations { get; set; } = new List<ShipmentLeg>();

    public virtual ICollection<ShipmentMilestone> ShipmentMilestones { get; set; } = new List<ShipmentMilestone>();

    public virtual ICollection<Shipment> ShipmentOriginLocations { get; set; } = new List<Shipment>();
}
