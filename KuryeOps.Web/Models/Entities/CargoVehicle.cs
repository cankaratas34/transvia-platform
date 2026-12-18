using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class CargoVehicle
{
    public int CargoVehicleId { get; set; }

    public string PlateNo { get; set; } = null!;

    public string VehicleKind { get; set; } = null!;

    public int CapacityKg { get; set; }

    public int? MerchantId { get; set; }

    public int? HomeHubId { get; set; }

    public string Status { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public virtual ICollection<CargoShipment> CargoShipments { get; set; } = new List<CargoShipment>();

    public virtual CargoHub? HomeHub { get; set; }

    public virtual Merchant? Merchant { get; set; }
}
