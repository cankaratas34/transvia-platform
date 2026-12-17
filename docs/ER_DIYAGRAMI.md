# ER diyagramı

EF Core modelinden otomatik üretildi (17.12.2026 15:55): `dotnet run --project KuryeOps.Web -- generate-er`. 71 alan tablosu, 94 yabancı anahtar. Identity tabloları (`auth` şeması) ayrı DbContext'te olduğundan dahil değildir; görünümler (view) gösterilmez.

Gösterim: `||--o{` bire-çok (zorunlu), `|o--o{` bire-çok (isteğe bağlı yabancı anahtar), `||--o|` bire-bir. Grup diyagramlarında başka gruptan gelen tablolar yalnızca adıyla görünür.

## Sipariş ve teslimat

```mermaid
erDiagram
    Compensations {
        int CompensationId PK
        decimal Amount
        datetime2 CreatedAt
        int CustomerId FK
        int IncidentId FK
        nvarchar Status
    }
    CustomerAddresses {
        int AddressId PK
        nvarchar AddressLine
        int CustomerId FK
        bit IsDefault
        decimal Lat
        decimal Lng
        nvarchar Title
        int ZoneId FK
    }
    Customers {
        int CustomerId PK
        datetime2 CreatedAt
        nvarchar CustomerType
        nvarchar Email
        nvarchar FullName
        nvarchar Phone
        nvarchar UserId
    }
    Deliveries {
        int DeliveryId PK
        datetime2 AssignedAt
        int CourierId FK
        datetime2 DeliveredAt
        int EstimatedMinutes
        int FailureReasonId FK
        nvarchar Note
        int OrderId FK
        datetime2 PickedUpAt
        nvarchar Status
        decimal TrafficFactor
    }
    DeliveryEvents {
        int DeliveryEventId PK
        datetime2 CreatedAt
        nvarchar CreatedBy
        int DeliveryId FK
        decimal Lat
        decimal Lng
        nvarchar NewStatus
        nvarchar Note
        nvarchar OldStatus
    }
    FailureReasons {
        int FailureReasonId PK
        nvarchar ReasonName
    }
    Incidents {
        int IncidentId PK
        int CourierId FK
        datetime2 CreatedAt
        int DeliveryId FK
        nvarchar Description
        int IncidentTypeId FK
        int OrderId FK
        datetime2 ResolvedAt
        nvarchar Severity
        nvarchar Status
    }
    IncidentTypes {
        int IncidentTypeId PK
        nvarchar Code
        nvarchar TypeName
    }
    Notifications {
        int NotificationId PK
        nvarchar Body
        nvarchar Channel
        datetime2 CreatedAt
        nvarchar DeliveryStatus
        bit IsRead
        int OrderId FK
        nvarchar Recipient
        nvarchar Title
        nvarchar UserId
    }
    OrderItems {
        int OrderItemId PK
        nvarchar ItemName
        int OrderId FK
        int ProductId FK
        int Quantity
        decimal UnitPrice
        decimal WeightKg
    }
    Orders {
        int OrderId PK
        int CouponId FK
        datetime2 CreatedAt
        int CustomerId FK
        int DeliveryAddressId FK
        decimal DeliveryFee
        decimal DiscountAmount
        decimal DistanceKm
        nvarchar ExternalRef
        int HubId FK
        nvarchar IdempotencyKey
        int MerchantId FK
        nvarchar Notes
        nvarchar OrderNo
        int OrderStatusId FK
        int PackageTypeId FK
        datetime2 PromisedAt
        varbinary RowVersion
        int SlaPolicyId FK
        decimal TotalAmount
        nvarchar TrackingToken
        decimal WeightKg
    }
    OrderStatuses {
        int OrderStatusId PK
        nvarchar Code
        bit IsFinal
        int SortOrder
        nvarchar StatusName
    }
    OrderStatusTransitions {
        int OrderStatusTransitionId PK
        nvarchar AllowedRole
        int FromStatusId FK
        int SectorProfileId FK
        int ToStatusId FK
    }
    Ratings {
        int RatingId PK
        nvarchar Comment
        datetime2 CreatedAt
        int CustomerId FK
        int DeliveryId FK
        int Score
    }
    ReturnRequests {
        int ReturnRequestId PK
        datetime2 CreatedAt
        int CustomerId FK
        int OrderId FK
        nvarchar Reason
        nvarchar Status
    }
    SlaPolicies {
        int SlaPolicyId PK
        nvarchar Code
        nvarchar PolicyName
        int TargetMinutes
        int WarnMinutes
    }
    Coupons |o--o{ Orders : "CouponId"
    Couriers |o--o{ Deliveries : "CourierId"
    Couriers |o--o{ Incidents : "CourierId"
    CustomerAddresses ||--o{ Orders : "DeliveryAddressId"
    Customers ||--o{ Carts : "CustomerId"
    Customers ||--o{ Compensations : "CustomerId"
    Customers ||--o{ CustomerAddresses : "CustomerId"
    Customers ||--o{ Orders : "CustomerId"
    Customers ||--o{ Ratings : "CustomerId"
    Customers ||--o{ ReturnRequests : "CustomerId"
    Deliveries |o--o{ Incidents : "DeliveryId"
    Deliveries ||--o{ DeliveryEvents : "DeliveryId"
    Deliveries ||--o{ RouteStops : "DeliveryId"
    Deliveries ||--o| Ratings : "DeliveryId"
    FailureReasons |o--o{ Deliveries : "FailureReasonId"
    Hubs |o--o{ Orders : "HubId"
    IncidentTypes ||--o{ Incidents : "IncidentTypeId"
    Incidents ||--o{ Compensations : "IncidentId"
    Merchants |o--o{ Orders : "MerchantId"
    OrderStatuses ||--o{ OrderStatusTransitions : "FromStatusId"
    OrderStatuses ||--o{ OrderStatusTransitions : "ToStatusId"
    OrderStatuses ||--o{ Orders : "OrderStatusId"
    Orders |o--o{ Invoices : "OrderId"
    Orders |o--o{ Notifications : "OrderId"
    Orders |o--o{ WebhookDeliveries : "OrderId"
    Orders ||--o{ Deliveries : "OrderId"
    Orders ||--o{ Incidents : "OrderId"
    Orders ||--o{ OrderItems : "OrderId"
    Orders ||--o{ Payments : "OrderId"
    Orders ||--o| ReturnRequests : "OrderId"
    PackageTypes ||--o{ Orders : "PackageTypeId"
    Products |o--o{ OrderItems : "ProductId"
    SectorProfiles ||--o{ OrderStatusTransitions : "SectorProfileId"
    SlaPolicies ||--o{ Orders : "SlaPolicyId"
    Zones ||--o{ CustomerAddresses : "ZoneId"
```

## Filo

```mermaid
erDiagram
    CourierDocuments {
        int CourierDocumentId PK
        nvarchar ContentType
        int CourierId FK
        nvarchar DocumentNo
        nvarchar DocumentType
        date ExpiryDate
        int FileSizeBytes
        nvarchar OriginalFileName
        nvarchar Status
        nvarchar StoredFileName
        datetime2 UploadedAt
    }
    Couriers {
        int CourierId PK
        nvarchar FullName
        date HireDate
        int HubId FK
        bit IsActive
        int MaxActiveOrders
        nvarchar Phone
        nvarchar Status
        nvarchar UserId
        int VehicleId FK
    }
    CourierShifts {
        int CourierShiftId PK
        int CourierId FK
        date ShiftDate
        int ShiftId FK
    }
    CourierZones {
        int CourierId PK, FK
        int ZoneId PK, FK
    }
    FuelLogs {
        int FuelLogId PK
        int CourierId FK
        decimal Liters
        date LogDate
        int OdometerKm
        decimal TotalCost
        int VehicleId FK
    }
    Hubs {
        int HubId PK
        nvarchar AddressLine
        nvarchar HubName
        bit IsActive
        decimal Lat
        decimal Lng
        int ZoneId FK
    }
    Shifts {
        int ShiftId PK
        time EndTime
        nvarchar ShiftName
        time StartTime
    }
    VehicleMaintenance {
        int MaintenanceId PK
        decimal Cost
        nvarchar Description
        date MaintenanceDate
        nvarchar MaintenanceType
        int VehicleId FK
    }
    Vehicles {
        int VehicleId PK
        nvarchar Brand
        int HubId FK
        nvarchar Model
        nvarchar PlateNo
        nvarchar Status
        int VehicleTypeId FK
    }
    VehicleTypes {
        int VehicleTypeId PK
        decimal AvgSpeedKmh
        decimal MaxLoadKg
        nvarchar TypeName
    }
    Couriers |o--o{ Deliveries : "CourierId"
    Couriers |o--o{ FuelLogs : "CourierId"
    Couriers |o--o{ Incidents : "CourierId"
    Couriers ||--o{ CourierDocuments : "CourierId"
    Couriers ||--o{ CourierLocations : "CourierId"
    Couriers ||--o{ CourierShifts : "CourierId"
    Couriers ||--o{ CourierZones : "CourierId"
    Couriers ||--o{ RoutePlans : "CourierId"
    Hubs |o--o{ Couriers : "HubId"
    Hubs |o--o{ Orders : "HubId"
    Hubs |o--o{ Vehicles : "HubId"
    Shifts ||--o{ CourierShifts : "ShiftId"
    VehicleTypes ||--o{ Vehicles : "VehicleTypeId"
    Vehicles |o--o{ Couriers : "VehicleId"
    Vehicles ||--o{ FuelLogs : "VehicleId"
    Vehicles ||--o{ VehicleMaintenance : "VehicleId"
    Zones ||--o{ CourierZones : "ZoneId"
    Zones ||--o{ Hubs : "ZoneId"
```

## Katalog ve ticari

```mermaid
erDiagram
    CartItems {
        int CartItemId PK
        int CartId FK
        int ProductId FK
        int Quantity
        decimal UnitPrice
    }
    Carts {
        int CartId PK
        datetime2 CreatedAt
        int CustomerId FK
        nvarchar Status
    }
    Coupons {
        int CouponId PK
        nvarchar Code
        nvarchar DiscountType
        decimal DiscountValue
        bit IsActive
        int MaxUses
        int UsedCount
        date ValidFrom
        date ValidTo
    }
    Invoices {
        int InvoiceId PK
        nvarchar Currency
        nvarchar InvoiceNo
        date IssueDate
        int MerchantId FK
        int OrderId FK
        date PeriodStart
        decimal Subtotal
        decimal TaxAmount
        decimal Total
    }
    Merchants {
        int MerchantId PK
        nvarchar AddressLine
        nvarchar Email
        bit IsActive
        nvarchar MerchantName
        nvarchar Phone
        int SectorProfileId FK
        nvarchar TaxNumber
        int ZoneId FK
    }
    PackageTypes {
        int PackageTypeId PK
        bit IsFragile
        decimal MaxWeightKg
        nvarchar TypeName
    }
    PaymentMethods {
        int PaymentMethodId PK
        bit IsActive
        nvarchar MethodName
    }
    Payments {
        int PaymentId PK
        decimal Amount
        int OrderId FK
        datetime2 PaidAt
        int PaymentMethodId FK
        nvarchar Status
    }
    PricingRules {
        int PricingRuleId PK
        decimal BaseFee
        bit IsActive
        decimal MinFee
        decimal PerKgFee
        decimal PerKmFee
        nvarchar RuleName
        int ZoneId FK
    }
    ProductCategories {
        int ProductCategoryId PK
        nvarchar CategoryName
    }
    Products {
        int ProductId PK
        bit IsActive
        int MerchantId FK
        decimal Price
        int ProductCategoryId FK
        nvarchar ProductName
        nvarchar Sku
        int StockQty
        decimal WeightKg
    }
    SectorProfiles {
        int SectorProfileId PK
        nvarchar AccentColor
        nvarchar Code
        bit IsActive
        nvarchar ItemTerm
        nvarchar MapLayer
        nvarchar ProfileName
        nvarchar UnitTerm
    }
    Carts ||--o{ CartItems : "CartId"
    Coupons |o--o{ Orders : "CouponId"
    Customers ||--o{ Carts : "CustomerId"
    Merchants |o--o{ Invoices : "MerchantId"
    Merchants |o--o{ Orders : "MerchantId"
    Merchants ||--o{ ApiKeys : "MerchantId"
    Merchants ||--o{ CargoShipments : "MerchantId"
    Merchants ||--o{ MerchantAddOns : "MerchantId"
    Merchants ||--o{ Products : "MerchantId"
    Merchants ||--o{ Shipments : "MerchantId"
    Merchants ||--o{ Subscriptions : "MerchantId"
    Merchants ||--o{ UsageCounters : "MerchantId"
    Merchants ||--o{ WebhookEndpoints : "MerchantId"
    Orders |o--o{ Invoices : "OrderId"
    Orders ||--o{ Payments : "OrderId"
    PackageTypes ||--o{ Orders : "PackageTypeId"
    PaymentMethods ||--o{ Payments : "PaymentMethodId"
    ProductCategories ||--o{ Products : "ProductCategoryId"
    Products |o--o{ OrderItems : "ProductId"
    Products ||--o{ CartItems : "ProductId"
    SectorProfiles |o--o{ Merchants : "SectorProfileId"
    SectorProfiles ||--o{ OrderStatusTransitions : "SectorProfileId"
    Zones |o--o{ PricingRules : "ZoneId"
    Zones ||--o{ Merchants : "ZoneId"
```

## Paket ve abonelik

```mermaid
erDiagram
    MerchantAddOns {
        int MerchantAddOnId PK
        nvarchar AddOnCode
        datetime2 ChangedAt
        nvarchar ChangedBy
        bit IsEnabled
        int MerchantId FK
    }
    Plans {
        int PlanId PK
        nvarchar Code
        nvarchar FeaturesJson
        bit IsActive
        int MonthlyOrderQuota
        decimal MonthlyPriceUsd
        decimal OverageUsdPerOrder
        nvarchar PlanName
        int RequestsPerMinute
    }
    Subscriptions {
        int SubscriptionId PK
        int MerchantId FK
        int PlanId FK
        datetime2 StartedAt
        nvarchar Status
    }
    UsageCounters {
        int UsageCounterId PK
        int AiCalls
        int ApiCalls
        int MerchantId FK
        int OrderCount
        int OverageOrders
        date PeriodStart
    }
    Merchants ||--o{ MerchantAddOns : "MerchantId"
    Merchants ||--o{ Subscriptions : "MerchantId"
    Merchants ||--o{ UsageCounters : "MerchantId"
    Plans ||--o{ Subscriptions : "PlanId"
```

## Konum ve trafik

```mermaid
erDiagram
    CourierLocations {
        bigint CourierLocationId PK
        int CourierId FK
        decimal Lat
        decimal Lng
        datetime2 RecordedAt
        decimal SpeedKmh
    }
    RoutePlans {
        int RoutePlanId PK
        int CourierId FK
        int EstimatedMinutes
        date PlanDate
        nvarchar Status
        decimal TotalDistanceKm
    }
    RouteStops {
        int RouteStopId PK
        datetime2 ActualArrival
        int DeliveryId FK
        datetime2 PlannedArrival
        int RoutePlanId FK
        int StopOrder
    }
    TrafficSnapshots {
        int TrafficSnapshotId PK
        tinyint HourOfDay
        decimal TrafficFactor
        int ZoneId FK
    }
    Zones {
        int ZoneId PK
        decimal CenterLat
        decimal CenterLng
        nvarchar City
        bit IsActive
        decimal TrafficFactor
        nvarchar ZoneName
    }
    Couriers ||--o{ CourierLocations : "CourierId"
    Couriers ||--o{ RoutePlans : "CourierId"
    Deliveries ||--o{ RouteStops : "DeliveryId"
    RoutePlans ||--o{ RouteStops : "RoutePlanId"
    Zones |o--o{ PricingRules : "ZoneId"
    Zones ||--o{ CourierZones : "ZoneId"
    Zones ||--o{ CustomerAddresses : "ZoneId"
    Zones ||--o{ Hubs : "ZoneId"
    Zones ||--o{ Merchants : "ZoneId"
    Zones ||--o{ TrafficSnapshots : "ZoneId"
```

## Entegrasyon ve denetim

```mermaid
erDiagram
    ApiKeys {
        int ApiKeyId PK
        datetime2 CreatedAt
        bit IsActive
        nvarchar KeyHash
        nvarchar KeyPrefix
        datetime2 LastUsedAt
        int MerchantId FK
        nvarchar Name
        nvarchar Scopes
    }
    AuditLogs {
        bigint AuditLogId PK
        nvarchar ActionName
        datetime2 CreatedAt
        nvarchar Detail
        nvarchar EntityId
        nvarchar EntityName
        nvarchar UserId
    }
    WebhookDeliveries {
        bigint WebhookDeliveryId PK
        int Attempts
        datetime2 CreatedAt
        nvarchar EventType
        nvarchar LastError
        int LastStatusCode
        datetime2 NextAttemptAt
        int OrderId FK
        nvarchar Payload
        bit Success
        int WebhookEndpointId FK
    }
    WebhookEndpoints {
        int WebhookEndpointId PK
        datetime2 CreatedAt
        bit IsActive
        int MerchantId FK
        nvarchar Secret
        nvarchar Url
    }
    Merchants ||--o{ ApiKeys : "MerchantId"
    Merchants ||--o{ WebhookEndpoints : "MerchantId"
    Orders |o--o{ WebhookDeliveries : "OrderId"
    WebhookEndpoints ||--o{ WebhookDeliveries : "WebhookEndpointId"
```

## Yük taşımacılığı (deniz, hava, demiryolu)

```mermaid
erDiagram
    Carriers {
        int CarrierId PK
        nvarchar CarrierName
        nvarchar Code
        nvarchar Mode
    }
    Locations {
        int LocationId PK
        nvarchar Code
        nvarchar Country
        decimal GeofenceKm
        nvarchar Kind
        decimal Lat
        nvarchar LocationName
        decimal Lon
    }
    MilestoneTemplates {
        int MilestoneTemplateId PK
        nvarchar AutoLocationCode
        nvarchar AutoRule
        nvarchar ButtonTr
        nvarchar Code
        nvarchar Effect
        nvarchar Mode
        nvarchar NameTr
        int Seq
        nvarchar Source
    }
    PositionSnapshots {
        bigint PositionSnapshotId PK
        int AltitudeFt
        decimal Heading
        decimal Lat
        decimal Lon
        datetime2 RecordedAt
        nvarchar Source
        decimal SpeedKmh
        int TransportUnitId FK
    }
    ShipmentCharges {
        int ShipmentChargeId PK
        datetime2 AccruedAt
        decimal Amount
        nvarchar Currency
        nvarchar Kind
        int ShipmentId FK
    }
    ShipmentDocuments {
        int ShipmentDocumentId PK
        datetime2 IssuedAt
        nvarchar Kind
        nvarchar Number
        int ShipmentEquipmentId FK
        int ShipmentId FK
        datetime2 SupersededAt
    }
    ShipmentEquipment {
        int ShipmentEquipmentId PK
        nvarchar Kind
        nvarchar Number
        nvarchar SealNo
        int ShipmentId FK
        decimal WeightKg
    }
    ShipmentLegs {
        int ShipmentLegId PK
        datetime2 ActualArrival
        datetime2 ActualDeparture
        int FromLocationId FK
        datetime2 PlannedArrival
        datetime2 PlannedDeparture
        int Seq
        int ShipmentId FK
        int ToLocationId FK
        int TransportUnitId FK
    }
    ShipmentMilestones {
        int ShipmentMilestoneId PK
        datetime2 ActualAt
        int LocationId FK
        int MilestoneTemplateId FK
        nvarchar Note
        datetime2 PlannedAt
        nvarchar RecordedByUserId
        int ShipmentId FK
        nvarchar Source
        nvarchar Status
    }
    Shipments {
        int ShipmentId PK
        nvarchar CargoDescription
        int CarrierId FK
        nvarchar Consignee
        datetime2 CreatedAt
        int CurrentMilestoneSeq
        int DestinationLocationId FK
        nvarchar ExternalRef
        int FreeDays
        nvarchar InternalNote
        int MerchantId FK
        nvarchar Mode
        int OriginLocationId FK
        int Pieces
        nvarchar ReferenceNo
        varbinary RowVersion
        nvarchar Shipper
        nvarchar Status
        nvarchar TrackingToken
        int TransportUnitId FK
        decimal WeightKg
    }
    TransportUnits {
        int TransportUnitId PK
        int CarrierId FK
        nvarchar ExternalTrackId
        bit IsSimulated
        nvarchar Kind
        nvarchar Mode
        nvarchar Ref
        nvarchar UnitName
    }
    Carriers |o--o{ Shipments : "CarrierId"
    Carriers |o--o{ TransportUnits : "CarrierId"
    Locations |o--o{ ShipmentMilestones : "LocationId"
    Locations ||--o{ ShipmentLegs : "FromLocationId"
    Locations ||--o{ ShipmentLegs : "ToLocationId"
    Locations ||--o{ Shipments : "DestinationLocationId"
    Locations ||--o{ Shipments : "OriginLocationId"
    Merchants ||--o{ Shipments : "MerchantId"
    MilestoneTemplates ||--o{ ShipmentMilestones : "MilestoneTemplateId"
    ShipmentEquipment |o--o{ ShipmentDocuments : "ShipmentEquipmentId"
    Shipments ||--o{ ShipmentCharges : "ShipmentId"
    Shipments ||--o{ ShipmentDocuments : "ShipmentId"
    Shipments ||--o{ ShipmentEquipment : "ShipmentId"
    Shipments ||--o{ ShipmentLegs : "ShipmentId"
    Shipments ||--o{ ShipmentMilestones : "ShipmentId"
    TransportUnits |o--o{ ShipmentLegs : "TransportUnitId"
    TransportUnits |o--o{ Shipments : "TransportUnitId"
    TransportUnits ||--o{ PositionSnapshots : "TransportUnitId"
```

## Kargo ve dağıtım

```mermaid
erDiagram
    CargoCourierZones {
        int CargoCourierZoneId PK
        nvarchar CourierName
        int DistributionZoneId FK
        bit IsActive
        nvarchar UserId
    }
    CargoEvents {
        bigint CargoEventId PK
        nvarchar ActorRole
        int CargoHubId FK
        int CargoShipmentId FK
        datetime2 CreatedAt
        nvarchar CreatedBy
        nvarchar Note
        nvarchar Status
    }
    CargoHubs {
        int CargoHubId PK
        nvarchar AddressLine
        int CapacityPerDay
        nvarchar Code
        nvarchar District
        nvarchar HubName
        bit IsActive
        nvarchar Kind
        decimal Lat
        decimal Lon
        nvarchar OpeningHours
        nvarchar Phone
    }
    CargoShipments {
        int CargoShipmentId PK
        nvarchar AddressLine
        nvarchar CourierUserId
        datetime2 CreatedAt
        datetime2 DeliveredAt
        decimal Desi
        int DistributionZoneId FK
        nvarchar District
        decimal Lat
        decimal Lon
        int MerchantId FK
        nvarchar Neighbourhood
        int OriginHubId FK
        nvarchar RecipientName
        nvarchar RecipientPhone
        varbinary RowVersion
        nvarchar SenderName
        nvarchar SenderPhone
        nvarchar Status
        nvarchar TrackingNo
        nvarchar TrackingToken
        datetime2 UpdatedAt
        decimal WeightKg
    }
    DistributionZoneAreas {
        int DistributionZoneAreaId PK
        decimal CenterLat
        decimal CenterLon
        int DistributionZoneId FK
        nvarchar District
        nvarchar Neighbourhood
    }
    DistributionZones {
        int DistributionZoneId PK
        int CargoHubId FK
        nvarchar Code
        nvarchar District
        bit IsActive
        nvarchar ZoneName
    }
    CargoHubs |o--o{ CargoEvents : "CargoHubId"
    CargoHubs ||--o{ CargoShipments : "OriginHubId"
    CargoHubs ||--o{ DistributionZones : "CargoHubId"
    CargoShipments ||--o{ CargoEvents : "CargoShipmentId"
    DistributionZones |o--o{ CargoShipments : "DistributionZoneId"
    DistributionZones ||--o{ CargoCourierZones : "DistributionZoneId"
    DistributionZones ||--o{ DistributionZoneAreas : "DistributionZoneId"
    Merchants ||--o{ CargoShipments : "MerchantId"
```

## Açılış sitesi ve servis durumu

```mermaid
erDiagram
    QuoteRequests {
        int QuoteRequestId PK
        nvarchar Company
        datetime2 CreatedAt
        nvarchar Email
        nvarchar FullName
        nvarchar Language
        nvarchar Message
        nvarchar Modes
        nvarchar MonthlyVolume
        nvarchar Phone
        nvarchar Status
    }
    ServiceHealthSamples {
        bigint ServiceHealthSampleId PK
        datetime2 CheckedAtUtc
        int ResponseMs
        nvarchar Service
        nvarchar Status
    }
    ServiceIncidents {
        int ServiceIncidentId PK
        bit IsAutomatic
        datetime2 ResolvedUtc
        nvarchar Service
        datetime2 StartedUtc
        nvarchar Status
        nvarchar Title
        nvarchar Updates
    }
```

## Tüm tablolar

```mermaid
erDiagram
    ApiKeys {
        int ApiKeyId PK
        datetime2 CreatedAt
        bit IsActive
        nvarchar KeyHash
        nvarchar KeyPrefix
        datetime2 LastUsedAt
        int MerchantId FK
        nvarchar Name
        nvarchar Scopes
    }
    AuditLogs {
        bigint AuditLogId PK
        nvarchar ActionName
        datetime2 CreatedAt
        nvarchar Detail
        nvarchar EntityId
        nvarchar EntityName
        nvarchar UserId
    }
    CargoCourierZones {
        int CargoCourierZoneId PK
        nvarchar CourierName
        int DistributionZoneId FK
        bit IsActive
        nvarchar UserId
    }
    CargoEvents {
        bigint CargoEventId PK
        nvarchar ActorRole
        int CargoHubId FK
        int CargoShipmentId FK
        datetime2 CreatedAt
        nvarchar CreatedBy
        nvarchar Note
        nvarchar Status
    }
    CargoHubs {
        int CargoHubId PK
        nvarchar AddressLine
        int CapacityPerDay
        nvarchar Code
        nvarchar District
        nvarchar HubName
        bit IsActive
        nvarchar Kind
        decimal Lat
        decimal Lon
        nvarchar OpeningHours
        nvarchar Phone
    }
    CargoShipments {
        int CargoShipmentId PK
        nvarchar AddressLine
        nvarchar CourierUserId
        datetime2 CreatedAt
        datetime2 DeliveredAt
        decimal Desi
        int DistributionZoneId FK
        nvarchar District
        decimal Lat
        decimal Lon
        int MerchantId FK
        nvarchar Neighbourhood
        int OriginHubId FK
        nvarchar RecipientName
        nvarchar RecipientPhone
        varbinary RowVersion
        nvarchar SenderName
        nvarchar SenderPhone
        nvarchar Status
        nvarchar TrackingNo
        nvarchar TrackingToken
        datetime2 UpdatedAt
        decimal WeightKg
    }
    Carriers {
        int CarrierId PK
        nvarchar CarrierName
        nvarchar Code
        nvarchar Mode
    }
    CartItems {
        int CartItemId PK
        int CartId FK
        int ProductId FK
        int Quantity
        decimal UnitPrice
    }
    Carts {
        int CartId PK
        datetime2 CreatedAt
        int CustomerId FK
        nvarchar Status
    }
    Compensations {
        int CompensationId PK
        decimal Amount
        datetime2 CreatedAt
        int CustomerId FK
        int IncidentId FK
        nvarchar Status
    }
    Coupons {
        int CouponId PK
        nvarchar Code
        nvarchar DiscountType
        decimal DiscountValue
        bit IsActive
        int MaxUses
        int UsedCount
        date ValidFrom
        date ValidTo
    }
    CourierDocuments {
        int CourierDocumentId PK
        nvarchar ContentType
        int CourierId FK
        nvarchar DocumentNo
        nvarchar DocumentType
        date ExpiryDate
        int FileSizeBytes
        nvarchar OriginalFileName
        nvarchar Status
        nvarchar StoredFileName
        datetime2 UploadedAt
    }
    CourierLocations {
        bigint CourierLocationId PK
        int CourierId FK
        decimal Lat
        decimal Lng
        datetime2 RecordedAt
        decimal SpeedKmh
    }
    Couriers {
        int CourierId PK
        nvarchar FullName
        date HireDate
        int HubId FK
        bit IsActive
        int MaxActiveOrders
        nvarchar Phone
        nvarchar Status
        nvarchar UserId
        int VehicleId FK
    }
    CourierShifts {
        int CourierShiftId PK
        int CourierId FK
        date ShiftDate
        int ShiftId FK
    }
    CourierZones {
        int CourierId PK, FK
        int ZoneId PK, FK
    }
    CustomerAddresses {
        int AddressId PK
        nvarchar AddressLine
        int CustomerId FK
        bit IsDefault
        decimal Lat
        decimal Lng
        nvarchar Title
        int ZoneId FK
    }
    Customers {
        int CustomerId PK
        datetime2 CreatedAt
        nvarchar CustomerType
        nvarchar Email
        nvarchar FullName
        nvarchar Phone
        nvarchar UserId
    }
    Deliveries {
        int DeliveryId PK
        datetime2 AssignedAt
        int CourierId FK
        datetime2 DeliveredAt
        int EstimatedMinutes
        int FailureReasonId FK
        nvarchar Note
        int OrderId FK
        datetime2 PickedUpAt
        nvarchar Status
        decimal TrafficFactor
    }
    DeliveryEvents {
        int DeliveryEventId PK
        datetime2 CreatedAt
        nvarchar CreatedBy
        int DeliveryId FK
        decimal Lat
        decimal Lng
        nvarchar NewStatus
        nvarchar Note
        nvarchar OldStatus
    }
    DistributionZoneAreas {
        int DistributionZoneAreaId PK
        decimal CenterLat
        decimal CenterLon
        int DistributionZoneId FK
        nvarchar District
        nvarchar Neighbourhood
    }
    DistributionZones {
        int DistributionZoneId PK
        int CargoHubId FK
        nvarchar Code
        nvarchar District
        bit IsActive
        nvarchar ZoneName
    }
    FailureReasons {
        int FailureReasonId PK
        nvarchar ReasonName
    }
    FuelLogs {
        int FuelLogId PK
        int CourierId FK
        decimal Liters
        date LogDate
        int OdometerKm
        decimal TotalCost
        int VehicleId FK
    }
    Hubs {
        int HubId PK
        nvarchar AddressLine
        nvarchar HubName
        bit IsActive
        decimal Lat
        decimal Lng
        int ZoneId FK
    }
    Incidents {
        int IncidentId PK
        int CourierId FK
        datetime2 CreatedAt
        int DeliveryId FK
        nvarchar Description
        int IncidentTypeId FK
        int OrderId FK
        datetime2 ResolvedAt
        nvarchar Severity
        nvarchar Status
    }
    IncidentTypes {
        int IncidentTypeId PK
        nvarchar Code
        nvarchar TypeName
    }
    Invoices {
        int InvoiceId PK
        nvarchar Currency
        nvarchar InvoiceNo
        date IssueDate
        int MerchantId FK
        int OrderId FK
        date PeriodStart
        decimal Subtotal
        decimal TaxAmount
        decimal Total
    }
    Locations {
        int LocationId PK
        nvarchar Code
        nvarchar Country
        decimal GeofenceKm
        nvarchar Kind
        decimal Lat
        nvarchar LocationName
        decimal Lon
    }
    MerchantAddOns {
        int MerchantAddOnId PK
        nvarchar AddOnCode
        datetime2 ChangedAt
        nvarchar ChangedBy
        bit IsEnabled
        int MerchantId FK
    }
    Merchants {
        int MerchantId PK
        nvarchar AddressLine
        nvarchar Email
        bit IsActive
        nvarchar MerchantName
        nvarchar Phone
        int SectorProfileId FK
        nvarchar TaxNumber
        int ZoneId FK
    }
    MilestoneTemplates {
        int MilestoneTemplateId PK
        nvarchar AutoLocationCode
        nvarchar AutoRule
        nvarchar ButtonTr
        nvarchar Code
        nvarchar Effect
        nvarchar Mode
        nvarchar NameTr
        int Seq
        nvarchar Source
    }
    Notifications {
        int NotificationId PK
        nvarchar Body
        nvarchar Channel
        datetime2 CreatedAt
        nvarchar DeliveryStatus
        bit IsRead
        int OrderId FK
        nvarchar Recipient
        nvarchar Title
        nvarchar UserId
    }
    OrderItems {
        int OrderItemId PK
        nvarchar ItemName
        int OrderId FK
        int ProductId FK
        int Quantity
        decimal UnitPrice
        decimal WeightKg
    }
    Orders {
        int OrderId PK
        int CouponId FK
        datetime2 CreatedAt
        int CustomerId FK
        int DeliveryAddressId FK
        decimal DeliveryFee
        decimal DiscountAmount
        decimal DistanceKm
        nvarchar ExternalRef
        int HubId FK
        nvarchar IdempotencyKey
        int MerchantId FK
        nvarchar Notes
        nvarchar OrderNo
        int OrderStatusId FK
        int PackageTypeId FK
        datetime2 PromisedAt
        varbinary RowVersion
        int SlaPolicyId FK
        decimal TotalAmount
        nvarchar TrackingToken
        decimal WeightKg
    }
    OrderStatuses {
        int OrderStatusId PK
        nvarchar Code
        bit IsFinal
        int SortOrder
        nvarchar StatusName
    }
    OrderStatusTransitions {
        int OrderStatusTransitionId PK
        nvarchar AllowedRole
        int FromStatusId FK
        int SectorProfileId FK
        int ToStatusId FK
    }
    PackageTypes {
        int PackageTypeId PK
        bit IsFragile
        decimal MaxWeightKg
        nvarchar TypeName
    }
    PaymentMethods {
        int PaymentMethodId PK
        bit IsActive
        nvarchar MethodName
    }
    Payments {
        int PaymentId PK
        decimal Amount
        int OrderId FK
        datetime2 PaidAt
        int PaymentMethodId FK
        nvarchar Status
    }
    Plans {
        int PlanId PK
        nvarchar Code
        nvarchar FeaturesJson
        bit IsActive
        int MonthlyOrderQuota
        decimal MonthlyPriceUsd
        decimal OverageUsdPerOrder
        nvarchar PlanName
        int RequestsPerMinute
    }
    PositionSnapshots {
        bigint PositionSnapshotId PK
        int AltitudeFt
        decimal Heading
        decimal Lat
        decimal Lon
        datetime2 RecordedAt
        nvarchar Source
        decimal SpeedKmh
        int TransportUnitId FK
    }
    PricingRules {
        int PricingRuleId PK
        decimal BaseFee
        bit IsActive
        decimal MinFee
        decimal PerKgFee
        decimal PerKmFee
        nvarchar RuleName
        int ZoneId FK
    }
    ProductCategories {
        int ProductCategoryId PK
        nvarchar CategoryName
    }
    Products {
        int ProductId PK
        bit IsActive
        int MerchantId FK
        decimal Price
        int ProductCategoryId FK
        nvarchar ProductName
        nvarchar Sku
        int StockQty
        decimal WeightKg
    }
    QuoteRequests {
        int QuoteRequestId PK
        nvarchar Company
        datetime2 CreatedAt
        nvarchar Email
        nvarchar FullName
        nvarchar Language
        nvarchar Message
        nvarchar Modes
        nvarchar MonthlyVolume
        nvarchar Phone
        nvarchar Status
    }
    Ratings {
        int RatingId PK
        nvarchar Comment
        datetime2 CreatedAt
        int CustomerId FK
        int DeliveryId FK
        int Score
    }
    ReturnRequests {
        int ReturnRequestId PK
        datetime2 CreatedAt
        int CustomerId FK
        int OrderId FK
        nvarchar Reason
        nvarchar Status
    }
    RoutePlans {
        int RoutePlanId PK
        int CourierId FK
        int EstimatedMinutes
        date PlanDate
        nvarchar Status
        decimal TotalDistanceKm
    }
    RouteStops {
        int RouteStopId PK
        datetime2 ActualArrival
        int DeliveryId FK
        datetime2 PlannedArrival
        int RoutePlanId FK
        int StopOrder
    }
    SectorProfiles {
        int SectorProfileId PK
        nvarchar AccentColor
        nvarchar Code
        bit IsActive
        nvarchar ItemTerm
        nvarchar MapLayer
        nvarchar ProfileName
        nvarchar UnitTerm
    }
    ServiceHealthSamples {
        bigint ServiceHealthSampleId PK
        datetime2 CheckedAtUtc
        int ResponseMs
        nvarchar Service
        nvarchar Status
    }
    ServiceIncidents {
        int ServiceIncidentId PK
        bit IsAutomatic
        datetime2 ResolvedUtc
        nvarchar Service
        datetime2 StartedUtc
        nvarchar Status
        nvarchar Title
        nvarchar Updates
    }
    Shifts {
        int ShiftId PK
        time EndTime
        nvarchar ShiftName
        time StartTime
    }
    ShipmentCharges {
        int ShipmentChargeId PK
        datetime2 AccruedAt
        decimal Amount
        nvarchar Currency
        nvarchar Kind
        int ShipmentId FK
    }
    ShipmentDocuments {
        int ShipmentDocumentId PK
        datetime2 IssuedAt
        nvarchar Kind
        nvarchar Number
        int ShipmentEquipmentId FK
        int ShipmentId FK
        datetime2 SupersededAt
    }
    ShipmentEquipment {
        int ShipmentEquipmentId PK
        nvarchar Kind
        nvarchar Number
        nvarchar SealNo
        int ShipmentId FK
        decimal WeightKg
    }
    ShipmentLegs {
        int ShipmentLegId PK
        datetime2 ActualArrival
        datetime2 ActualDeparture
        int FromLocationId FK
        datetime2 PlannedArrival
        datetime2 PlannedDeparture
        int Seq
        int ShipmentId FK
        int ToLocationId FK
        int TransportUnitId FK
    }
    ShipmentMilestones {
        int ShipmentMilestoneId PK
        datetime2 ActualAt
        int LocationId FK
        int MilestoneTemplateId FK
        nvarchar Note
        datetime2 PlannedAt
        nvarchar RecordedByUserId
        int ShipmentId FK
        nvarchar Source
        nvarchar Status
    }
    Shipments {
        int ShipmentId PK
        nvarchar CargoDescription
        int CarrierId FK
        nvarchar Consignee
        datetime2 CreatedAt
        int CurrentMilestoneSeq
        int DestinationLocationId FK
        nvarchar ExternalRef
        int FreeDays
        nvarchar InternalNote
        int MerchantId FK
        nvarchar Mode
        int OriginLocationId FK
        int Pieces
        nvarchar ReferenceNo
        varbinary RowVersion
        nvarchar Shipper
        nvarchar Status
        nvarchar TrackingToken
        int TransportUnitId FK
        decimal WeightKg
    }
    SlaPolicies {
        int SlaPolicyId PK
        nvarchar Code
        nvarchar PolicyName
        int TargetMinutes
        int WarnMinutes
    }
    Subscriptions {
        int SubscriptionId PK
        int MerchantId FK
        int PlanId FK
        datetime2 StartedAt
        nvarchar Status
    }
    TrafficSnapshots {
        int TrafficSnapshotId PK
        tinyint HourOfDay
        decimal TrafficFactor
        int ZoneId FK
    }
    TransportUnits {
        int TransportUnitId PK
        int CarrierId FK
        nvarchar ExternalTrackId
        bit IsSimulated
        nvarchar Kind
        nvarchar Mode
        nvarchar Ref
        nvarchar UnitName
    }
    UsageCounters {
        int UsageCounterId PK
        int AiCalls
        int ApiCalls
        int MerchantId FK
        int OrderCount
        int OverageOrders
        date PeriodStart
    }
    VehicleMaintenance {
        int MaintenanceId PK
        decimal Cost
        nvarchar Description
        date MaintenanceDate
        nvarchar MaintenanceType
        int VehicleId FK
    }
    Vehicles {
        int VehicleId PK
        nvarchar Brand
        int HubId FK
        nvarchar Model
        nvarchar PlateNo
        nvarchar Status
        int VehicleTypeId FK
    }
    VehicleTypes {
        int VehicleTypeId PK
        decimal AvgSpeedKmh
        decimal MaxLoadKg
        nvarchar TypeName
    }
    WebhookDeliveries {
        bigint WebhookDeliveryId PK
        int Attempts
        datetime2 CreatedAt
        nvarchar EventType
        nvarchar LastError
        int LastStatusCode
        datetime2 NextAttemptAt
        int OrderId FK
        nvarchar Payload
        bit Success
        int WebhookEndpointId FK
    }
    WebhookEndpoints {
        int WebhookEndpointId PK
        datetime2 CreatedAt
        bit IsActive
        int MerchantId FK
        nvarchar Secret
        nvarchar Url
    }
    Zones {
        int ZoneId PK
        decimal CenterLat
        decimal CenterLng
        nvarchar City
        bit IsActive
        decimal TrafficFactor
        nvarchar ZoneName
    }
    CargoHubs |o--o{ CargoEvents : "CargoHubId"
    CargoHubs ||--o{ CargoShipments : "OriginHubId"
    CargoHubs ||--o{ DistributionZones : "CargoHubId"
    CargoShipments ||--o{ CargoEvents : "CargoShipmentId"
    Carriers |o--o{ Shipments : "CarrierId"
    Carriers |o--o{ TransportUnits : "CarrierId"
    Carts ||--o{ CartItems : "CartId"
    Coupons |o--o{ Orders : "CouponId"
    Couriers |o--o{ Deliveries : "CourierId"
    Couriers |o--o{ FuelLogs : "CourierId"
    Couriers |o--o{ Incidents : "CourierId"
    Couriers ||--o{ CourierDocuments : "CourierId"
    Couriers ||--o{ CourierLocations : "CourierId"
    Couriers ||--o{ CourierShifts : "CourierId"
    Couriers ||--o{ CourierZones : "CourierId"
    Couriers ||--o{ RoutePlans : "CourierId"
    CustomerAddresses ||--o{ Orders : "DeliveryAddressId"
    Customers ||--o{ Carts : "CustomerId"
    Customers ||--o{ Compensations : "CustomerId"
    Customers ||--o{ CustomerAddresses : "CustomerId"
    Customers ||--o{ Orders : "CustomerId"
    Customers ||--o{ Ratings : "CustomerId"
    Customers ||--o{ ReturnRequests : "CustomerId"
    Deliveries |o--o{ Incidents : "DeliveryId"
    Deliveries ||--o{ DeliveryEvents : "DeliveryId"
    Deliveries ||--o{ RouteStops : "DeliveryId"
    Deliveries ||--o| Ratings : "DeliveryId"
    DistributionZones |o--o{ CargoShipments : "DistributionZoneId"
    DistributionZones ||--o{ CargoCourierZones : "DistributionZoneId"
    DistributionZones ||--o{ DistributionZoneAreas : "DistributionZoneId"
    FailureReasons |o--o{ Deliveries : "FailureReasonId"
    Hubs |o--o{ Couriers : "HubId"
    Hubs |o--o{ Orders : "HubId"
    Hubs |o--o{ Vehicles : "HubId"
    IncidentTypes ||--o{ Incidents : "IncidentTypeId"
    Incidents ||--o{ Compensations : "IncidentId"
    Locations |o--o{ ShipmentMilestones : "LocationId"
    Locations ||--o{ ShipmentLegs : "FromLocationId"
    Locations ||--o{ ShipmentLegs : "ToLocationId"
    Locations ||--o{ Shipments : "DestinationLocationId"
    Locations ||--o{ Shipments : "OriginLocationId"
    Merchants |o--o{ Invoices : "MerchantId"
    Merchants |o--o{ Orders : "MerchantId"
    Merchants ||--o{ ApiKeys : "MerchantId"
    Merchants ||--o{ CargoShipments : "MerchantId"
    Merchants ||--o{ MerchantAddOns : "MerchantId"
    Merchants ||--o{ Products : "MerchantId"
    Merchants ||--o{ Shipments : "MerchantId"
    Merchants ||--o{ Subscriptions : "MerchantId"
    Merchants ||--o{ UsageCounters : "MerchantId"
    Merchants ||--o{ WebhookEndpoints : "MerchantId"
    MilestoneTemplates ||--o{ ShipmentMilestones : "MilestoneTemplateId"
    OrderStatuses ||--o{ OrderStatusTransitions : "FromStatusId"
    OrderStatuses ||--o{ OrderStatusTransitions : "ToStatusId"
    OrderStatuses ||--o{ Orders : "OrderStatusId"
    Orders |o--o{ Invoices : "OrderId"
    Orders |o--o{ Notifications : "OrderId"
    Orders |o--o{ WebhookDeliveries : "OrderId"
    Orders ||--o{ Deliveries : "OrderId"
    Orders ||--o{ Incidents : "OrderId"
    Orders ||--o{ OrderItems : "OrderId"
    Orders ||--o{ Payments : "OrderId"
    Orders ||--o| ReturnRequests : "OrderId"
    PackageTypes ||--o{ Orders : "PackageTypeId"
    PaymentMethods ||--o{ Payments : "PaymentMethodId"
    Plans ||--o{ Subscriptions : "PlanId"
    ProductCategories ||--o{ Products : "ProductCategoryId"
    Products |o--o{ OrderItems : "ProductId"
    Products ||--o{ CartItems : "ProductId"
    RoutePlans ||--o{ RouteStops : "RoutePlanId"
    SectorProfiles |o--o{ Merchants : "SectorProfileId"
    SectorProfiles ||--o{ OrderStatusTransitions : "SectorProfileId"
    Shifts ||--o{ CourierShifts : "ShiftId"
    ShipmentEquipment |o--o{ ShipmentDocuments : "ShipmentEquipmentId"
    Shipments ||--o{ ShipmentCharges : "ShipmentId"
    Shipments ||--o{ ShipmentDocuments : "ShipmentId"
    Shipments ||--o{ ShipmentEquipment : "ShipmentId"
    Shipments ||--o{ ShipmentLegs : "ShipmentId"
    Shipments ||--o{ ShipmentMilestones : "ShipmentId"
    SlaPolicies ||--o{ Orders : "SlaPolicyId"
    TransportUnits |o--o{ ShipmentLegs : "TransportUnitId"
    TransportUnits |o--o{ Shipments : "TransportUnitId"
    TransportUnits ||--o{ PositionSnapshots : "TransportUnitId"
    VehicleTypes ||--o{ Vehicles : "VehicleTypeId"
    Vehicles |o--o{ Couriers : "VehicleId"
    Vehicles ||--o{ FuelLogs : "VehicleId"
    Vehicles ||--o{ VehicleMaintenance : "VehicleId"
    WebhookEndpoints ||--o{ WebhookDeliveries : "WebhookEndpointId"
    Zones |o--o{ PricingRules : "ZoneId"
    Zones ||--o{ CourierZones : "ZoneId"
    Zones ||--o{ CustomerAddresses : "ZoneId"
    Zones ||--o{ Hubs : "ZoneId"
    Zones ||--o{ Merchants : "ZoneId"
    Zones ||--o{ TrafficSnapshots : "ZoneId"
```

