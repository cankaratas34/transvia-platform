using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class VehicleType
{
    public int VehicleTypeId { get; set; }

    public string TypeName { get; set; } = null!;

    public decimal MaxLoadKg { get; set; }

    public decimal AvgSpeedKmh { get; set; }

    public virtual ICollection<Vehicle> Vehicles { get; set; } = new List<Vehicle>();
}
