using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class VehicleMaintenance
{
    public int MaintenanceId { get; set; }

    public int VehicleId { get; set; }

    public DateOnly MaintenanceDate { get; set; }

    public string MaintenanceType { get; set; } = null!;

    public decimal Cost { get; set; }

    public string? Description { get; set; }

    public virtual Vehicle Vehicle { get; set; } = null!;
}
