using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class Vehicle
{
    public int VehicleId { get; set; }

    public int VehicleTypeId { get; set; }

    public int? HubId { get; set; }

    public string PlateNo { get; set; } = null!;

    public string? Brand { get; set; }

    public string? Model { get; set; }

    public string Status { get; set; } = null!;

    public virtual ICollection<Courier> Couriers { get; set; } = new List<Courier>();

    public virtual ICollection<FuelLog> FuelLogs { get; set; } = new List<FuelLog>();

    public virtual Hub? Hub { get; set; }

    public virtual ICollection<VehicleMaintenance> VehicleMaintenances { get; set; } = new List<VehicleMaintenance>();

    public virtual VehicleType VehicleType { get; set; } = null!;
}
