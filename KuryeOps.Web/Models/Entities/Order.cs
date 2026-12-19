using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class Order
{
    public int OrderId { get; set; }

    public string OrderNo { get; set; } = null!;

    public int CustomerId { get; set; }

    public int? MerchantId { get; set; }

    public int? HubId { get; set; }

    public int DeliveryAddressId { get; set; }

    public int PackageTypeId { get; set; }

    public int SlaPolicyId { get; set; }

    public int OrderStatusId { get; set; }

    public int? CouponId { get; set; }

    public decimal WeightKg { get; set; }

    public decimal DistanceKm { get; set; }

    public decimal DeliveryFee { get; set; }

    public decimal DiscountAmount { get; set; }

    public decimal TotalAmount { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? PromisedAt { get; set; }

    public string? Notes { get; set; }

    public string TrackingToken { get; set; } = null!;

    public string? ExternalRef { get; set; }

    public string? IdempotencyKey { get; set; }

    public byte[] RowVersion { get; set; } = null!;

    public string? RecipientPhone { get; set; }

    public virtual Coupon? Coupon { get; set; }

    public virtual Customer Customer { get; set; } = null!;

    public virtual ICollection<Delivery> Deliveries { get; set; } = new List<Delivery>();

    public virtual CustomerAddress DeliveryAddress { get; set; } = null!;

    public virtual DeliveryRescheduleRequest? DeliveryRescheduleRequest { get; set; }

    public virtual FoodOrder? FoodOrder { get; set; }

    public virtual Hub? Hub { get; set; }

    public virtual ICollection<Incident> Incidents { get; set; } = new List<Incident>();

    public virtual ICollection<Invoice> Invoices { get; set; } = new List<Invoice>();

    public virtual Merchant? Merchant { get; set; }

    public virtual ICollection<Notification> Notifications { get; set; } = new List<Notification>();

    public virtual ICollection<OrderItem> OrderItems { get; set; } = new List<OrderItem>();

    public virtual OrderStatus OrderStatus { get; set; } = null!;

    public virtual PackageType PackageType { get; set; } = null!;

    public virtual ICollection<Payment> Payments { get; set; } = new List<Payment>();

    public virtual ReturnRequest? ReturnRequest { get; set; }

    public virtual SlaPolicy SlaPolicy { get; set; } = null!;

    public virtual ICollection<WebhookDelivery> WebhookDeliveries { get; set; } = new List<WebhookDelivery>();
}
