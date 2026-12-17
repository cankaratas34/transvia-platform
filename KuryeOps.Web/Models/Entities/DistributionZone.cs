using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class DistributionZone
{
    public int DistributionZoneId { get; set; }

    public string Code { get; set; } = null!;

    public string ZoneName { get; set; } = null!;

    public string District { get; set; } = null!;

    public int CargoHubId { get; set; }

    public bool IsActive { get; set; }

    public virtual ICollection<CargoCourierZone> CargoCourierZones { get; set; } = new List<CargoCourierZone>();

    public virtual CargoHub CargoHub { get; set; } = null!;

    public virtual ICollection<CargoShipment> CargoShipments { get; set; } = new List<CargoShipment>();

    public virtual ICollection<DistributionZoneArea> DistributionZoneAreas { get; set; } = new List<DistributionZoneArea>();
}
