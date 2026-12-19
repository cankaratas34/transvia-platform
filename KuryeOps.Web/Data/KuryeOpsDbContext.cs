using System;
using System.Collections.Generic;
using KuryeOps.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Data;

public partial class KuryeOpsDbContext : DbContext
{
    public KuryeOpsDbContext(DbContextOptions<KuryeOpsDbContext> options)
        : base(options)
    {
    }

    public virtual DbSet<ApiKey> ApiKeys { get; set; }

    public virtual DbSet<AuditLog> AuditLogs { get; set; }

    public virtual DbSet<CargoCourierZone> CargoCourierZones { get; set; }

    public virtual DbSet<CargoEvent> CargoEvents { get; set; }

    public virtual DbSet<CargoHub> CargoHubs { get; set; }

    public virtual DbSet<CargoShipment> CargoShipments { get; set; }

    public virtual DbSet<CargoVehicle> CargoVehicles { get; set; }

    public virtual DbSet<Carrier> Carriers { get; set; }

    public virtual DbSet<Cart> Carts { get; set; }

    public virtual DbSet<CartItem> CartItems { get; set; }

    public virtual DbSet<Compensation> Compensations { get; set; }

    public virtual DbSet<Coupon> Coupons { get; set; }

    public virtual DbSet<Courier> Couriers { get; set; }

    public virtual DbSet<CourierDocument> CourierDocuments { get; set; }

    public virtual DbSet<CourierLocation> CourierLocations { get; set; }

    public virtual DbSet<CourierShift> CourierShifts { get; set; }

    public virtual DbSet<Customer> Customers { get; set; }

    public virtual DbSet<CustomerAddress> CustomerAddresses { get; set; }

    public virtual DbSet<Delivery> Deliveries { get; set; }

    public virtual DbSet<DeliveryEvent> DeliveryEvents { get; set; }

    public virtual DbSet<DeliveryRescheduleRequest> DeliveryRescheduleRequests { get; set; }

    public virtual DbSet<DistributionZone> DistributionZones { get; set; }

    public virtual DbSet<DistributionZoneArea> DistributionZoneAreas { get; set; }

    public virtual DbSet<FailureReason> FailureReasons { get; set; }

    public virtual DbSet<FoodCourier> FoodCouriers { get; set; }

    public virtual DbSet<FoodCustomer> FoodCustomers { get; set; }

    public virtual DbSet<FoodDistrict> FoodDistricts { get; set; }

    public virtual DbSet<FoodNeighborhood> FoodNeighborhoods { get; set; }

    public virtual DbSet<FoodOrder> FoodOrders { get; set; }

    public virtual DbSet<FoodOrderItem> FoodOrderItems { get; set; }

    public virtual DbSet<FuelLog> FuelLogs { get; set; }

    public virtual DbSet<Hub> Hubs { get; set; }

    public virtual DbSet<Incident> Incidents { get; set; }

    public virtual DbSet<IncidentType> IncidentTypes { get; set; }

    public virtual DbSet<Invoice> Invoices { get; set; }

    public virtual DbSet<Location> Locations { get; set; }

    public virtual DbSet<MenuItem> MenuItems { get; set; }

    public virtual DbSet<Merchant> Merchants { get; set; }

    public virtual DbSet<MerchantAddOn> MerchantAddOns { get; set; }

    public virtual DbSet<MerchantCargoHub> MerchantCargoHubs { get; set; }

    public virtual DbSet<MilestoneTemplate> MilestoneTemplates { get; set; }

    public virtual DbSet<Notification> Notifications { get; set; }

    public virtual DbSet<Order> Orders { get; set; }

    public virtual DbSet<OrderItem> OrderItems { get; set; }

    public virtual DbSet<OrderStatus> OrderStatuses { get; set; }

    public virtual DbSet<OrderStatusTransition> OrderStatusTransitions { get; set; }

    public virtual DbSet<PackageType> PackageTypes { get; set; }

    public virtual DbSet<Payment> Payments { get; set; }

    public virtual DbSet<PaymentMethod> PaymentMethods { get; set; }

    public virtual DbSet<Plan> Plans { get; set; }

    public virtual DbSet<PositionSnapshot> PositionSnapshots { get; set; }

    public virtual DbSet<PricingRule> PricingRules { get; set; }

    public virtual DbSet<Product> Products { get; set; }

    public virtual DbSet<ProductCategory> ProductCategories { get; set; }

    public virtual DbSet<QuoteRequest> QuoteRequests { get; set; }

    public virtual DbSet<Rating> Ratings { get; set; }

    public virtual DbSet<Restaurant> Restaurants { get; set; }

    public virtual DbSet<ReturnRequest> ReturnRequests { get; set; }

    public virtual DbSet<RoutePlan> RoutePlans { get; set; }

    public virtual DbSet<RouteStop> RouteStops { get; set; }

    public virtual DbSet<SectorProfile> SectorProfiles { get; set; }

    public virtual DbSet<ServiceHealthSample> ServiceHealthSamples { get; set; }

    public virtual DbSet<ServiceIncident> ServiceIncidents { get; set; }

    public virtual DbSet<Shift> Shifts { get; set; }

    public virtual DbSet<Shipment> Shipments { get; set; }

    public virtual DbSet<ShipmentCharge> ShipmentCharges { get; set; }

    public virtual DbSet<ShipmentDocument> ShipmentDocuments { get; set; }

    public virtual DbSet<ShipmentEquipment> ShipmentEquipments { get; set; }

    public virtual DbSet<ShipmentLeg> ShipmentLegs { get; set; }

    public virtual DbSet<ShipmentMilestone> ShipmentMilestones { get; set; }

    public virtual DbSet<SlaPolicy> SlaPolicies { get; set; }

    public virtual DbSet<Subscription> Subscriptions { get; set; }

    public virtual DbSet<TrafficSnapshot> TrafficSnapshots { get; set; }

    public virtual DbSet<TransportUnit> TransportUnits { get; set; }

    public virtual DbSet<UsageCounter> UsageCounters { get; set; }

    public virtual DbSet<Vehicle> Vehicles { get; set; }

    public virtual DbSet<VehicleMaintenance> VehicleMaintenances { get; set; }

    public virtual DbSet<VehicleType> VehicleTypes { get; set; }

    public virtual DbSet<VwCourierLoad> VwCourierLoads { get; set; }

    public virtual DbSet<VwDailyDeliveryStat> VwDailyDeliveryStats { get; set; }

    public virtual DbSet<VwOrderSummary> VwOrderSummaries { get; set; }

    public virtual DbSet<WebhookDelivery> WebhookDeliveries { get; set; }

    public virtual DbSet<WebhookEndpoint> WebhookEndpoints { get; set; }

    public virtual DbSet<Zone> Zones { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ApiKey>(entity =>
        {
            entity.HasIndex(e => e.KeyPrefix, "IX_ApiKeys_KeyPrefix");

            entity.HasIndex(e => e.MerchantId, "IX_ApiKeys_MerchantId");

            entity.HasIndex(e => e.KeyHash, "UQ_ApiKeys_KeyHash").IsUnique();

            entity.Property(e => e.CreatedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysdatetime())", "DF_ApiKeys_CreatedAt");
            entity.Property(e => e.IsActive).HasDefaultValue(true, "DF_ApiKeys_IsActive");
            entity.Property(e => e.KeyHash)
                .HasMaxLength(64)
                .IsUnicode(false)
                .IsFixedLength();
            entity.Property(e => e.KeyPrefix)
                .HasMaxLength(12)
                .IsUnicode(false);
            entity.Property(e => e.LastUsedAt).HasPrecision(0);
            entity.Property(e => e.Name).HasMaxLength(100);
            entity.Property(e => e.Scopes).HasMaxLength(200);

            entity.HasOne(d => d.Merchant).WithMany(p => p.ApiKeys)
                .HasForeignKey(d => d.MerchantId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_ApiKeys_Merchants");
        });

        modelBuilder.Entity<AuditLog>(entity =>
        {
            entity.HasIndex(e => e.CreatedAt, "IX_AuditLogs_CreatedAt");

            entity.Property(e => e.ActionName).HasMaxLength(60);
            entity.Property(e => e.CreatedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysdatetime())", "DF_AuditLogs_CreatedAt");
            entity.Property(e => e.Detail).HasMaxLength(500);
            entity.Property(e => e.EntityId).HasMaxLength(40);
            entity.Property(e => e.EntityName).HasMaxLength(60);
            entity.Property(e => e.UserId).HasMaxLength(450);
        });

        modelBuilder.Entity<CargoCourierZone>(entity =>
        {
            entity.HasIndex(e => new { e.UserId, e.DistributionZoneId }, "UQ_CargoCourierZones_UserZone").IsUnique();

            entity.Property(e => e.CourierName).HasMaxLength(80);
            entity.Property(e => e.IsActive).HasDefaultValue(true, "DF_CargoCourierZones_IsActive");

            entity.HasOne(d => d.DistributionZone).WithMany(p => p.CargoCourierZones)
                .HasForeignKey(d => d.DistributionZoneId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_CargoCourierZones_Zones");
        });

        modelBuilder.Entity<CargoEvent>(entity =>
        {
            entity.HasIndex(e => new { e.CargoShipmentId, e.CreatedAt }, "IX_CargoEvents_Shipment");

            entity.Property(e => e.ActorRole).HasMaxLength(30);
            entity.Property(e => e.CreatedAt).HasPrecision(0);
            entity.Property(e => e.CreatedBy).HasMaxLength(256);
            entity.Property(e => e.Note).HasMaxLength(200);
            entity.Property(e => e.Status)
                .HasMaxLength(16)
                .IsUnicode(false);

            entity.HasOne(d => d.CargoHub).WithMany(p => p.CargoEvents)
                .HasForeignKey(d => d.CargoHubId)
                .HasConstraintName("FK_CargoEvents_Hubs");

            entity.HasOne(d => d.CargoShipment).WithMany(p => p.CargoEvents)
                .HasForeignKey(d => d.CargoShipmentId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_CargoEvents_Shipments");
        });

        modelBuilder.Entity<CargoHub>(entity =>
        {
            entity.HasIndex(e => e.Code, "UQ_CargoHubs_Code").IsUnique();

            entity.Property(e => e.AddressLine).HasMaxLength(200);
            entity.Property(e => e.City).HasMaxLength(40);
            entity.Property(e => e.Code).HasMaxLength(12);
            entity.Property(e => e.District).HasMaxLength(40);
            entity.Property(e => e.HubName).HasMaxLength(80);
            entity.Property(e => e.IsActive).HasDefaultValue(true, "DF_CargoHubs_IsActive");
            entity.Property(e => e.Kind).HasMaxLength(10);
            entity.Property(e => e.Lat).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.Lon).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.OpeningHours).HasMaxLength(60);
            entity.Property(e => e.Phone).HasMaxLength(20);
        });

        modelBuilder.Entity<CargoShipment>(entity =>
        {
            entity.HasIndex(e => new { e.MerchantId, e.CreatedAt }, "IX_CargoShipments_Merchant_Created").IsDescending(false, true);

            entity.HasIndex(e => new { e.DistributionZoneId, e.Status }, "IX_CargoShipments_Zone_Status");

            entity.HasIndex(e => e.TrackingNo, "UQ_CargoShipments_TrackingNo").IsUnique();

            entity.HasIndex(e => e.TrackingToken, "UQ_CargoShipments_TrackingToken").IsUnique();

            entity.Property(e => e.AddressLine).HasMaxLength(200);
            entity.Property(e => e.CourierUserId).HasMaxLength(450);
            entity.Property(e => e.CreatedAt).HasPrecision(0);
            entity.Property(e => e.DeliveredAt).HasPrecision(0);
            entity.Property(e => e.Desi).HasColumnType("decimal(8, 2)");
            entity.Property(e => e.District).HasMaxLength(40);
            entity.Property(e => e.Lat).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.Lon).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.Neighbourhood).HasMaxLength(60);
            entity.Property(e => e.RecipientName).HasMaxLength(100);
            entity.Property(e => e.RecipientPhone).HasMaxLength(20);
            entity.Property(e => e.RowVersion)
                .IsRowVersion()
                .IsConcurrencyToken();
            entity.Property(e => e.SenderName).HasMaxLength(100);
            entity.Property(e => e.SenderPhone).HasMaxLength(20);
            entity.Property(e => e.Status)
                .HasMaxLength(16)
                .IsUnicode(false);
            entity.Property(e => e.TrackingNo).HasMaxLength(20);
            entity.Property(e => e.TrackingToken)
                .HasMaxLength(64)
                .IsUnicode(false);
            entity.Property(e => e.UpdatedAt).HasPrecision(0);
            entity.Property(e => e.WeightKg).HasColumnType("decimal(8, 2)");

            entity.HasOne(d => d.CargoVehicle).WithMany(p => p.CargoShipments)
                .HasForeignKey(d => d.CargoVehicleId)
                .HasConstraintName("FK_CargoShipments_CargoVehicles");

            entity.HasOne(d => d.DestinationHub).WithMany(p => p.CargoShipmentDestinationHubs)
                .HasForeignKey(d => d.DestinationHubId)
                .HasConstraintName("FK_CargoShipments_DestinationHub");

            entity.HasOne(d => d.DistributionZone).WithMany(p => p.CargoShipments)
                .HasForeignKey(d => d.DistributionZoneId)
                .HasConstraintName("FK_CargoShipments_Zone");

            entity.HasOne(d => d.Merchant).WithMany(p => p.CargoShipments)
                .HasForeignKey(d => d.MerchantId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_CargoShipments_Merchants");

            entity.HasOne(d => d.OriginHub).WithMany(p => p.CargoShipmentOriginHubs)
                .HasForeignKey(d => d.OriginHubId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_CargoShipments_OriginHub");
        });

        modelBuilder.Entity<CargoVehicle>(entity =>
        {
            entity.HasIndex(e => e.MerchantId, "IX_CargoVehicles_MerchantId");

            entity.HasIndex(e => e.PlateNo, "UQ_CargoVehicles_PlateNo").IsUnique();

            entity.Property(e => e.CreatedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysutcdatetime())", "DF_CargoVehicles_CreatedAt");
            entity.Property(e => e.PlateNo).HasMaxLength(16);
            entity.Property(e => e.Status)
                .HasMaxLength(20)
                .HasDefaultValue("Available", "DF_CargoVehicles_Status");
            entity.Property(e => e.VehicleKind).HasMaxLength(20);

            entity.HasOne(d => d.HomeHub).WithMany(p => p.CargoVehicles)
                .HasForeignKey(d => d.HomeHubId)
                .HasConstraintName("FK_CargoVehicles_CargoHubs");

            entity.HasOne(d => d.Merchant).WithMany(p => p.CargoVehicles)
                .HasForeignKey(d => d.MerchantId)
                .HasConstraintName("FK_CargoVehicles_Merchants");
        });

        modelBuilder.Entity<Carrier>(entity =>
        {
            entity.HasIndex(e => e.Code, "UQ_Carriers_Code").IsUnique();

            entity.Property(e => e.CarrierName).HasMaxLength(100);
            entity.Property(e => e.Code).HasMaxLength(10);
            entity.Property(e => e.Mode)
                .HasMaxLength(4)
                .IsUnicode(false);
        });

        modelBuilder.Entity<Cart>(entity =>
        {
            entity.HasIndex(e => e.CustomerId, "IX_Carts_CustomerId");

            entity.Property(e => e.CreatedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysdatetime())", "DF_Carts_CreatedAt");
            entity.Property(e => e.Status)
                .HasMaxLength(15)
                .HasDefaultValue("Open", "DF_Carts_Status");

            entity.HasOne(d => d.Customer).WithMany(p => p.Carts)
                .HasForeignKey(d => d.CustomerId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Carts_Customers");
        });

        modelBuilder.Entity<CartItem>(entity =>
        {
            entity.HasIndex(e => e.ProductId, "IX_CartItems_ProductId");

            entity.HasIndex(e => new { e.CartId, e.ProductId }, "UQ_CartItems_CartProduct").IsUnique();

            entity.Property(e => e.UnitPrice).HasColumnType("decimal(10, 2)");

            entity.HasOne(d => d.Cart).WithMany(p => p.CartItems)
                .HasForeignKey(d => d.CartId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_CartItems_Carts");

            entity.HasOne(d => d.Product).WithMany(p => p.CartItems)
                .HasForeignKey(d => d.ProductId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_CartItems_Products");
        });

        modelBuilder.Entity<Compensation>(entity =>
        {
            entity.HasIndex(e => e.CustomerId, "IX_Compensations_CustomerId");

            entity.HasIndex(e => e.IncidentId, "IX_Compensations_IncidentId");

            entity.Property(e => e.Amount).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.CreatedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysdatetime())", "DF_Compensations_CreatedAt");
            entity.Property(e => e.Status)
                .HasMaxLength(10)
                .HasDefaultValue("Pending", "DF_Compensations_Status");

            entity.HasOne(d => d.Customer).WithMany(p => p.Compensations)
                .HasForeignKey(d => d.CustomerId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Compensations_Customers");

            entity.HasOne(d => d.Incident).WithMany(p => p.Compensations)
                .HasForeignKey(d => d.IncidentId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Compensations_Incidents");
        });

        modelBuilder.Entity<Coupon>(entity =>
        {
            entity.HasIndex(e => e.Code, "UQ_Coupons_Code").IsUnique();

            entity.Property(e => e.Code).HasMaxLength(30);
            entity.Property(e => e.DiscountType).HasMaxLength(10);
            entity.Property(e => e.DiscountValue).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.IsActive).HasDefaultValue(true, "DF_Coupons_IsActive");
            entity.Property(e => e.MaxUses).HasDefaultValue(100, "DF_Coupons_MaxUses");
        });

        modelBuilder.Entity<Courier>(entity =>
        {
            entity.HasIndex(e => e.HubId, "IX_Couriers_HubId");

            entity.HasIndex(e => e.Status, "IX_Couriers_Status");

            entity.HasIndex(e => e.VehicleId, "IX_Couriers_VehicleId");

            entity.Property(e => e.FullName).HasMaxLength(100);
            entity.Property(e => e.HireDate).HasDefaultValueSql("(sysdatetime())", "DF_Couriers_HireDate");
            entity.Property(e => e.IsActive).HasDefaultValue(true, "DF_Couriers_IsActive");
            entity.Property(e => e.MaxActiveOrders).HasDefaultValue(4, "DF_Couriers_MaxActive");
            entity.Property(e => e.Phone).HasMaxLength(20);
            entity.Property(e => e.Status)
                .HasMaxLength(20)
                .HasDefaultValue("Offline", "DF_Couriers_Status");
            entity.Property(e => e.UserId).HasMaxLength(450);

            entity.HasOne(d => d.Hub).WithMany(p => p.Couriers)
                .HasForeignKey(d => d.HubId)
                .HasConstraintName("FK_Couriers_Hubs");

            entity.HasOne(d => d.Vehicle).WithMany(p => p.Couriers)
                .HasForeignKey(d => d.VehicleId)
                .HasConstraintName("FK_Couriers_Vehicles");

            entity.HasMany(d => d.Zones).WithMany(p => p.Couriers)
                .UsingEntity<Dictionary<string, object>>(
                    "CourierZone",
                    r => r.HasOne<Zone>().WithMany()
                        .HasForeignKey("ZoneId")
                        .OnDelete(DeleteBehavior.ClientSetNull)
                        .HasConstraintName("FK_CourierZones_Zones"),
                    l => l.HasOne<Courier>().WithMany()
                        .HasForeignKey("CourierId")
                        .OnDelete(DeleteBehavior.ClientSetNull)
                        .HasConstraintName("FK_CourierZones_Couriers"),
                    j =>
                    {
                        j.HasKey("CourierId", "ZoneId");
                        j.ToTable("CourierZones");
                        j.HasIndex(new[] { "ZoneId" }, "IX_CourierZones_ZoneId");
                    });
        });

        modelBuilder.Entity<CourierDocument>(entity =>
        {
            entity.HasIndex(e => e.CourierId, "IX_CourierDocuments_CourierId");

            entity.Property(e => e.ContentType).HasMaxLength(100);
            entity.Property(e => e.DocumentNo).HasMaxLength(40);
            entity.Property(e => e.DocumentType).HasMaxLength(40);
            entity.Property(e => e.OriginalFileName).HasMaxLength(260);
            entity.Property(e => e.Status)
                .HasMaxLength(10)
                .HasDefaultValue("Valid", "DF_CourierDocuments_Status");
            entity.Property(e => e.StoredFileName).HasMaxLength(100);
            entity.Property(e => e.UploadedAt).HasPrecision(0);

            entity.HasOne(d => d.Courier).WithMany(p => p.CourierDocuments)
                .HasForeignKey(d => d.CourierId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_CourierDocuments_Couriers");
        });

        modelBuilder.Entity<CourierLocation>(entity =>
        {
            entity.HasIndex(e => new { e.CourierId, e.RecordedAt }, "IX_CourierLocations_CourierTime");

            entity.Property(e => e.Lat).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.Lng).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.RecordedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysdatetime())", "DF_CourierLocations_RecordedAt");
            entity.Property(e => e.SpeedKmh).HasColumnType("decimal(5, 1)");

            entity.HasOne(d => d.Courier).WithMany(p => p.CourierLocations)
                .HasForeignKey(d => d.CourierId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_CourierLocations_Couriers");
        });

        modelBuilder.Entity<CourierShift>(entity =>
        {
            entity.HasIndex(e => e.ShiftDate, "IX_CourierShifts_Date");

            entity.HasIndex(e => e.ShiftId, "IX_CourierShifts_ShiftId");

            entity.HasIndex(e => new { e.CourierId, e.ShiftId, e.ShiftDate }, "UQ_CourierShifts").IsUnique();

            entity.HasOne(d => d.Courier).WithMany(p => p.CourierShifts)
                .HasForeignKey(d => d.CourierId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_CourierShifts_Couriers");

            entity.HasOne(d => d.Shift).WithMany(p => p.CourierShifts)
                .HasForeignKey(d => d.ShiftId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_CourierShifts_Shifts");
        });

        modelBuilder.Entity<Customer>(entity =>
        {
            entity.HasIndex(e => e.Phone, "IX_Customers_Phone");

            entity.HasIndex(e => e.Email, "UX_Customers_Email")
                .IsUnique()
                .HasFilter("([Email] IS NOT NULL)");

            entity.Property(e => e.CreatedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysdatetime())", "DF_Customers_CreatedAt");
            entity.Property(e => e.CustomerType)
                .HasMaxLength(15)
                .HasDefaultValue("Individual", "DF_Customers_Type");
            entity.Property(e => e.Email).HasMaxLength(150);
            entity.Property(e => e.FullName).HasMaxLength(100);
            entity.Property(e => e.Phone).HasMaxLength(20);
            entity.Property(e => e.UserId).HasMaxLength(450);
        });

        modelBuilder.Entity<CustomerAddress>(entity =>
        {
            entity.HasKey(e => e.AddressId);

            entity.HasIndex(e => e.CustomerId, "IX_CustomerAddresses_CustomerId");

            entity.HasIndex(e => e.ZoneId, "IX_CustomerAddresses_ZoneId");

            entity.Property(e => e.AddressLine).HasMaxLength(250);
            entity.Property(e => e.Lat).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.Lng).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.Title).HasMaxLength(50);

            entity.HasOne(d => d.Customer).WithMany(p => p.CustomerAddresses)
                .HasForeignKey(d => d.CustomerId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_CustomerAddresses_Customers");

            entity.HasOne(d => d.Zone).WithMany(p => p.CustomerAddresses)
                .HasForeignKey(d => d.ZoneId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_CustomerAddresses_Zones");
        });

        modelBuilder.Entity<Delivery>(entity =>
        {
            entity.HasIndex(e => e.CourierId, "IX_Deliveries_CourierId");

            entity.HasIndex(e => new { e.CourierId, e.Status }, "IX_Deliveries_Courier_Status");

            entity.HasIndex(e => e.FailureReasonId, "IX_Deliveries_FailureReasonId");

            entity.HasIndex(e => e.OrderId, "IX_Deliveries_OrderId");

            entity.HasIndex(e => new { e.OrderId, e.DeliveryId }, "IX_Deliveries_Order_Latest").IsDescending(false, true);

            entity.HasIndex(e => e.Status, "IX_Deliveries_Status");

            entity.Property(e => e.AssignedAt).HasPrecision(0);
            entity.Property(e => e.DeliveredAt).HasPrecision(0);
            entity.Property(e => e.Note).HasMaxLength(300);
            entity.Property(e => e.PickedUpAt).HasPrecision(0);
            entity.Property(e => e.Status)
                .HasMaxLength(15)
                .HasDefaultValue("Created", "DF_Deliveries_Status");
            entity.Property(e => e.TrafficFactor).HasColumnType("decimal(4, 2)");

            entity.HasOne(d => d.Courier).WithMany(p => p.Deliveries)
                .HasForeignKey(d => d.CourierId)
                .HasConstraintName("FK_Deliveries_Couriers");

            entity.HasOne(d => d.FailureReason).WithMany(p => p.Deliveries)
                .HasForeignKey(d => d.FailureReasonId)
                .HasConstraintName("FK_Deliveries_FailureReasons");

            entity.HasOne(d => d.Order).WithMany(p => p.Deliveries)
                .HasForeignKey(d => d.OrderId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Deliveries_Orders");
        });

        modelBuilder.Entity<DeliveryEvent>(entity =>
        {
            entity.HasIndex(e => e.CreatedAt, "IX_DeliveryEvents_CreatedAt");

            entity.HasIndex(e => e.DeliveryId, "IX_DeliveryEvents_DeliveryId");

            entity.Property(e => e.CreatedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysdatetime())", "DF_DeliveryEvents_CreatedAt");
            entity.Property(e => e.CreatedBy).HasMaxLength(100);
            entity.Property(e => e.Lat).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.Lng).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.NewStatus).HasMaxLength(15);
            entity.Property(e => e.Note).HasMaxLength(300);
            entity.Property(e => e.OldStatus).HasMaxLength(15);

            entity.HasOne(d => d.Delivery).WithMany(p => p.DeliveryEvents)
                .HasForeignKey(d => d.DeliveryId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_DeliveryEvents_Deliveries");
        });

        modelBuilder.Entity<DeliveryRescheduleRequest>(entity =>
        {
            entity.HasIndex(e => e.OrderId, "UX_DeliveryRescheduleRequests_Pending")
                .IsUnique()
                .HasFilter("([Status]=N'Pending')");

            entity.Property(e => e.CreatedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysutcdatetime())", "DF_DeliveryRescheduleRequests_CreatedAt");
            entity.Property(e => e.DecidedAt).HasPrecision(0);
            entity.Property(e => e.DecidedBy).HasMaxLength(256);
            entity.Property(e => e.Note).HasMaxLength(500);
            entity.Property(e => e.ReasonCode).HasMaxLength(20);
            entity.Property(e => e.RejectReason).HasMaxLength(300);
            entity.Property(e => e.Status)
                .HasMaxLength(12)
                .HasDefaultValue("Pending", "DF_DeliveryRescheduleRequests_Status");
            entity.Property(e => e.WindowEnd).HasPrecision(0);
            entity.Property(e => e.WindowStart).HasPrecision(0);

            entity.HasOne(d => d.Order).WithOne(p => p.DeliveryRescheduleRequest)
                .HasForeignKey<DeliveryRescheduleRequest>(d => d.OrderId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_DeliveryRescheduleRequests_Orders");
        });

        modelBuilder.Entity<DistributionZone>(entity =>
        {
            entity.HasIndex(e => e.Code, "UQ_DistributionZones_Code").IsUnique();

            entity.Property(e => e.Code).HasMaxLength(12);
            entity.Property(e => e.District).HasMaxLength(40);
            entity.Property(e => e.IsActive).HasDefaultValue(true, "DF_DistributionZones_IsActive");
            entity.Property(e => e.ZoneName).HasMaxLength(80);

            entity.HasOne(d => d.CargoHub).WithMany(p => p.DistributionZones)
                .HasForeignKey(d => d.CargoHubId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_DistributionZones_CargoHubs");
        });

        modelBuilder.Entity<DistributionZoneArea>(entity =>
        {
            entity.HasIndex(e => new { e.District, e.Neighbourhood }, "UQ_DistributionZoneAreas_Place").IsUnique();

            entity.Property(e => e.CenterLat).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.CenterLon).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.District).HasMaxLength(40);
            entity.Property(e => e.Neighbourhood).HasMaxLength(60);

            entity.HasOne(d => d.DistributionZone).WithMany(p => p.DistributionZoneAreas)
                .HasForeignKey(d => d.DistributionZoneId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_DistributionZoneAreas_Zones");
        });

        modelBuilder.Entity<FailureReason>(entity =>
        {
            entity.HasIndex(e => e.ReasonName, "UQ_FailureReasons_Name").IsUnique();

            entity.Property(e => e.ReasonName).HasMaxLength(100);
        });

        modelBuilder.Entity<FoodCourier>(entity =>
        {
            entity.HasIndex(e => e.Code, "UQ_FoodCouriers_Code").IsUnique();

            entity.HasIndex(e => e.CourierId, "UQ_FoodCouriers_Courier").IsUnique();

            entity.Property(e => e.Code).HasMaxLength(20);
            entity.Property(e => e.Side).HasMaxLength(10);
            entity.Property(e => e.StartLat).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.StartLng).HasColumnType("decimal(9, 6)");

            entity.HasOne(d => d.Courier).WithOne(p => p.FoodCourier)
                .HasForeignKey<FoodCourier>(d => d.CourierId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_FoodCouriers_Couriers");
        });

        modelBuilder.Entity<FoodCustomer>(entity =>
        {
            entity.HasIndex(e => e.Email, "UQ_FoodCustomers_Email").IsUnique();

            entity.Property(e => e.AddressLine).HasMaxLength(250);
            entity.Property(e => e.CreatedAt).HasPrecision(0);
            entity.Property(e => e.Email).HasMaxLength(256);
            entity.Property(e => e.FullName).HasMaxLength(100);
            entity.Property(e => e.Phone).HasMaxLength(30);

            entity.HasOne(d => d.FoodNeighborhood).WithMany(p => p.FoodCustomers)
                .HasForeignKey(d => d.FoodNeighborhoodId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_FoodCustomers_Neighborhoods");
        });

        modelBuilder.Entity<FoodDistrict>(entity =>
        {
            entity.HasIndex(e => e.DistrictName, "UQ_FoodDistricts_Name").IsUnique();

            entity.Property(e => e.DistrictName).HasMaxLength(60);
            entity.Property(e => e.Lat).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.Lng).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.Side).HasMaxLength(10);
        });

        modelBuilder.Entity<FoodNeighborhood>(entity =>
        {
            entity.HasIndex(e => new { e.FoodDistrictId, e.NeighborhoodName }, "UQ_FoodNeighborhoods").IsUnique();

            entity.Property(e => e.Lat).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.Lng).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.NeighborhoodName).HasMaxLength(60);

            entity.HasOne(d => d.FoodDistrict).WithMany(p => p.FoodNeighborhoods)
                .HasForeignKey(d => d.FoodDistrictId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_FoodNeighborhoods_Districts");
        });

        modelBuilder.Entity<FoodOrder>(entity =>
        {
            entity.HasIndex(e => new { e.FoodCustomerId, e.CreatedAt }, "IX_FoodOrders_Customer");

            entity.HasIndex(e => new { e.RestaurantId, e.Status, e.CreatedAt }, "IX_FoodOrders_Restaurant_Status");

            entity.HasIndex(e => e.TrackingNo, "UQ_FoodOrders_TrackingNo").IsUnique();

            entity.HasIndex(e => e.OrderId, "UX_FoodOrders_OrderId")
                .IsUnique()
                .HasFilter("([OrderId] IS NOT NULL)");

            entity.Property(e => e.AcceptedAt).HasPrecision(0);
            entity.Property(e => e.AddressLine).HasMaxLength(250);
            entity.Property(e => e.CancelReason).HasMaxLength(200);
            entity.Property(e => e.CancelledAt).HasPrecision(0);
            entity.Property(e => e.CreatedAt).HasPrecision(0);
            entity.Property(e => e.DeliveredAt).HasPrecision(0);
            entity.Property(e => e.Lat).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.Lng).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.PickedUpAt).HasPrecision(0);
            entity.Property(e => e.PromisedAt).HasPrecision(0);
            entity.Property(e => e.Status).HasMaxLength(20);
            entity.Property(e => e.TotalAmount).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.TrackingNo).HasMaxLength(20);

            entity.HasOne(d => d.FoodCourier).WithMany(p => p.FoodOrders)
                .HasForeignKey(d => d.FoodCourierId)
                .HasConstraintName("FK_FoodOrders_FoodCouriers");

            entity.HasOne(d => d.FoodCustomer).WithMany(p => p.FoodOrders)
                .HasForeignKey(d => d.FoodCustomerId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_FoodOrders_Customers");

            entity.HasOne(d => d.FoodNeighborhood).WithMany(p => p.FoodOrders)
                .HasForeignKey(d => d.FoodNeighborhoodId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_FoodOrders_Neighborhoods");

            entity.HasOne(d => d.Order).WithOne(p => p.FoodOrder)
                .HasForeignKey<FoodOrder>(d => d.OrderId)
                .HasConstraintName("FK_FoodOrders_Orders");

            entity.HasOne(d => d.Restaurant).WithMany(p => p.FoodOrders)
                .HasForeignKey(d => d.RestaurantId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_FoodOrders_Restaurants");
        });

        modelBuilder.Entity<FoodOrderItem>(entity =>
        {
            entity.Property(e => e.ItemName).HasMaxLength(100);
            entity.Property(e => e.UnitPrice).HasColumnType("decimal(10, 2)");

            entity.HasOne(d => d.FoodOrder).WithMany(p => p.FoodOrderItems)
                .HasForeignKey(d => d.FoodOrderId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_FoodOrderItems_FoodOrders");
        });

        modelBuilder.Entity<FuelLog>(entity =>
        {
            entity.HasIndex(e => e.CourierId, "IX_FuelLogs_CourierId");

            entity.HasIndex(e => e.VehicleId, "IX_FuelLogs_VehicleId");

            entity.Property(e => e.Liters).HasColumnType("decimal(8, 2)");
            entity.Property(e => e.TotalCost).HasColumnType("decimal(10, 2)");

            entity.HasOne(d => d.Courier).WithMany(p => p.FuelLogs)
                .HasForeignKey(d => d.CourierId)
                .HasConstraintName("FK_FuelLogs_Couriers");

            entity.HasOne(d => d.Vehicle).WithMany(p => p.FuelLogs)
                .HasForeignKey(d => d.VehicleId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_FuelLogs_Vehicles");
        });

        modelBuilder.Entity<Hub>(entity =>
        {
            entity.HasIndex(e => e.ZoneId, "IX_Hubs_ZoneId");

            entity.HasIndex(e => e.HubName, "UQ_Hubs_HubName").IsUnique();

            entity.Property(e => e.AddressLine).HasMaxLength(250);
            entity.Property(e => e.HubName).HasMaxLength(80);
            entity.Property(e => e.IsActive).HasDefaultValue(true, "DF_Hubs_IsActive");
            entity.Property(e => e.Lat).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.Lng).HasColumnType("decimal(9, 6)");

            entity.HasOne(d => d.Zone).WithMany(p => p.Hubs)
                .HasForeignKey(d => d.ZoneId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Hubs_Zones");
        });

        modelBuilder.Entity<Incident>(entity =>
        {
            entity.HasIndex(e => e.CourierId, "IX_Incidents_CourierId");

            entity.HasIndex(e => e.DeliveryId, "IX_Incidents_DeliveryId");

            entity.HasIndex(e => e.IncidentTypeId, "IX_Incidents_IncidentTypeId");

            entity.HasIndex(e => e.OrderId, "IX_Incidents_OrderId");

            entity.Property(e => e.CreatedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysdatetime())", "DF_Incidents_CreatedAt");
            entity.Property(e => e.Description).HasMaxLength(500);
            entity.Property(e => e.ResolvedAt).HasPrecision(0);
            entity.Property(e => e.Severity)
                .HasMaxLength(10)
                .HasDefaultValue("Medium", "DF_Incidents_Severity");
            entity.Property(e => e.Status)
                .HasMaxLength(15)
                .HasDefaultValue("Open", "DF_Incidents_Status");

            entity.HasOne(d => d.Courier).WithMany(p => p.Incidents)
                .HasForeignKey(d => d.CourierId)
                .HasConstraintName("FK_Incidents_Couriers");

            entity.HasOne(d => d.Delivery).WithMany(p => p.Incidents)
                .HasForeignKey(d => d.DeliveryId)
                .HasConstraintName("FK_Incidents_Deliveries");

            entity.HasOne(d => d.IncidentType).WithMany(p => p.Incidents)
                .HasForeignKey(d => d.IncidentTypeId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Incidents_IncidentTypes");

            entity.HasOne(d => d.Order).WithMany(p => p.Incidents)
                .HasForeignKey(d => d.OrderId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Incidents_Orders");
        });

        modelBuilder.Entity<IncidentType>(entity =>
        {
            entity.HasIndex(e => e.TypeName, "UQ_IncidentTypes_Name").IsUnique();

            entity.HasIndex(e => e.Code, "UX_IncidentTypes_Code")
                .IsUnique()
                .HasFilter("([Code] IS NOT NULL)");

            entity.Property(e => e.Code).HasMaxLength(30);
            entity.Property(e => e.TypeName).HasMaxLength(60);
        });

        modelBuilder.Entity<Invoice>(entity =>
        {
            entity.HasIndex(e => e.OrderId, "IX_Invoices_OrderId");

            entity.HasIndex(e => e.InvoiceNo, "UQ_Invoices_InvoiceNo").IsUnique();

            entity.HasIndex(e => new { e.MerchantId, e.PeriodStart }, "UX_Invoices_MerchantPeriod")
                .IsUnique()
                .HasFilter("([MerchantId] IS NOT NULL AND [PeriodStart] IS NOT NULL)");

            entity.Property(e => e.Currency)
                .HasMaxLength(3)
                .HasDefaultValue("TRY", "DF_Invoices_Currency");
            entity.Property(e => e.InvoiceNo).HasMaxLength(25);
            entity.Property(e => e.IssueDate).HasDefaultValueSql("(sysdatetime())", "DF_Invoices_IssueDate");
            entity.Property(e => e.Subtotal).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.TaxAmount).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.Total).HasColumnType("decimal(10, 2)");

            entity.HasOne(d => d.Merchant).WithMany(p => p.Invoices)
                .HasForeignKey(d => d.MerchantId)
                .HasConstraintName("FK_Invoices_Merchants");

            entity.HasOne(d => d.Order).WithMany(p => p.Invoices)
                .HasForeignKey(d => d.OrderId)
                .HasConstraintName("FK_Invoices_Orders");
        });

        modelBuilder.Entity<Location>(entity =>
        {
            entity.HasIndex(e => e.Code, "UQ_Locations_Code").IsUnique();

            entity.Property(e => e.Code).HasMaxLength(10);
            entity.Property(e => e.Country)
                .HasMaxLength(2)
                .IsUnicode(false)
                .IsFixedLength();
            entity.Property(e => e.GeofenceKm).HasColumnType("decimal(6, 1)");
            entity.Property(e => e.Kind).HasMaxLength(10);
            entity.Property(e => e.Lat).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.LocationName).HasMaxLength(80);
            entity.Property(e => e.Lon).HasColumnType("decimal(9, 6)");
        });

        modelBuilder.Entity<MenuItem>(entity =>
        {
            entity.HasIndex(e => new { e.RestaurantId, e.ItemName }, "UQ_MenuItems").IsUnique();

            entity.Property(e => e.IsActive).HasDefaultValue(true, "DF_MenuItems_IsActive");
            entity.Property(e => e.ItemName).HasMaxLength(100);
            entity.Property(e => e.Price).HasColumnType("decimal(10, 2)");

            entity.HasOne(d => d.Restaurant).WithMany(p => p.MenuItems)
                .HasForeignKey(d => d.RestaurantId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_MenuItems_Restaurants");
        });

        modelBuilder.Entity<Merchant>(entity =>
        {
            entity.HasIndex(e => e.ZoneId, "IX_Merchants_ZoneId");

            entity.HasIndex(e => e.MerchantName, "UQ_Merchants_Name").IsUnique();

            entity.HasIndex(e => e.Slug, "UX_Merchants_Slug")
                .IsUnique()
                .HasFilter("([Slug] IS NOT NULL)");

            entity.Property(e => e.AddressLine).HasMaxLength(250);
            entity.Property(e => e.Email).HasMaxLength(256);
            entity.Property(e => e.IsActive).HasDefaultValue(true, "DF_Merchants_IsActive");
            entity.Property(e => e.MerchantName).HasMaxLength(120);
            entity.Property(e => e.Phone).HasMaxLength(20);
            entity.Property(e => e.Slug).HasMaxLength(60);
            entity.Property(e => e.TaxNumber).HasMaxLength(20);

            entity.HasOne(d => d.SectorProfile).WithMany(p => p.Merchants)
                .HasForeignKey(d => d.SectorProfileId)
                .HasConstraintName("FK_Merchants_SectorProfiles");

            entity.HasOne(d => d.Zone).WithMany(p => p.Merchants)
                .HasForeignKey(d => d.ZoneId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Merchants_Zones");
        });

        modelBuilder.Entity<MerchantAddOn>(entity =>
        {
            entity.HasIndex(e => new { e.MerchantId, e.AddOnCode }, "UQ_MerchantAddOns").IsUnique();

            entity.Property(e => e.AddOnCode).HasMaxLength(40);
            entity.Property(e => e.ChangedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysdatetime())", "DF_MerchantAddOns_ChangedAt");
            entity.Property(e => e.ChangedBy).HasMaxLength(450);

            entity.HasOne(d => d.Merchant).WithMany(p => p.MerchantAddOns)
                .HasForeignKey(d => d.MerchantId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_MerchantAddOns_Merchants");
        });

        modelBuilder.Entity<MerchantCargoHub>(entity =>
        {
            entity.HasIndex(e => new { e.MerchantId, e.CargoHubId }, "UQ_MerchantCargoHubs").IsUnique();

            entity.Property(e => e.ContractedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysutcdatetime())", "DF_MerchantCargoHubs_ContractedAt");

            entity.HasOne(d => d.CargoHub).WithMany(p => p.MerchantCargoHubs)
                .HasForeignKey(d => d.CargoHubId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_MerchantCargoHubs_CargoHubs");

            entity.HasOne(d => d.Merchant).WithMany(p => p.MerchantCargoHubs)
                .HasForeignKey(d => d.MerchantId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_MerchantCargoHubs_Merchants");
        });

        modelBuilder.Entity<MilestoneTemplate>(entity =>
        {
            entity.HasIndex(e => new { e.Mode, e.Code }, "UQ_MilestoneTemplates_ModeCode").IsUnique();

            entity.HasIndex(e => new { e.Mode, e.Seq }, "UQ_MilestoneTemplates_ModeSeq").IsUnique();

            entity.Property(e => e.AutoLocationCode).HasMaxLength(10);
            entity.Property(e => e.AutoRule).HasMaxLength(16);
            entity.Property(e => e.ButtonTr).HasMaxLength(60);
            entity.Property(e => e.Code)
                .HasMaxLength(8)
                .IsUnicode(false);
            entity.Property(e => e.Effect)
                .HasMaxLength(12)
                .HasDefaultValue("None", "DF_MilestoneTemplates_Effect");
            entity.Property(e => e.Mode)
                .HasMaxLength(4)
                .IsUnicode(false);
            entity.Property(e => e.NameTr).HasMaxLength(80);
            entity.Property(e => e.Source).HasMaxLength(8);
        });

        modelBuilder.Entity<Notification>(entity =>
        {
            entity.HasIndex(e => e.CreatedAt, "IX_Notifications_CreatedAt");

            entity.HasIndex(e => e.OrderId, "IX_Notifications_OrderId");

            entity.HasIndex(e => e.UserId, "IX_Notifications_UserId");

            entity.Property(e => e.Body).HasMaxLength(400);
            entity.Property(e => e.Channel)
                .HasMaxLength(10)
                .HasDefaultValue("InApp", "DF_Notifications_Channel");
            entity.Property(e => e.CreatedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysdatetime())", "DF_Notifications_CreatedAt");
            entity.Property(e => e.DeliveryStatus)
                .HasMaxLength(20)
                .HasDefaultValue("Simüle", "DF_Notifications_DeliveryStatus");
            entity.Property(e => e.Recipient).HasMaxLength(150);
            entity.Property(e => e.Title).HasMaxLength(120);

            entity.HasOne(d => d.Order).WithMany(p => p.Notifications)
                .HasForeignKey(d => d.OrderId)
                .HasConstraintName("FK_Notifications_Orders");
        });

        modelBuilder.Entity<Order>(entity =>
        {
            entity.HasIndex(e => e.CouponId, "IX_Orders_CouponId");

            entity.HasIndex(e => e.CreatedAt, "IX_Orders_CreatedAt");

            entity.HasIndex(e => e.CustomerId, "IX_Orders_CustomerId");

            entity.HasIndex(e => e.DeliveryAddressId, "IX_Orders_DeliveryAddressId");

            entity.HasIndex(e => e.HubId, "IX_Orders_HubId");

            entity.HasIndex(e => e.MerchantId, "IX_Orders_MerchantId");

            entity.HasIndex(e => new { e.MerchantId, e.ExternalRef }, "IX_Orders_Merchant_ExternalRef");

            entity.HasIndex(e => e.OrderStatusId, "IX_Orders_OrderStatusId");

            entity.HasIndex(e => e.PackageTypeId, "IX_Orders_PackageTypeId");

            entity.HasIndex(e => e.SlaPolicyId, "IX_Orders_SlaPolicyId");

            entity.HasIndex(e => e.OrderNo, "UQ_Orders_OrderNo").IsUnique();

            entity.HasIndex(e => new { e.MerchantId, e.IdempotencyKey }, "UX_Orders_Merchant_Idempotency")
                .IsUnique()
                .HasFilter("([IdempotencyKey] IS NOT NULL)");

            entity.HasIndex(e => e.TrackingToken, "UX_Orders_TrackingToken").IsUnique();

            entity.Property(e => e.CreatedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysdatetime())", "DF_Orders_CreatedAt");
            entity.Property(e => e.DeliveryFee).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.DiscountAmount).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.DistanceKm).HasColumnType("decimal(8, 2)");
            entity.Property(e => e.ExternalRef).HasMaxLength(100);
            entity.Property(e => e.IdempotencyKey).HasMaxLength(100);
            entity.Property(e => e.Notes).HasMaxLength(500);
            entity.Property(e => e.OrderNo).HasMaxLength(20);
            entity.Property(e => e.OrderStatusId).HasDefaultValue(1, "DF_Orders_Status");
            entity.Property(e => e.PromisedAt).HasPrecision(0);
            entity.Property(e => e.RecipientPhone).HasMaxLength(30);
            entity.Property(e => e.RowVersion)
                .IsRowVersion()
                .IsConcurrencyToken();
            entity.Property(e => e.TotalAmount).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.TrackingToken)
                .HasMaxLength(64)
                .IsUnicode(false);
            entity.Property(e => e.WeightKg)
                .HasDefaultValue(0.5m, "DF_Orders_Weight")
                .HasColumnType("decimal(8, 2)");

            entity.HasOne(d => d.Coupon).WithMany(p => p.Orders)
                .HasForeignKey(d => d.CouponId)
                .HasConstraintName("FK_Orders_Coupons");

            entity.HasOne(d => d.Customer).WithMany(p => p.Orders)
                .HasForeignKey(d => d.CustomerId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Orders_Customers");

            entity.HasOne(d => d.DeliveryAddress).WithMany(p => p.Orders)
                .HasForeignKey(d => d.DeliveryAddressId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Orders_Addresses");

            entity.HasOne(d => d.Hub).WithMany(p => p.Orders)
                .HasForeignKey(d => d.HubId)
                .HasConstraintName("FK_Orders_Hubs");

            entity.HasOne(d => d.Merchant).WithMany(p => p.Orders)
                .HasForeignKey(d => d.MerchantId)
                .HasConstraintName("FK_Orders_Merchants");

            entity.HasOne(d => d.OrderStatus).WithMany(p => p.Orders)
                .HasForeignKey(d => d.OrderStatusId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Orders_OrderStatuses");

            entity.HasOne(d => d.PackageType).WithMany(p => p.Orders)
                .HasForeignKey(d => d.PackageTypeId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Orders_PackageTypes");

            entity.HasOne(d => d.SlaPolicy).WithMany(p => p.Orders)
                .HasForeignKey(d => d.SlaPolicyId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Orders_SlaPolicies");
        });

        modelBuilder.Entity<OrderItem>(entity =>
        {
            entity.HasIndex(e => e.OrderId, "IX_OrderItems_OrderId");

            entity.HasIndex(e => e.ProductId, "IX_OrderItems_ProductId");

            entity.Property(e => e.ItemName).HasMaxLength(120);
            entity.Property(e => e.UnitPrice).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.WeightKg)
                .HasDefaultValue(0.5m, "DF_OrderItems_Weight")
                .HasColumnType("decimal(8, 2)");

            entity.HasOne(d => d.Order).WithMany(p => p.OrderItems)
                .HasForeignKey(d => d.OrderId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_OrderItems_Orders");

            entity.HasOne(d => d.Product).WithMany(p => p.OrderItems)
                .HasForeignKey(d => d.ProductId)
                .HasConstraintName("FK_OrderItems_Products");
        });

        modelBuilder.Entity<OrderStatus>(entity =>
        {
            entity.HasIndex(e => e.Code, "UQ_OrderStatuses_Code").IsUnique();

            entity.Property(e => e.Code).HasMaxLength(20);
            entity.Property(e => e.StatusName).HasMaxLength(50);
        });

        modelBuilder.Entity<OrderStatusTransition>(entity =>
        {
            entity.HasIndex(e => new { e.SectorProfileId, e.FromStatusId, e.ToStatusId, e.AllowedRole }, "UQ_OrderStatusTransitions").IsUnique();

            entity.Property(e => e.AllowedRole).HasMaxLength(30);

            entity.HasOne(d => d.FromStatus).WithMany(p => p.OrderStatusTransitionFromStatuses)
                .HasForeignKey(d => d.FromStatusId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_OrderStatusTransitions_From");

            entity.HasOne(d => d.SectorProfile).WithMany(p => p.OrderStatusTransitions)
                .HasForeignKey(d => d.SectorProfileId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_OrderStatusTransitions_SectorProfiles");

            entity.HasOne(d => d.ToStatus).WithMany(p => p.OrderStatusTransitionToStatuses)
                .HasForeignKey(d => d.ToStatusId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_OrderStatusTransitions_To");
        });

        modelBuilder.Entity<PackageType>(entity =>
        {
            entity.HasIndex(e => e.TypeName, "UQ_PackageTypes_Name").IsUnique();

            entity.Property(e => e.MaxWeightKg).HasColumnType("decimal(8, 2)");
            entity.Property(e => e.TypeName).HasMaxLength(50);
        });

        modelBuilder.Entity<Payment>(entity =>
        {
            entity.HasIndex(e => e.OrderId, "IX_Payments_OrderId");

            entity.HasIndex(e => e.PaymentMethodId, "IX_Payments_PaymentMethodId");

            entity.Property(e => e.Amount).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.PaidAt).HasPrecision(0);
            entity.Property(e => e.Status)
                .HasMaxLength(10)
                .HasDefaultValue("Pending", "DF_Payments_Status");

            entity.HasOne(d => d.Order).WithMany(p => p.Payments)
                .HasForeignKey(d => d.OrderId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Payments_Orders");

            entity.HasOne(d => d.PaymentMethod).WithMany(p => p.Payments)
                .HasForeignKey(d => d.PaymentMethodId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Payments_Methods");
        });

        modelBuilder.Entity<PaymentMethod>(entity =>
        {
            entity.HasIndex(e => e.MethodName, "UQ_PaymentMethods_Name").IsUnique();

            entity.Property(e => e.IsActive).HasDefaultValue(true, "DF_PaymentMethods_IsActive");
            entity.Property(e => e.MethodName).HasMaxLength(50);
        });

        modelBuilder.Entity<Plan>(entity =>
        {
            entity.HasIndex(e => e.Code, "UQ_Plans_Code").IsUnique();

            entity.Property(e => e.Code).HasMaxLength(20);
            entity.Property(e => e.IsActive).HasDefaultValue(true, "DF_Plans_IsActive");
            entity.Property(e => e.MonthlyPriceUsd).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.OverageUsdPerOrder).HasColumnType("decimal(10, 4)");
            entity.Property(e => e.PlanName).HasMaxLength(60);
        });

        modelBuilder.Entity<PositionSnapshot>(entity =>
        {
            entity.HasIndex(e => new { e.TransportUnitId, e.RecordedAt }, "IX_PositionSnapshots_Unit_Time").IsDescending(false, true);

            entity.Property(e => e.Heading).HasColumnType("decimal(5, 1)");
            entity.Property(e => e.Lat).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.Lon).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.RecordedAt).HasPrecision(0);
            entity.Property(e => e.Source).HasMaxLength(4);
            entity.Property(e => e.SpeedKmh).HasColumnType("decimal(7, 1)");

            entity.HasOne(d => d.TransportUnit).WithMany(p => p.PositionSnapshots)
                .HasForeignKey(d => d.TransportUnitId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_PositionSnapshots_TransportUnits");
        });

        modelBuilder.Entity<PricingRule>(entity =>
        {
            entity.HasIndex(e => e.ZoneId, "IX_PricingRules_ZoneId");

            entity.HasIndex(e => e.RuleName, "UQ_PricingRules_Name").IsUnique();

            entity.Property(e => e.BaseFee).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.IsActive).HasDefaultValue(true, "DF_PricingRules_IsActive");
            entity.Property(e => e.MinFee).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.PerKgFee).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.PerKmFee).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.RuleName).HasMaxLength(80);

            entity.HasOne(d => d.Zone).WithMany(p => p.PricingRules)
                .HasForeignKey(d => d.ZoneId)
                .HasConstraintName("FK_PricingRules_Zones");
        });

        modelBuilder.Entity<Product>(entity =>
        {
            entity.HasIndex(e => e.ProductCategoryId, "IX_Products_CategoryId");

            entity.HasIndex(e => e.MerchantId, "IX_Products_MerchantId");

            entity.HasIndex(e => e.Sku, "UQ_Products_Sku").IsUnique();

            entity.Property(e => e.IsActive).HasDefaultValue(true, "DF_Products_IsActive");
            entity.Property(e => e.Price).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.ProductName).HasMaxLength(120);
            entity.Property(e => e.Sku).HasMaxLength(30);
            entity.Property(e => e.WeightKg)
                .HasDefaultValue(0.5m, "DF_Products_Weight")
                .HasColumnType("decimal(8, 2)");

            entity.HasOne(d => d.Merchant).WithMany(p => p.Products)
                .HasForeignKey(d => d.MerchantId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Products_Merchants");

            entity.HasOne(d => d.ProductCategory).WithMany(p => p.Products)
                .HasForeignKey(d => d.ProductCategoryId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Products_Categories");
        });

        modelBuilder.Entity<ProductCategory>(entity =>
        {
            entity.HasIndex(e => e.CategoryName, "UQ_ProductCategories_Name").IsUnique();

            entity.Property(e => e.CategoryName).HasMaxLength(80);
        });

        modelBuilder.Entity<QuoteRequest>(entity =>
        {
            entity.HasIndex(e => e.CreatedAt, "IX_QuoteRequests_CreatedAt").IsDescending();

            entity.Property(e => e.Company).HasMaxLength(160);
            entity.Property(e => e.CreatedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysutcdatetime())", "DF_QuoteRequests_CreatedAt");
            entity.Property(e => e.Email).HasMaxLength(256);
            entity.Property(e => e.FullName).HasMaxLength(120);
            entity.Property(e => e.Language)
                .HasMaxLength(2)
                .HasDefaultValue("tr", "DF_QuoteRequests_Language");
            entity.Property(e => e.Message).HasMaxLength(2000);
            entity.Property(e => e.Modes).HasMaxLength(100);
            entity.Property(e => e.MonthlyVolume).HasMaxLength(60);
            entity.Property(e => e.Phone).HasMaxLength(40);
            entity.Property(e => e.PlanCode).HasMaxLength(20);
            entity.Property(e => e.Status)
                .HasMaxLength(12)
                .HasDefaultValue("New", "DF_QuoteRequests_Status");
        });

        modelBuilder.Entity<Rating>(entity =>
        {
            entity.HasIndex(e => e.CustomerId, "IX_Ratings_CustomerId");

            entity.HasIndex(e => e.DeliveryId, "UQ_Ratings_Delivery").IsUnique();

            entity.Property(e => e.Comment).HasMaxLength(300);
            entity.Property(e => e.CreatedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysdatetime())", "DF_Ratings_CreatedAt");

            entity.HasOne(d => d.Customer).WithMany(p => p.Ratings)
                .HasForeignKey(d => d.CustomerId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Ratings_Customers");

            entity.HasOne(d => d.Delivery).WithOne(p => p.Rating)
                .HasForeignKey<Rating>(d => d.DeliveryId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Ratings_Deliveries");
        });

        modelBuilder.Entity<Restaurant>(entity =>
        {
            entity.HasIndex(e => e.Code, "UQ_Restaurants_Code").IsUnique();

            entity.Property(e => e.Code).HasMaxLength(20);
            entity.Property(e => e.Cuisine).HasMaxLength(40);
            entity.Property(e => e.IsActive).HasDefaultValue(true, "DF_Restaurants_IsActive");
            entity.Property(e => e.Lat).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.Lng).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.MinBasket).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.RestaurantName).HasMaxLength(100);
            entity.Property(e => e.Side).HasMaxLength(10);

            entity.HasOne(d => d.FoodNeighborhood).WithMany(p => p.Restaurants)
                .HasForeignKey(d => d.FoodNeighborhoodId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Restaurants_Neighborhoods");

            entity.HasOne(d => d.Merchant).WithMany(p => p.Restaurants)
                .HasForeignKey(d => d.MerchantId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Restaurants_Merchants");
        });

        modelBuilder.Entity<ReturnRequest>(entity =>
        {
            entity.HasIndex(e => e.CustomerId, "IX_ReturnRequests_CustomerId");

            entity.HasIndex(e => e.OrderId, "IX_ReturnRequests_OrderId");

            entity.HasIndex(e => e.OrderId, "UX_ReturnRequests_OrderId").IsUnique();

            entity.Property(e => e.CreatedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysdatetime())", "DF_ReturnRequests_CreatedAt");
            entity.Property(e => e.Reason).HasMaxLength(300);
            entity.Property(e => e.Status)
                .HasMaxLength(10)
                .HasDefaultValue("Pending", "DF_ReturnRequests_Status");

            entity.HasOne(d => d.Customer).WithMany(p => p.ReturnRequests)
                .HasForeignKey(d => d.CustomerId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_ReturnRequests_Customers");

            entity.HasOne(d => d.Order).WithOne(p => p.ReturnRequest)
                .HasForeignKey<ReturnRequest>(d => d.OrderId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_ReturnRequests_Orders");
        });

        modelBuilder.Entity<RoutePlan>(entity =>
        {
            entity.HasIndex(e => e.CourierId, "IX_RoutePlans_CourierId");

            entity.Property(e => e.Status)
                .HasMaxLength(10)
                .HasDefaultValue("Planned", "DF_RoutePlans_Status");
            entity.Property(e => e.TotalDistanceKm).HasColumnType("decimal(8, 2)");

            entity.HasOne(d => d.Courier).WithMany(p => p.RoutePlans)
                .HasForeignKey(d => d.CourierId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_RoutePlans_Couriers");
        });

        modelBuilder.Entity<RouteStop>(entity =>
        {
            entity.HasIndex(e => e.DeliveryId, "IX_RouteStops_DeliveryId");

            entity.HasIndex(e => new { e.RoutePlanId, e.StopOrder }, "UQ_RouteStops_Order").IsUnique();

            entity.Property(e => e.ActualArrival).HasPrecision(0);
            entity.Property(e => e.PlannedArrival).HasPrecision(0);

            entity.HasOne(d => d.Delivery).WithMany(p => p.RouteStops)
                .HasForeignKey(d => d.DeliveryId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_RouteStops_Deliveries");

            entity.HasOne(d => d.RoutePlan).WithMany(p => p.RouteStops)
                .HasForeignKey(d => d.RoutePlanId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_RouteStops_RoutePlans");
        });

        modelBuilder.Entity<SectorProfile>(entity =>
        {
            entity.HasIndex(e => e.Code, "UQ_SectorProfiles_Code").IsUnique();

            entity.Property(e => e.AccentColor)
                .HasMaxLength(9)
                .HasDefaultValue("#ff7a1a", "DF_SectorProfiles_Accent");
            entity.Property(e => e.Code).HasMaxLength(30);
            entity.Property(e => e.IsActive).HasDefaultValue(true, "DF_SectorProfiles_IsActive");
            entity.Property(e => e.ItemTerm).HasMaxLength(30);
            entity.Property(e => e.MapLayer)
                .HasMaxLength(10)
                .HasDefaultValue("city", "DF_SectorProfiles_MapLayer");
            entity.Property(e => e.ProfileName).HasMaxLength(60);
            entity.Property(e => e.UnitTerm).HasMaxLength(30);
        });

        modelBuilder.Entity<ServiceHealthSample>(entity =>
        {
            entity.HasIndex(e => new { e.Service, e.CheckedAtUtc }, "IX_ServiceHealthSamples_Service_CheckedAt");

            entity.Property(e => e.CheckedAtUtc).HasPrecision(0);
            entity.Property(e => e.Service).HasMaxLength(20);
            entity.Property(e => e.Status).HasMaxLength(12);
        });

        modelBuilder.Entity<ServiceIncident>(entity =>
        {
            entity.HasIndex(e => e.StartedUtc, "IX_ServiceIncidents_StartedUtc").IsDescending();

            entity.Property(e => e.ResolvedUtc).HasPrecision(0);
            entity.Property(e => e.Service).HasMaxLength(20);
            entity.Property(e => e.StartedUtc).HasPrecision(0);
            entity.Property(e => e.Status).HasMaxLength(14);
            entity.Property(e => e.Title).HasMaxLength(200);
            entity.Property(e => e.Updates).HasDefaultValue("[]", "DF_ServiceIncidents_Updates");
        });

        modelBuilder.Entity<Shift>(entity =>
        {
            entity.HasIndex(e => e.ShiftName, "UQ_Shifts_ShiftName").IsUnique();

            entity.Property(e => e.EndTime).HasPrecision(0);
            entity.Property(e => e.ShiftName).HasMaxLength(50);
            entity.Property(e => e.StartTime).HasPrecision(0);
        });

        modelBuilder.Entity<Shipment>(entity =>
        {
            entity.HasIndex(e => new { e.MerchantId, e.Mode, e.Status }, "IX_Shipments_Merchant_Mode");

            entity.HasIndex(e => e.ReferenceNo, "UQ_Shipments_ReferenceNo").IsUnique();

            entity.HasIndex(e => e.TrackingToken, "UQ_Shipments_TrackingToken").IsUnique();

            entity.Property(e => e.CargoDescription).HasMaxLength(200);
            entity.Property(e => e.Consignee).HasMaxLength(120);
            entity.Property(e => e.CreatedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysutcdatetime())", "DF_Shipments_CreatedAt");
            entity.Property(e => e.ExternalRef).HasMaxLength(60);
            entity.Property(e => e.InternalNote).HasMaxLength(500);
            entity.Property(e => e.Mode)
                .HasMaxLength(4)
                .IsUnicode(false);
            entity.Property(e => e.ReferenceNo).HasMaxLength(30);
            entity.Property(e => e.RowVersion)
                .IsRowVersion()
                .IsConcurrencyToken();
            entity.Property(e => e.Shipper).HasMaxLength(120);
            entity.Property(e => e.Status)
                .HasMaxLength(12)
                .HasDefaultValue("Booked", "DF_Shipments_Status");
            entity.Property(e => e.TrackingToken)
                .HasMaxLength(64)
                .IsUnicode(false);
            entity.Property(e => e.WeightKg).HasColumnType("decimal(10, 2)");

            entity.HasOne(d => d.Carrier).WithMany(p => p.Shipments)
                .HasForeignKey(d => d.CarrierId)
                .HasConstraintName("FK_Shipments_Carriers");

            entity.HasOne(d => d.DestinationLocation).WithMany(p => p.ShipmentDestinationLocations)
                .HasForeignKey(d => d.DestinationLocationId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Shipments_Destination");

            entity.HasOne(d => d.Merchant).WithMany(p => p.Shipments)
                .HasForeignKey(d => d.MerchantId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Shipments_Merchants");

            entity.HasOne(d => d.OriginLocation).WithMany(p => p.ShipmentOriginLocations)
                .HasForeignKey(d => d.OriginLocationId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Shipments_Origin");

            entity.HasOne(d => d.TransportUnit).WithMany(p => p.Shipments)
                .HasForeignKey(d => d.TransportUnitId)
                .HasConstraintName("FK_Shipments_TransportUnits");
        });

        modelBuilder.Entity<ShipmentCharge>(entity =>
        {
            entity.Property(e => e.AccruedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysutcdatetime())", "DF_ShipmentCharges_AccruedAt");
            entity.Property(e => e.Amount).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.Currency)
                .HasMaxLength(3)
                .IsUnicode(false)
                .IsFixedLength()
                .HasDefaultValue("USD", "DF_ShipmentCharges_Currency");
            entity.Property(e => e.Kind).HasMaxLength(10);

            entity.HasOne(d => d.Shipment).WithMany(p => p.ShipmentCharges)
                .HasForeignKey(d => d.ShipmentId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_ShipmentCharges_Shipments");
        });

        modelBuilder.Entity<ShipmentDocument>(entity =>
        {
            entity.Property(e => e.IssuedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysutcdatetime())", "DF_ShipmentDocuments_IssuedAt");
            entity.Property(e => e.Kind).HasMaxLength(8);
            entity.Property(e => e.Number).HasMaxLength(40);
            entity.Property(e => e.SupersededAt).HasPrecision(0);

            entity.HasOne(d => d.ShipmentEquipment).WithMany(p => p.ShipmentDocuments)
                .HasForeignKey(d => d.ShipmentEquipmentId)
                .HasConstraintName("FK_ShipmentDocuments_Equipment");

            entity.HasOne(d => d.Shipment).WithMany(p => p.ShipmentDocuments)
                .HasForeignKey(d => d.ShipmentId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_ShipmentDocuments_Shipments");
        });

        modelBuilder.Entity<ShipmentEquipment>(entity =>
        {
            entity.ToTable("ShipmentEquipment");

            entity.Property(e => e.Kind).HasMaxLength(16);
            entity.Property(e => e.Number).HasMaxLength(30);
            entity.Property(e => e.SealNo).HasMaxLength(30);
            entity.Property(e => e.WeightKg).HasColumnType("decimal(10, 2)");

            entity.HasOne(d => d.Shipment).WithMany(p => p.ShipmentEquipments)
                .HasForeignKey(d => d.ShipmentId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_ShipmentEquipment_Shipments");
        });

        modelBuilder.Entity<ShipmentLeg>(entity =>
        {
            entity.HasIndex(e => new { e.ShipmentId, e.Seq }, "UQ_ShipmentLegs_Seq").IsUnique();

            entity.Property(e => e.ActualArrival).HasPrecision(0);
            entity.Property(e => e.ActualDeparture).HasPrecision(0);
            entity.Property(e => e.PlannedArrival).HasPrecision(0);
            entity.Property(e => e.PlannedDeparture).HasPrecision(0);

            entity.HasOne(d => d.FromLocation).WithMany(p => p.ShipmentLegFromLocations)
                .HasForeignKey(d => d.FromLocationId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_ShipmentLegs_From");

            entity.HasOne(d => d.Shipment).WithMany(p => p.ShipmentLegs)
                .HasForeignKey(d => d.ShipmentId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_ShipmentLegs_Shipments");

            entity.HasOne(d => d.ToLocation).WithMany(p => p.ShipmentLegToLocations)
                .HasForeignKey(d => d.ToLocationId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_ShipmentLegs_To");

            entity.HasOne(d => d.TransportUnit).WithMany(p => p.ShipmentLegs)
                .HasForeignKey(d => d.TransportUnitId)
                .HasConstraintName("FK_ShipmentLegs_TransportUnits");
        });

        modelBuilder.Entity<ShipmentMilestone>(entity =>
        {
            entity.HasIndex(e => new { e.ShipmentId, e.MilestoneTemplateId }, "UQ_ShipmentMilestones_Template").IsUnique();

            entity.Property(e => e.ActualAt).HasPrecision(0);
            entity.Property(e => e.Note).HasMaxLength(300);
            entity.Property(e => e.PlannedAt).HasPrecision(0);
            entity.Property(e => e.RecordedByUserId).HasMaxLength(450);
            entity.Property(e => e.Source).HasMaxLength(8);
            entity.Property(e => e.Status)
                .HasMaxLength(8)
                .HasDefaultValue("Planned", "DF_ShipmentMilestones_Status");

            entity.HasOne(d => d.Location).WithMany(p => p.ShipmentMilestones)
                .HasForeignKey(d => d.LocationId)
                .HasConstraintName("FK_ShipmentMilestones_Locations");

            entity.HasOne(d => d.MilestoneTemplate).WithMany(p => p.ShipmentMilestones)
                .HasForeignKey(d => d.MilestoneTemplateId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_ShipmentMilestones_Templates");

            entity.HasOne(d => d.Shipment).WithMany(p => p.ShipmentMilestones)
                .HasForeignKey(d => d.ShipmentId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_ShipmentMilestones_Shipments");
        });

        modelBuilder.Entity<SlaPolicy>(entity =>
        {
            entity.HasIndex(e => e.PolicyName, "UQ_SlaPolicies_Name").IsUnique();

            entity.HasIndex(e => e.Code, "UX_SlaPolicies_Code")
                .IsUnique()
                .HasFilter("([Code] IS NOT NULL)");

            entity.Property(e => e.Code).HasMaxLength(20);
            entity.Property(e => e.PolicyName).HasMaxLength(50);
        });

        modelBuilder.Entity<Subscription>(entity =>
        {
            entity.HasIndex(e => e.MerchantId, "UX_Subscriptions_ActiveMerchant")
                .IsUnique()
                .HasFilter("([Status]=N'Active')");

            entity.Property(e => e.StartedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysdatetime())", "DF_Subscriptions_StartedAt");
            entity.Property(e => e.Status).HasMaxLength(20);

            entity.HasOne(d => d.Merchant).WithOne(p => p.Subscription)
                .HasForeignKey<Subscription>(d => d.MerchantId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Subscriptions_Merchants");

            entity.HasOne(d => d.Plan).WithMany(p => p.Subscriptions)
                .HasForeignKey(d => d.PlanId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Subscriptions_Plans");
        });

        modelBuilder.Entity<TrafficSnapshot>(entity =>
        {
            entity.HasIndex(e => new { e.ZoneId, e.HourOfDay }, "UQ_TrafficSnapshots_ZoneHour").IsUnique();

            entity.Property(e => e.TrafficFactor).HasColumnType("decimal(4, 2)");

            entity.HasOne(d => d.Zone).WithMany(p => p.TrafficSnapshots)
                .HasForeignKey(d => d.ZoneId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_TrafficSnapshots_Zones");
        });

        modelBuilder.Entity<TransportUnit>(entity =>
        {
            entity.HasIndex(e => e.MerchantId, "IX_TransportUnits_MerchantId");

            entity.HasIndex(e => e.Ref, "UQ_TransportUnits_Ref").IsUnique();

            entity.Property(e => e.ExternalTrackId).HasMaxLength(40);
            entity.Property(e => e.IsSimulated).HasDefaultValue(true, "DF_TransportUnits_IsSimulated");
            entity.Property(e => e.Kind).HasMaxLength(10);
            entity.Property(e => e.Mode)
                .HasMaxLength(4)
                .IsUnicode(false);
            entity.Property(e => e.Ref).HasMaxLength(30);
            entity.Property(e => e.UnitName).HasMaxLength(80);

            entity.HasOne(d => d.Carrier).WithMany(p => p.TransportUnits)
                .HasForeignKey(d => d.CarrierId)
                .HasConstraintName("FK_TransportUnits_Carriers");

            entity.HasOne(d => d.Merchant).WithMany(p => p.TransportUnits)
                .HasForeignKey(d => d.MerchantId)
                .HasConstraintName("FK_TransportUnits_Merchants");
        });

        modelBuilder.Entity<UsageCounter>(entity =>
        {
            entity.HasIndex(e => new { e.MerchantId, e.PeriodStart }, "UQ_UsageCounters_Period").IsUnique();

            entity.HasOne(d => d.Merchant).WithMany(p => p.UsageCounters)
                .HasForeignKey(d => d.MerchantId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_UsageCounters_Merchants");
        });

        modelBuilder.Entity<Vehicle>(entity =>
        {
            entity.HasIndex(e => e.HubId, "IX_Vehicles_HubId");

            entity.HasIndex(e => e.VehicleTypeId, "IX_Vehicles_VehicleTypeId");

            entity.HasIndex(e => e.PlateNo, "UQ_Vehicles_PlateNo").IsUnique();

            entity.Property(e => e.Brand).HasMaxLength(50);
            entity.Property(e => e.Model).HasMaxLength(50);
            entity.Property(e => e.PlateNo).HasMaxLength(20);
            entity.Property(e => e.Status)
                .HasMaxLength(20)
                .HasDefaultValue("Available", "DF_Vehicles_Status");

            entity.HasOne(d => d.Hub).WithMany(p => p.Vehicles)
                .HasForeignKey(d => d.HubId)
                .HasConstraintName("FK_Vehicles_Hubs");

            entity.HasOne(d => d.VehicleType).WithMany(p => p.Vehicles)
                .HasForeignKey(d => d.VehicleTypeId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Vehicles_VehicleTypes");
        });

        modelBuilder.Entity<VehicleMaintenance>(entity =>
        {
            entity.HasKey(e => e.MaintenanceId);

            entity.ToTable("VehicleMaintenance");

            entity.HasIndex(e => e.VehicleId, "IX_VehicleMaintenance_VehicleId");

            entity.Property(e => e.Cost).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.Description).HasMaxLength(300);
            entity.Property(e => e.MaintenanceType).HasMaxLength(60);

            entity.HasOne(d => d.Vehicle).WithMany(p => p.VehicleMaintenances)
                .HasForeignKey(d => d.VehicleId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_VehicleMaintenance_Vehicles");
        });

        modelBuilder.Entity<VehicleType>(entity =>
        {
            entity.HasIndex(e => e.TypeName, "UQ_VehicleTypes_TypeName").IsUnique();

            entity.Property(e => e.AvgSpeedKmh).HasColumnType("decimal(5, 1)");
            entity.Property(e => e.MaxLoadKg).HasColumnType("decimal(8, 2)");
            entity.Property(e => e.TypeName).HasMaxLength(50);
        });

        modelBuilder.Entity<VwCourierLoad>(entity =>
        {
            entity
                .HasNoKey()
                .ToView("vw_CourierLoad");

            entity.Property(e => e.FullName).HasMaxLength(100);
            entity.Property(e => e.Status).HasMaxLength(20);
        });

        modelBuilder.Entity<VwDailyDeliveryStat>(entity =>
        {
            entity
                .HasNoKey()
                .ToView("vw_DailyDeliveryStats");
        });

        modelBuilder.Entity<VwOrderSummary>(entity =>
        {
            entity
                .HasNoKey()
                .ToView("vw_OrderSummary");

            entity.Property(e => e.CreatedAt).HasPrecision(0);
            entity.Property(e => e.CustomerName).HasMaxLength(100);
            entity.Property(e => e.OrderNo).HasMaxLength(20);
            entity.Property(e => e.PolicyName).HasMaxLength(50);
            entity.Property(e => e.PromisedAt).HasPrecision(0);
            entity.Property(e => e.StatusName).HasMaxLength(50);
            entity.Property(e => e.TotalAmount).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.ZoneName).HasMaxLength(80);
        });

        modelBuilder.Entity<WebhookDelivery>(entity =>
        {
            entity.HasIndex(e => new { e.WebhookEndpointId, e.CreatedAt }, "IX_WebhookDeliveries_Endpoint_Created").IsDescending(false, true);

            entity.HasIndex(e => e.OrderId, "IX_WebhookDeliveries_OrderId");

            entity.HasIndex(e => new { e.Success, e.NextAttemptAt }, "IX_WebhookDeliveries_Pending");

            entity.Property(e => e.CreatedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysdatetime())", "DF_WebhookDeliveries_CreatedAt");
            entity.Property(e => e.EventType).HasMaxLength(50);
            entity.Property(e => e.LastError).HasMaxLength(300);
            entity.Property(e => e.NextAttemptAt).HasPrecision(0);

            entity.HasOne(d => d.Order).WithMany(p => p.WebhookDeliveries)
                .HasForeignKey(d => d.OrderId)
                .HasConstraintName("FK_WebhookDeliveries_Orders");

            entity.HasOne(d => d.WebhookEndpoint).WithMany(p => p.WebhookDeliveries)
                .HasForeignKey(d => d.WebhookEndpointId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_WebhookDeliveries_Endpoints");
        });

        modelBuilder.Entity<WebhookEndpoint>(entity =>
        {
            entity.HasIndex(e => e.MerchantId, "IX_WebhookEndpoints_MerchantId");

            entity.Property(e => e.CreatedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysdatetime())", "DF_WebhookEndpoints_CreatedAt");
            entity.Property(e => e.IsActive).HasDefaultValue(true, "DF_WebhookEndpoints_IsActive");
            entity.Property(e => e.Secret).HasMaxLength(100);
            entity.Property(e => e.Url).HasMaxLength(500);

            entity.HasOne(d => d.Merchant).WithMany(p => p.WebhookEndpoints)
                .HasForeignKey(d => d.MerchantId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_WebhookEndpoints_Merchants");
        });

        modelBuilder.Entity<Zone>(entity =>
        {
            entity.HasIndex(e => e.ZoneName, "UQ_Zones_ZoneName").IsUnique();

            entity.Property(e => e.CenterLat).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.CenterLng).HasColumnType("decimal(9, 6)");
            entity.Property(e => e.City)
                .HasMaxLength(60)
                .HasDefaultValue("İstanbul", "DF_Zones_City");
            entity.Property(e => e.IsActive).HasDefaultValue(true, "DF_Zones_IsActive");
            entity.Property(e => e.TrafficFactor)
                .HasDefaultValue(1.00m, "DF_Zones_TrafficFactor")
                .HasColumnType("decimal(4, 2)");
            entity.Property(e => e.ZoneName).HasMaxLength(80);
        });

        OnModelCreatingPartial(modelBuilder);
    }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder);
}
