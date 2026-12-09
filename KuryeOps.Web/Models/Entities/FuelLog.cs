using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class FuelLog
{
    public int FuelLogId { get; set; }

    public int VehicleId { get; set; }

    public int? CourierId { get; set; }

    public DateOnly LogDate { get; set; }

    public decimal Liters { get; set; }

    public decimal TotalCost { get; set; }

    public int? OdometerKm { get; set; }

    public virtual Courier? Courier { get; set; }

    public virtual Vehicle Vehicle { get; set; } = null!;
}
