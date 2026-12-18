using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class CargoHub
{
    public int CargoHubId { get; set; }

    public string Code { get; set; } = null!;

    public string HubName { get; set; } = null!;

    public string Kind { get; set; } = null!;

    public string District { get; set; } = null!;

    public string AddressLine { get; set; } = null!;

    public string? Phone { get; set; }

    public string? OpeningHours { get; set; }

    public int? CapacityPerDay { get; set; }

    public decimal Lat { get; set; }

    public decimal Lon { get; set; }

    public bool IsActive { get; set; }

    public string? City { get; set; }

    public virtual ICollection<CargoEvent> CargoEvents { get; set; } = new List<CargoEvent>();

    public virtual ICollection<CargoShipment> CargoShipmentDestinationHubs { get; set; } = new List<CargoShipment>();

    public virtual ICollection<CargoShipment> CargoShipmentOriginHubs { get; set; } = new List<CargoShipment>();

    public virtual ICollection<CargoVehicle> CargoVehicles { get; set; } = new List<CargoVehicle>();

    public virtual ICollection<DistributionZone> DistributionZones { get; set; } = new List<DistributionZone>();

    public virtual ICollection<MerchantCargoHub> MerchantCargoHubs { get; set; } = new List<MerchantCargoHub>();
}
