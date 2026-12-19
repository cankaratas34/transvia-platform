using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class Merchant
{
    public int MerchantId { get; set; }

    public string MerchantName { get; set; } = null!;

    public string? Phone { get; set; }

    public int ZoneId { get; set; }

    public string? AddressLine { get; set; }

    public bool IsActive { get; set; }

    public int? SectorProfileId { get; set; }

    public string? TaxNumber { get; set; }

    public string? Email { get; set; }

    public string? Slug { get; set; }

    public bool? FoodModuleEnabled { get; set; }

    public virtual ICollection<ApiKey> ApiKeys { get; set; } = new List<ApiKey>();

    public virtual ICollection<CargoShipment> CargoShipments { get; set; } = new List<CargoShipment>();

    public virtual ICollection<CargoVehicle> CargoVehicles { get; set; } = new List<CargoVehicle>();

    public virtual ICollection<Invoice> Invoices { get; set; } = new List<Invoice>();

    public virtual ICollection<MerchantAddOn> MerchantAddOns { get; set; } = new List<MerchantAddOn>();

    public virtual ICollection<MerchantCargoHub> MerchantCargoHubs { get; set; } = new List<MerchantCargoHub>();

    public virtual ICollection<Order> Orders { get; set; } = new List<Order>();

    public virtual ICollection<Product> Products { get; set; } = new List<Product>();

    public virtual ICollection<Restaurant> Restaurants { get; set; } = new List<Restaurant>();

    public virtual SectorProfile? SectorProfile { get; set; }

    public virtual ICollection<Shipment> Shipments { get; set; } = new List<Shipment>();

    public virtual Subscription? Subscription { get; set; }

    public virtual ICollection<TransportUnit> TransportUnits { get; set; } = new List<TransportUnit>();

    public virtual ICollection<UsageCounter> UsageCounters { get; set; } = new List<UsageCounter>();

    public virtual ICollection<WebhookEndpoint> WebhookEndpoints { get; set; } = new List<WebhookEndpoint>();

    public virtual Zone Zone { get; set; } = null!;
}
