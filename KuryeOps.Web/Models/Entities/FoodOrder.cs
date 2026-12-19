using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class FoodOrder
{
    public int FoodOrderId { get; set; }

    public string TrackingNo { get; set; } = null!;

    public int FoodCustomerId { get; set; }

    public int RestaurantId { get; set; }

    public string Status { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public DateTime? AcceptedAt { get; set; }

    public int? PrepMinutes { get; set; }

    public DateTime? PickedUpAt { get; set; }

    public DateTime? DeliveredAt { get; set; }

    public DateTime? CancelledAt { get; set; }

    public string? CancelReason { get; set; }

    public DateTime? PromisedAt { get; set; }

    public int FoodNeighborhoodId { get; set; }

    public string AddressLine { get; set; } = null!;

    public decimal Lat { get; set; }

    public decimal Lng { get; set; }

    public decimal TotalAmount { get; set; }

    public int? FoodCourierId { get; set; }

    public int? OrderId { get; set; }

    public virtual FoodCourier? FoodCourier { get; set; }

    public virtual FoodCustomer FoodCustomer { get; set; } = null!;

    public virtual FoodNeighborhood FoodNeighborhood { get; set; } = null!;

    public virtual ICollection<FoodOrderItem> FoodOrderItems { get; set; } = new List<FoodOrderItem>();

    public virtual Order? Order { get; set; }

    public virtual Restaurant Restaurant { get; set; } = null!;
}
