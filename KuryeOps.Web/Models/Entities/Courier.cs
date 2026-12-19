using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class Courier
{
    public int CourierId { get; set; }

    public string? UserId { get; set; }

    public string FullName { get; set; } = null!;

    public string Phone { get; set; } = null!;

    public int? VehicleId { get; set; }

    public int? HubId { get; set; }

    public int MaxActiveOrders { get; set; }

    public string Status { get; set; } = null!;

    public DateOnly HireDate { get; set; }

    public bool IsActive { get; set; }

    public virtual ICollection<CourierDocument> CourierDocuments { get; set; } = new List<CourierDocument>();

    public virtual ICollection<CourierLocation> CourierLocations { get; set; } = new List<CourierLocation>();

    public virtual ICollection<CourierShift> CourierShifts { get; set; } = new List<CourierShift>();

    public virtual ICollection<Delivery> Deliveries { get; set; } = new List<Delivery>();

    public virtual FoodCourier? FoodCourier { get; set; }

    public virtual ICollection<FuelLog> FuelLogs { get; set; } = new List<FuelLog>();

    public virtual Hub? Hub { get; set; }

    public virtual ICollection<Incident> Incidents { get; set; } = new List<Incident>();

    public virtual ICollection<RoutePlan> RoutePlans { get; set; } = new List<RoutePlan>();

    public virtual Vehicle? Vehicle { get; set; }

    public virtual ICollection<Zone> Zones { get; set; } = new List<Zone>();
}
