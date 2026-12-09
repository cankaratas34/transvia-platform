/* =====================================================================
   KuryeOps veritabanı (SQL Server) - Database-First için kurulum betiği
   43 tablo + 3 görünüm. Boş bir sunucuda bir kez çalıştırın.
   Not: Couriers.UserId ve Customers.UserId, Identity'nin AspNetUsers.Id
   değerini tutar. Identity tabloları ayrı DbContext ile (migration)
   kurulduğu için bu kolonlarda bilinçli olarak FOREIGN KEY yoktur.
   ===================================================================== */
If DB_ID('KuryeOpsDb') Is Null
	Create Database KuryeOpsDb;
Go
Use KuryeOpsDb;
Go

/* ---------- Genel ve sistem tabloları ---------- */
Create Table SectorProfiles
(
	SectorProfileId Int Identity Not Null Constraint PK_SectorProfiles Primary Key,
	Code Nvarchar(30) Not Null Constraint UQ_SectorProfiles_Code Unique,
	ProfileName Nvarchar(60) Not Null,
	AccentColor Nvarchar(9) Not Null Constraint DF_SectorProfiles_Accent Default('#ff7a1a'),
	UnitTerm Nvarchar(30) Not Null,
	ItemTerm Nvarchar(30) Not Null,
	MapLayer Nvarchar(10) Not Null Constraint DF_SectorProfiles_MapLayer Default('city'),
	IsActive Bit Not Null Constraint DF_SectorProfiles_IsActive Default(1),
	Constraint CK_SectorProfiles_MapLayer Check(MapLayer In ('city','sea'))
)
Go
Create Table Zones
(
	ZoneId Int Identity Not Null Constraint PK_Zones Primary Key,
	ZoneName Nvarchar(80) Not Null Constraint UQ_Zones_ZoneName Unique,
	City Nvarchar(60) Not Null Constraint DF_Zones_City Default(N'İstanbul'),
	CenterLat Decimal(9,6) Not Null,
	CenterLng Decimal(9,6) Not Null,
	IsActive Bit Not Null Constraint DF_Zones_IsActive Default(1),
	Constraint CK_Zones_Lat Check(CenterLat Between -90 And 90),
	Constraint CK_Zones_Lng Check(CenterLng Between -180 And 180)
)
Go
Create Table VehicleTypes
(
	VehicleTypeId Int Identity Not Null Constraint PK_VehicleTypes Primary Key,
	TypeName Nvarchar(50) Not Null Constraint UQ_VehicleTypes_TypeName Unique,
	MaxLoadKg Decimal(8,2) Not Null,
	AvgSpeedKmh Decimal(5,1) Not Null,
	Constraint CK_VehicleTypes_Load Check(MaxLoadKg > 0),
	Constraint CK_VehicleTypes_Speed Check(AvgSpeedKmh > 0)
)
Go
Create Table Hubs
(
	HubId Int Identity Not Null Constraint PK_Hubs Primary Key,
	HubName Nvarchar(80) Not Null Constraint UQ_Hubs_HubName Unique,
	ZoneId Int Not Null,
	AddressLine Nvarchar(250) Null,
	Lat Decimal(9,6) Not Null,
	Lng Decimal(9,6) Not Null,
	IsActive Bit Not Null Constraint DF_Hubs_IsActive Default(1),
	Constraint FK_Hubs_Zones Foreign Key(ZoneId) References Zones(ZoneId)
)
Go
Create Table Vehicles
(
	VehicleId Int Identity Not Null Constraint PK_Vehicles Primary Key,
	VehicleTypeId Int Not Null,
	HubId Int Null,
	PlateNo Nvarchar(20) Not Null Constraint UQ_Vehicles_PlateNo Unique,
	Brand Nvarchar(50) Null,
	Model Nvarchar(50) Null,
	Status Nvarchar(20) Not Null Constraint DF_Vehicles_Status Default('Available'),
	Constraint FK_Vehicles_VehicleTypes Foreign Key(VehicleTypeId) References VehicleTypes(VehicleTypeId),
	Constraint FK_Vehicles_Hubs Foreign Key(HubId) References Hubs(HubId),
	Constraint CK_Vehicles_Status Check(Status In ('Available','InUse','Maintenance','Retired'))
)
Go
Create Table Shifts
(
	ShiftId Int Identity Not Null Constraint PK_Shifts Primary Key,
	ShiftName Nvarchar(50) Not Null Constraint UQ_Shifts_ShiftName Unique,
	StartTime Time(0) Not Null,
	EndTime Time(0) Not Null
)
Go
Create Table Couriers
(
	CourierId Int Identity Not Null Constraint PK_Couriers Primary Key,
	UserId Nvarchar(450) Null,
	FullName Nvarchar(100) Not Null,
	Phone Nvarchar(20) Not Null,
	VehicleId Int Null,
	HubId Int Null,
	MaxActiveOrders Int Not Null Constraint DF_Couriers_MaxActive Default(4),
	Status Nvarchar(20) Not Null Constraint DF_Couriers_Status Default('Offline'),
	HireDate Date Not Null Constraint DF_Couriers_HireDate Default(SysDateTime()),
	IsActive Bit Not Null Constraint DF_Couriers_IsActive Default(1),
	Constraint FK_Couriers_Vehicles Foreign Key(VehicleId) References Vehicles(VehicleId),
	Constraint FK_Couriers_Hubs Foreign Key(HubId) References Hubs(HubId),
	Constraint CK_Couriers_MaxActive Check(MaxActiveOrders Between 1 And 20),
	Constraint CK_Couriers_Status Check(Status In ('Offline','Available','Busy','OnBreak'))
)
Go
Create Table CourierZones
(
	CourierId Int Not Null,
	ZoneId Int Not Null,
	Constraint PK_CourierZones Primary Key(CourierId, ZoneId),
	Constraint FK_CourierZones_Couriers Foreign Key(CourierId) References Couriers(CourierId),
	Constraint FK_CourierZones_Zones Foreign Key(ZoneId) References Zones(ZoneId)
)
Go
Create Table CourierShifts
(
	CourierShiftId Int Identity Not Null Constraint PK_CourierShifts Primary Key,
	CourierId Int Not Null,
	ShiftId Int Not Null,
	ShiftDate Date Not Null,
	Constraint FK_CourierShifts_Couriers Foreign Key(CourierId) References Couriers(CourierId),
	Constraint FK_CourierShifts_Shifts Foreign Key(ShiftId) References Shifts(ShiftId),
	Constraint UQ_CourierShifts Unique(CourierId, ShiftId, ShiftDate)
)
Go

/* ---------- Müşteri, satıcı ve ürün kataloğu ---------- */
Create Table Customers
(
	CustomerId Int Identity Not Null Constraint PK_Customers Primary Key,
	UserId Nvarchar(450) Null,
	FullName Nvarchar(100) Not Null,
	Email Nvarchar(150) Not Null Constraint UQ_Customers_Email Unique,
	Phone Nvarchar(20) Null,
	CustomerType Nvarchar(15) Not Null Constraint DF_Customers_Type Default('Individual'),
	CreatedAt Datetime2(0) Not Null Constraint DF_Customers_CreatedAt Default(SysDateTime()),
	Constraint CK_Customers_Type Check(CustomerType In ('Individual','Business'))
)
Go
Create Table CustomerAddresses
(
	AddressId Int Identity Not Null Constraint PK_CustomerAddresses Primary Key,
	CustomerId Int Not Null,
	ZoneId Int Not Null,
	Title Nvarchar(50) Not Null,
	AddressLine Nvarchar(250) Not Null,
	Lat Decimal(9,6) Null,
	Lng Decimal(9,6) Null,
	IsDefault Bit Not Null Constraint DF_CustomerAddresses_Default Default(0),
	Constraint FK_CustomerAddresses_Customers Foreign Key(CustomerId) References Customers(CustomerId),
	Constraint FK_CustomerAddresses_Zones Foreign Key(ZoneId) References Zones(ZoneId)
)
Go
Create Table Merchants
(
	MerchantId Int Identity Not Null Constraint PK_Merchants Primary Key,
	MerchantName Nvarchar(120) Not Null Constraint UQ_Merchants_Name Unique,
	Phone Nvarchar(20) Null,
	ZoneId Int Not Null,
	AddressLine Nvarchar(250) Null,
	IsActive Bit Not Null Constraint DF_Merchants_IsActive Default(1),
	Constraint FK_Merchants_Zones Foreign Key(ZoneId) References Zones(ZoneId)
)
Go
Create Table ProductCategories
(
	ProductCategoryId Int Identity Not Null Constraint PK_ProductCategories Primary Key,
	CategoryName Nvarchar(80) Not Null Constraint UQ_ProductCategories_Name Unique
)
Go
Create Table Products
(
	ProductId Int Identity Not Null Constraint PK_Products Primary Key,
	MerchantId Int Not Null,
	ProductCategoryId Int Not Null,
	ProductName Nvarchar(120) Not Null,
	Sku Nvarchar(30) Not Null Constraint UQ_Products_Sku Unique,
	Price Decimal(10,2) Not Null,
	WeightKg Decimal(8,2) Not Null Constraint DF_Products_Weight Default(0.5),
	StockQty Int Not Null Constraint DF_Products_Stock Default(0),
	IsActive Bit Not Null Constraint DF_Products_IsActive Default(1),
	Constraint FK_Products_Merchants Foreign Key(MerchantId) References Merchants(MerchantId),
	Constraint FK_Products_Categories Foreign Key(ProductCategoryId) References ProductCategories(ProductCategoryId),
	Constraint CK_Products_Price Check(Price >= 0),
	Constraint CK_Products_Stock Check(StockQty >= 0)
)
Go
Create Table Carts
(
	CartId Int Identity Not Null Constraint PK_Carts Primary Key,
	CustomerId Int Not Null,
	Status Nvarchar(15) Not Null Constraint DF_Carts_Status Default('Open'),
	CreatedAt Datetime2(0) Not Null Constraint DF_Carts_CreatedAt Default(SysDateTime()),
	Constraint FK_Carts_Customers Foreign Key(CustomerId) References Customers(CustomerId),
	Constraint CK_Carts_Status Check(Status In ('Open','CheckedOut','Abandoned'))
)
Go
Create Table CartItems
(
	CartItemId Int Identity Not Null Constraint PK_CartItems Primary Key,
	CartId Int Not Null,
	ProductId Int Not Null,
	Quantity Int Not Null,
	UnitPrice Decimal(10,2) Not Null,
	Constraint FK_CartItems_Carts Foreign Key(CartId) References Carts(CartId),
	Constraint FK_CartItems_Products Foreign Key(ProductId) References Products(ProductId),
	Constraint UQ_CartItems_CartProduct Unique(CartId, ProductId),
	Constraint CK_CartItems_Quantity Check(Quantity > 0),
	Constraint CK_CartItems_Price Check(UnitPrice >= 0)
)
Go

/* ---------- Sipariş yapılandırma tabloları ---------- */
Create Table PackageTypes
(
	PackageTypeId Int Identity Not Null Constraint PK_PackageTypes Primary Key,
	TypeName Nvarchar(50) Not Null Constraint UQ_PackageTypes_Name Unique,
	MaxWeightKg Decimal(8,2) Not Null,
	IsFragile Bit Not Null Constraint DF_PackageTypes_Fragile Default(0),
	Constraint CK_PackageTypes_Weight Check(MaxWeightKg > 0)
)
Go
Create Table SlaPolicies
(
	SlaPolicyId Int Identity Not Null Constraint PK_SlaPolicies Primary Key,
	PolicyName Nvarchar(50) Not Null Constraint UQ_SlaPolicies_Name Unique,
	TargetMinutes Int Not Null,
	WarnMinutes Int Not Null,
	Constraint CK_SlaPolicies_Target Check(TargetMinutes > 0),
	Constraint CK_SlaPolicies_Warn Check(WarnMinutes > 0 And WarnMinutes <= TargetMinutes)
)
Go
Create Table OrderStatuses
(
	OrderStatusId Int Identity Not Null Constraint PK_OrderStatuses Primary Key,
	Code Nvarchar(20) Not Null Constraint UQ_OrderStatuses_Code Unique,
	StatusName Nvarchar(50) Not Null,
	SortOrder Int Not Null,
	IsFinal Bit Not Null Constraint DF_OrderStatuses_IsFinal Default(0)
)
Go
Create Table PricingRules
(
	PricingRuleId Int Identity Not Null Constraint PK_PricingRules Primary Key,
	RuleName Nvarchar(80) Not Null Constraint UQ_PricingRules_Name Unique,
	ZoneId Int Null,
	BaseFee Decimal(10,2) Not Null,
	PerKmFee Decimal(10,2) Not Null,
	PerKgFee Decimal(10,2) Not Null Constraint DF_PricingRules_PerKg Default(0),
	MinFee Decimal(10,2) Not Null Constraint DF_PricingRules_MinFee Default(0),
	IsActive Bit Not Null Constraint DF_PricingRules_IsActive Default(1),
	Constraint FK_PricingRules_Zones Foreign Key(ZoneId) References Zones(ZoneId),
	Constraint CK_PricingRules_Fees Check(BaseFee >= 0 And PerKmFee >= 0 And PerKgFee >= 0 And MinFee >= 0)
)
Go
Create Table Coupons
(
	CouponId Int Identity Not Null Constraint PK_Coupons Primary Key,
	Code Nvarchar(30) Not Null Constraint UQ_Coupons_Code Unique,
	DiscountType Nvarchar(10) Not Null,
	DiscountValue Decimal(10,2) Not Null,
	ValidFrom Date Not Null,
	ValidTo Date Not Null,
	MaxUses Int Not Null Constraint DF_Coupons_MaxUses Default(100),
	UsedCount Int Not Null Constraint DF_Coupons_UsedCount Default(0),
	IsActive Bit Not Null Constraint DF_Coupons_IsActive Default(1),
	Constraint CK_Coupons_Type Check(DiscountType In ('Percent','Amount')),
	Constraint CK_Coupons_Value Check(DiscountValue > 0),
	Constraint CK_Coupons_Dates Check(ValidTo >= ValidFrom),
	Constraint CK_Coupons_Uses Check(UsedCount >= 0 And UsedCount <= MaxUses)
)
Go
Create Table PaymentMethods
(
	PaymentMethodId Int Identity Not Null Constraint PK_PaymentMethods Primary Key,
	MethodName Nvarchar(50) Not Null Constraint UQ_PaymentMethods_Name Unique,
	IsActive Bit Not Null Constraint DF_PaymentMethods_IsActive Default(1)
)
Go
Create Table FailureReasons
(
	FailureReasonId Int Identity Not Null Constraint PK_FailureReasons Primary Key,
	ReasonName Nvarchar(100) Not Null Constraint UQ_FailureReasons_Name Unique
)
Go
Create Table IncidentTypes
(
	IncidentTypeId Int Identity Not Null Constraint PK_IncidentTypes Primary Key,
	TypeName Nvarchar(60) Not Null Constraint UQ_IncidentTypes_Name Unique
)
Go

/* ---------- Sipariş ve teslimat ---------- */
Create Table Orders
(
	OrderId Int Identity Not Null Constraint PK_Orders Primary Key,
	OrderNo Nvarchar(20) Not Null Constraint UQ_Orders_OrderNo Unique,
	CustomerId Int Not Null,
	MerchantId Int Null,
	HubId Int Null,
	DeliveryAddressId Int Not Null,
	PackageTypeId Int Not Null,
	SlaPolicyId Int Not Null,
	OrderStatusId Int Not Null Constraint DF_Orders_Status Default(1),
	CouponId Int Null,
	WeightKg Decimal(8,2) Not Null Constraint DF_Orders_Weight Default(0.5),
	DistanceKm Decimal(8,2) Not Null Constraint DF_Orders_Distance Default(0),
	DeliveryFee Decimal(10,2) Not Null Constraint DF_Orders_Fee Default(0),
	DiscountAmount Decimal(10,2) Not Null Constraint DF_Orders_Discount Default(0),
	TotalAmount Decimal(10,2) Not Null Constraint DF_Orders_Total Default(0),
	CreatedAt Datetime2(0) Not Null Constraint DF_Orders_CreatedAt Default(SysDateTime()),
	PromisedAt Datetime2(0) Null,
	Notes Nvarchar(500) Null,
	Constraint FK_Orders_Customers Foreign Key(CustomerId) References Customers(CustomerId),
	Constraint FK_Orders_Merchants Foreign Key(MerchantId) References Merchants(MerchantId),
	Constraint FK_Orders_Hubs Foreign Key(HubId) References Hubs(HubId),
	Constraint FK_Orders_Addresses Foreign Key(DeliveryAddressId) References CustomerAddresses(AddressId),
	Constraint FK_Orders_PackageTypes Foreign Key(PackageTypeId) References PackageTypes(PackageTypeId),
	Constraint FK_Orders_SlaPolicies Foreign Key(SlaPolicyId) References SlaPolicies(SlaPolicyId),
	Constraint FK_Orders_OrderStatuses Foreign Key(OrderStatusId) References OrderStatuses(OrderStatusId),
	Constraint FK_Orders_Coupons Foreign Key(CouponId) References Coupons(CouponId),
	Constraint CK_Orders_Amounts Check(WeightKg > 0 And DistanceKm >= 0 And DeliveryFee >= 0 And DiscountAmount >= 0 And TotalAmount >= 0),
	Constraint CK_Orders_Promised Check(PromisedAt Is Null Or PromisedAt >= CreatedAt)
)
Go
Create Table OrderItems
(
	OrderItemId Int Identity Not Null Constraint PK_OrderItems Primary Key,
	OrderId Int Not Null,
	ProductId Int Null,
	ItemName Nvarchar(120) Not Null,
	Quantity Int Not Null,
	UnitPrice Decimal(10,2) Not Null Constraint DF_OrderItems_Price Default(0),
	WeightKg Decimal(8,2) Not Null Constraint DF_OrderItems_Weight Default(0.5),
	Constraint FK_OrderItems_Orders Foreign Key(OrderId) References Orders(OrderId),
	Constraint FK_OrderItems_Products Foreign Key(ProductId) References Products(ProductId),
	Constraint CK_OrderItems_Quantity Check(Quantity > 0)
)
Go
Create Table Deliveries
(
	DeliveryId Int Identity Not Null Constraint PK_Deliveries Primary Key,
	OrderId Int Not Null,
	CourierId Int Not Null,
	Status Nvarchar(15) Not Null Constraint DF_Deliveries_Status Default('Assigned'),
	AssignedAt Datetime2(0) Not Null Constraint DF_Deliveries_AssignedAt Default(SysDateTime()),
	PickedUpAt Datetime2(0) Null,
	DeliveredAt Datetime2(0) Null,
	EstimatedMinutes Int Null,
	TrafficFactor Decimal(4,2) Null,
	FailureReasonId Int Null,
	Note Nvarchar(300) Null,
	Constraint FK_Deliveries_Orders Foreign Key(OrderId) References Orders(OrderId),
	Constraint FK_Deliveries_Couriers Foreign Key(CourierId) References Couriers(CourierId),
	Constraint FK_Deliveries_FailureReasons Foreign Key(FailureReasonId) References FailureReasons(FailureReasonId),
	Constraint CK_Deliveries_Status Check(Status In ('Assigned','PickedUp','OnTheWay','Delivered','Failed','Cancelled')),
	Constraint CK_Deliveries_Times Check((PickedUpAt Is Null Or PickedUpAt >= AssignedAt) And (DeliveredAt Is Null Or DeliveredAt >= AssignedAt)),
	Constraint CK_Deliveries_Traffic Check(TrafficFactor Is Null Or TrafficFactor >= 0.5)
)
Go
Create Table DeliveryEvents
(
	DeliveryEventId Int Identity Not Null Constraint PK_DeliveryEvents Primary Key,
	DeliveryId Int Not Null,
	OldStatus Nvarchar(15) Null,
	NewStatus Nvarchar(15) Not Null,
	Note Nvarchar(300) Null,
	Lat Decimal(9,6) Null,
	Lng Decimal(9,6) Null,
	CreatedAt Datetime2(0) Not Null Constraint DF_DeliveryEvents_CreatedAt Default(SysDateTime()),
	CreatedBy Nvarchar(100) Null,
	Constraint FK_DeliveryEvents_Deliveries Foreign Key(DeliveryId) References Deliveries(DeliveryId)
)
Go

/* ---------- Olay, tazminat, puan, bildirim ---------- */
Create Table Incidents
(
	IncidentId Int Identity Not Null Constraint PK_Incidents Primary Key,
	OrderId Int Not Null,
	DeliveryId Int Null,
	CourierId Int Null,
	IncidentTypeId Int Not Null,
	Severity Nvarchar(10) Not Null Constraint DF_Incidents_Severity Default('Medium'),
	Status Nvarchar(15) Not Null Constraint DF_Incidents_Status Default('Open'),
	Description Nvarchar(500) Null,
	CreatedAt Datetime2(0) Not Null Constraint DF_Incidents_CreatedAt Default(SysDateTime()),
	ResolvedAt Datetime2(0) Null,
	Constraint FK_Incidents_Orders Foreign Key(OrderId) References Orders(OrderId),
	Constraint FK_Incidents_Deliveries Foreign Key(DeliveryId) References Deliveries(DeliveryId),
	Constraint FK_Incidents_Couriers Foreign Key(CourierId) References Couriers(CourierId),
	Constraint FK_Incidents_IncidentTypes Foreign Key(IncidentTypeId) References IncidentTypes(IncidentTypeId),
	Constraint CK_Incidents_Severity Check(Severity In ('Low','Medium','High')),
	Constraint CK_Incidents_Status Check(Status In ('Open','Investigating','Resolved')),
	Constraint CK_Incidents_Resolved Check(ResolvedAt Is Null Or ResolvedAt >= CreatedAt)
)
Go
Create Table Compensations
(
	CompensationId Int Identity Not Null Constraint PK_Compensations Primary Key,
	IncidentId Int Not Null,
	CustomerId Int Not Null,
	Amount Decimal(10,2) Not Null,
	Status Nvarchar(10) Not Null Constraint DF_Compensations_Status Default('Pending'),
	CreatedAt Datetime2(0) Not Null Constraint DF_Compensations_CreatedAt Default(SysDateTime()),
	Constraint FK_Compensations_Incidents Foreign Key(IncidentId) References Incidents(IncidentId),
	Constraint FK_Compensations_Customers Foreign Key(CustomerId) References Customers(CustomerId),
	Constraint CK_Compensations_Amount Check(Amount > 0),
	Constraint CK_Compensations_Status Check(Status In ('Pending','Approved','Paid','Rejected'))
)
Go
Create Table Ratings
(
	RatingId Int Identity Not Null Constraint PK_Ratings Primary Key,
	DeliveryId Int Not Null Constraint UQ_Ratings_Delivery Unique,
	CustomerId Int Not Null,
	Score Int Not Null,
	Comment Nvarchar(300) Null,
	CreatedAt Datetime2(0) Not Null Constraint DF_Ratings_CreatedAt Default(SysDateTime()),
	Constraint FK_Ratings_Deliveries Foreign Key(DeliveryId) References Deliveries(DeliveryId),
	Constraint FK_Ratings_Customers Foreign Key(CustomerId) References Customers(CustomerId),
	Constraint CK_Ratings_Score Check(Score Between 1 And 5)
)
Go
Create Table Notifications
(
	NotificationId Int Identity Not Null Constraint PK_Notifications Primary Key,
	UserId Nvarchar(450) Not Null,
	OrderId Int Null,
	Title Nvarchar(120) Not Null,
	Body Nvarchar(400) Null,
	IsRead Bit Not Null Constraint DF_Notifications_IsRead Default(0),
	CreatedAt Datetime2(0) Not Null Constraint DF_Notifications_CreatedAt Default(SysDateTime()),
	Constraint FK_Notifications_Orders Foreign Key(OrderId) References Orders(OrderId)
)
Go

/* ---------- Ödeme ve fatura ---------- */
Create Table Payments
(
	PaymentId Int Identity Not Null Constraint PK_Payments Primary Key,
	OrderId Int Not Null,
	PaymentMethodId Int Not Null,
	Amount Decimal(10,2) Not Null,
	Status Nvarchar(10) Not Null Constraint DF_Payments_Status Default('Pending'),
	PaidAt Datetime2(0) Null,
	Constraint FK_Payments_Orders Foreign Key(OrderId) References Orders(OrderId),
	Constraint FK_Payments_Methods Foreign Key(PaymentMethodId) References PaymentMethods(PaymentMethodId),
	Constraint CK_Payments_Amount Check(Amount >= 0),
	Constraint CK_Payments_Status Check(Status In ('Pending','Paid','Refunded','Failed'))
)
Go
Create Table Invoices
(
	InvoiceId Int Identity Not Null Constraint PK_Invoices Primary Key,
	OrderId Int Not Null,
	InvoiceNo Nvarchar(25) Not Null Constraint UQ_Invoices_InvoiceNo Unique,
	IssueDate Date Not Null Constraint DF_Invoices_IssueDate Default(SysDateTime()),
	Subtotal Decimal(10,2) Not Null,
	TaxAmount Decimal(10,2) Not Null,
	Total Decimal(10,2) Not Null,
	Constraint FK_Invoices_Orders Foreign Key(OrderId) References Orders(OrderId),
	Constraint CK_Invoices_Amounts Check(Subtotal >= 0 And TaxAmount >= 0 And Total = Subtotal + TaxAmount)
)
Go

/* ---------- Konum, rota ve trafik ---------- */
Create Table CourierLocations
(
	CourierLocationId Bigint Identity Not Null Constraint PK_CourierLocations Primary Key,
	CourierId Int Not Null,
	Lat Decimal(9,6) Not Null,
	Lng Decimal(9,6) Not Null,
	SpeedKmh Decimal(5,1) Null,
	RecordedAt Datetime2(0) Not Null Constraint DF_CourierLocations_RecordedAt Default(SysDateTime()),
	Constraint FK_CourierLocations_Couriers Foreign Key(CourierId) References Couriers(CourierId)
)
Go
Create Table RoutePlans
(
	RoutePlanId Int Identity Not Null Constraint PK_RoutePlans Primary Key,
	CourierId Int Not Null,
	PlanDate Date Not Null,
	Status Nvarchar(10) Not Null Constraint DF_RoutePlans_Status Default('Planned'),
	TotalDistanceKm Decimal(8,2) Null,
	EstimatedMinutes Int Null,
	Constraint FK_RoutePlans_Couriers Foreign Key(CourierId) References Couriers(CourierId),
	Constraint CK_RoutePlans_Status Check(Status In ('Planned','Active','Completed'))
)
Go
Create Table RouteStops
(
	RouteStopId Int Identity Not Null Constraint PK_RouteStops Primary Key,
	RoutePlanId Int Not Null,
	DeliveryId Int Not Null,
	StopOrder Int Not Null,
	PlannedArrival Datetime2(0) Null,
	ActualArrival Datetime2(0) Null,
	Constraint FK_RouteStops_RoutePlans Foreign Key(RoutePlanId) References RoutePlans(RoutePlanId),
	Constraint FK_RouteStops_Deliveries Foreign Key(DeliveryId) References Deliveries(DeliveryId),
	Constraint UQ_RouteStops_Order Unique(RoutePlanId, StopOrder),
	Constraint CK_RouteStops_Order Check(StopOrder > 0)
)
Go
Create Table TrafficSnapshots
(
	TrafficSnapshotId Int Identity Not Null Constraint PK_TrafficSnapshots Primary Key,
	ZoneId Int Not Null,
	HourOfDay Tinyint Not Null,
	TrafficFactor Decimal(4,2) Not Null,
	Constraint FK_TrafficSnapshots_Zones Foreign Key(ZoneId) References Zones(ZoneId),
	Constraint UQ_TrafficSnapshots_ZoneHour Unique(ZoneId, HourOfDay),
	Constraint CK_TrafficSnapshots_Hour Check(HourOfDay Between 0 And 23),
	Constraint CK_TrafficSnapshots_Factor Check(TrafficFactor >= 0.5 And TrafficFactor <= 4)
)
Go

/* ---------- Bakım, yakıt, belge, iade, denetim ---------- */
Create Table VehicleMaintenance
(
	MaintenanceId Int Identity Not Null Constraint PK_VehicleMaintenance Primary Key,
	VehicleId Int Not Null,
	MaintenanceDate Date Not Null,
	MaintenanceType Nvarchar(60) Not Null,
	Cost Decimal(10,2) Not Null Constraint DF_VehicleMaintenance_Cost Default(0),
	Description Nvarchar(300) Null,
	Constraint FK_VehicleMaintenance_Vehicles Foreign Key(VehicleId) References Vehicles(VehicleId),
	Constraint CK_VehicleMaintenance_Cost Check(Cost >= 0)
)
Go
Create Table FuelLogs
(
	FuelLogId Int Identity Not Null Constraint PK_FuelLogs Primary Key,
	VehicleId Int Not Null,
	CourierId Int Null,
	LogDate Date Not Null,
	Liters Decimal(8,2) Not Null,
	TotalCost Decimal(10,2) Not Null,
	OdometerKm Int Null,
	Constraint FK_FuelLogs_Vehicles Foreign Key(VehicleId) References Vehicles(VehicleId),
	Constraint FK_FuelLogs_Couriers Foreign Key(CourierId) References Couriers(CourierId),
	Constraint CK_FuelLogs_Values Check(Liters > 0 And TotalCost >= 0)
)
Go
Create Table CourierDocuments
(
	CourierDocumentId Int Identity Not Null Constraint PK_CourierDocuments Primary Key,
	CourierId Int Not Null,
	DocumentType Nvarchar(40) Not Null,
	DocumentNo Nvarchar(40) Null,
	ExpiryDate Date Null,
	Status Nvarchar(10) Not Null Constraint DF_CourierDocuments_Status Default('Valid'),
	Constraint FK_CourierDocuments_Couriers Foreign Key(CourierId) References Couriers(CourierId),
	Constraint CK_CourierDocuments_Status Check(Status In ('Valid','Expired','Pending'))
)
Go
Create Table ReturnRequests
(
	ReturnRequestId Int Identity Not Null Constraint PK_ReturnRequests Primary Key,
	OrderId Int Not Null,
	CustomerId Int Not Null,
	Reason Nvarchar(300) Not Null,
	Status Nvarchar(10) Not Null Constraint DF_ReturnRequests_Status Default('Pending'),
	CreatedAt Datetime2(0) Not Null Constraint DF_ReturnRequests_CreatedAt Default(SysDateTime()),
	Constraint FK_ReturnRequests_Orders Foreign Key(OrderId) References Orders(OrderId),
	Constraint FK_ReturnRequests_Customers Foreign Key(CustomerId) References Customers(CustomerId),
	Constraint CK_ReturnRequests_Status Check(Status In ('Pending','Approved','Rejected','Completed'))
)
Go
Create Table AuditLogs
(
	AuditLogId Bigint Identity Not Null Constraint PK_AuditLogs Primary Key,
	UserId Nvarchar(450) Null,
	ActionName Nvarchar(60) Not Null,
	EntityName Nvarchar(60) Not Null,
	EntityId Nvarchar(40) Null,
	Detail Nvarchar(500) Null,
	CreatedAt Datetime2(0) Not Null Constraint DF_AuditLogs_CreatedAt Default(SysDateTime())
)
Go

/* ---------- İndeksler (yabancı anahtarlar ve sık sorgular) ---------- */
Create Index IX_Hubs_ZoneId On Hubs(ZoneId);
Create Index IX_Vehicles_VehicleTypeId On Vehicles(VehicleTypeId);
Create Index IX_Vehicles_HubId On Vehicles(HubId);
Create Index IX_Couriers_VehicleId On Couriers(VehicleId);
Create Index IX_Couriers_HubId On Couriers(HubId);
Create Index IX_Couriers_Status On Couriers(Status);
Create Index IX_CourierZones_ZoneId On CourierZones(ZoneId);
Create Index IX_CourierShifts_ShiftId On CourierShifts(ShiftId);
Create Index IX_CourierShifts_Date On CourierShifts(ShiftDate);
Create Index IX_CustomerAddresses_CustomerId On CustomerAddresses(CustomerId);
Create Index IX_CustomerAddresses_ZoneId On CustomerAddresses(ZoneId);
Create Index IX_Merchants_ZoneId On Merchants(ZoneId);
Create Index IX_Products_MerchantId On Products(MerchantId);
Create Index IX_Products_CategoryId On Products(ProductCategoryId);
Create Index IX_Carts_CustomerId On Carts(CustomerId);
Create Index IX_CartItems_ProductId On CartItems(ProductId);
Create Index IX_PricingRules_ZoneId On PricingRules(ZoneId);
Create Index IX_Orders_CustomerId On Orders(CustomerId);
Create Index IX_Orders_MerchantId On Orders(MerchantId);
Create Index IX_Orders_HubId On Orders(HubId);
Create Index IX_Orders_DeliveryAddressId On Orders(DeliveryAddressId);
Create Index IX_Orders_PackageTypeId On Orders(PackageTypeId);
Create Index IX_Orders_SlaPolicyId On Orders(SlaPolicyId);
Create Index IX_Orders_OrderStatusId On Orders(OrderStatusId);
Create Index IX_Orders_CouponId On Orders(CouponId);
Create Index IX_Orders_CreatedAt On Orders(CreatedAt);
Create Index IX_OrderItems_OrderId On OrderItems(OrderId);
Create Index IX_OrderItems_ProductId On OrderItems(ProductId);
Create Index IX_Deliveries_OrderId On Deliveries(OrderId);
Create Index IX_Deliveries_CourierId On Deliveries(CourierId);
Create Index IX_Deliveries_Status On Deliveries(Status);
Create Index IX_Deliveries_FailureReasonId On Deliveries(FailureReasonId);
Create Index IX_DeliveryEvents_DeliveryId On DeliveryEvents(DeliveryId);
Create Index IX_Incidents_OrderId On Incidents(OrderId);
Create Index IX_Incidents_DeliveryId On Incidents(DeliveryId);
Create Index IX_Incidents_CourierId On Incidents(CourierId);
Create Index IX_Incidents_IncidentTypeId On Incidents(IncidentTypeId);
Create Index IX_Compensations_IncidentId On Compensations(IncidentId);
Create Index IX_Compensations_CustomerId On Compensations(CustomerId);
Create Index IX_Ratings_CustomerId On Ratings(CustomerId);
Create Index IX_Notifications_UserId On Notifications(UserId);
Create Index IX_Notifications_OrderId On Notifications(OrderId);
Create Index IX_Payments_OrderId On Payments(OrderId);
Create Index IX_Payments_PaymentMethodId On Payments(PaymentMethodId);
Create Index IX_Invoices_OrderId On Invoices(OrderId);
Create Index IX_CourierLocations_CourierTime On CourierLocations(CourierId, RecordedAt);
Create Index IX_RoutePlans_CourierId On RoutePlans(CourierId);
Create Index IX_RouteStops_DeliveryId On RouteStops(DeliveryId);
Create Index IX_VehicleMaintenance_VehicleId On VehicleMaintenance(VehicleId);
Create Index IX_FuelLogs_VehicleId On FuelLogs(VehicleId);
Create Index IX_FuelLogs_CourierId On FuelLogs(CourierId);
Create Index IX_CourierDocuments_CourierId On CourierDocuments(CourierId);
Create Index IX_ReturnRequests_OrderId On ReturnRequests(OrderId);
Create Index IX_ReturnRequests_CustomerId On ReturnRequests(CustomerId);
Create Index IX_AuditLogs_CreatedAt On AuditLogs(CreatedAt);
Go

/* ---------- Raporlar için görünümler ---------- */
Create View vw_CourierLoad As
Select c.CourierId, c.FullName, c.Status, c.MaxActiveOrders,
	Count(d.DeliveryId) As ActiveDeliveries
From Couriers c
Left Join Deliveries d On d.CourierId = c.CourierId And d.Status In ('Assigned','PickedUp','OnTheWay')
Where c.IsActive = 1
Group By c.CourierId, c.FullName, c.Status, c.MaxActiveOrders;
Go
Create View vw_OrderSummary As
Select o.OrderId, o.OrderNo, cu.FullName As CustomerName, z.ZoneName,
	os.StatusName, sp.PolicyName, o.CreatedAt, o.PromisedAt, o.TotalAmount,
	DateDiff(Minute, SysDateTime(), o.PromisedAt) As MinutesLeft
From Orders o
Join Customers cu On cu.CustomerId = o.CustomerId
Join CustomerAddresses a On a.AddressId = o.DeliveryAddressId
Join Zones z On z.ZoneId = a.ZoneId
Join OrderStatuses os On os.OrderStatusId = o.OrderStatusId
Join SlaPolicies sp On sp.SlaPolicyId = o.SlaPolicyId;
Go
Create View vw_DailyDeliveryStats As
Select Cast(o.CreatedAt As Date) As StatDate,
	Count(*) As TotalOrders,
	Sum(Case When d.Status = 'Delivered' Then 1 Else 0 End) As DeliveredCount,
	Sum(Case When d.Status = 'Failed' Then 1 Else 0 End) As FailedCount,
	Sum(Case When d.Status = 'Delivered' And d.DeliveredAt <= o.PromisedAt Then 1 Else 0 End) As OnTimeCount
From Orders o
Left Join Deliveries d On d.OrderId = o.OrderId
Group By Cast(o.CreatedAt As Date);
Go

/* ---------- ÖRNEK VERİLER: boş veritabanında bir kez çalıştırın ---------- */
Insert Into SectorProfiles (Code, ProfileName, AccentColor, UnitTerm, ItemTerm, MapLayer) Values
('courier', N'Kurye', '#ff7a1a', N'Kurye', N'Sipariş', 'city'),
('parcel', N'E-ticaret kargo', '#3b9cff', N'Sürücü', N'Kargo', 'city'),
('food', N'Yemek kuryesi', '#ef4444', N'Kurye', N'Sipariş', 'city'),
('freight', N'Tır ve karayolu', '#f5b301', N'Sürücü', N'Sevkiyat', 'city'),
('ship', N'Gemi', '#19d3c5', N'Gemi', N'Sevkiyat', 'sea');
Insert Into Zones (ZoneName, CenterLat, CenterLng) Values
(N'Kadıköy', 40.990100, 29.029300), (N'Üsküdar', 41.022600, 29.015500),
(N'Beşiktaş', 41.042200, 29.007100), (N'Şişli', 41.060200, 28.987700),
(N'Ataşehir', 40.992300, 29.127800), (N'Maltepe', 40.935400, 29.131200),
(N'Bakırköy', 40.981200, 28.872600), (N'Kartal', 40.906500, 29.186400);
Insert Into VehicleTypes (TypeName, MaxLoadKg, AvgSpeedKmh) Values
(N'Motosiklet', 30, 35), (N'Scooter', 15, 30), (N'Panelvan', 800, 28), (N'Bisiklet', 8, 15);
Insert Into Hubs (HubName, ZoneId, AddressLine, Lat, Lng) Values
(N'Kadıköy Dağıtım Merkezi', 1, N'Caferağa Mah., Kadıköy', 40.988000, 29.036000),
(N'Şişli Dağıtım Merkezi', 4, N'Mecidiyeköy Mah., Şişli', 41.067000, 28.995000);
Insert Into Vehicles (VehicleTypeId, HubId, PlateNo, Brand, Model, Status) Values
(1, 1, '34 KRY 101', N'Honda', N'PCX', 'InUse'), (1, 1, '34 KRY 102', N'Yamaha', N'NMAX', 'InUse'),
(2, 2, '34 KRY 103', N'Vespa', N'Primavera', 'InUse'), (2, 2, '34 KRY 104', N'Honda', N'Vision', 'Available'),
(3, 2, '34 PNL 201', N'Fiat', N'Doblo', 'Available'), (4, 1, '34 BSK 301', N'Bianchi', N'City', 'Available');
Insert Into Shifts (ShiftName, StartTime, EndTime) Values
(N'Sabah', '08:00', '16:00'), (N'Akşam', '16:00', '23:59'), (N'Gece', '00:00', '08:00');
Insert Into Couriers (FullName, Phone, VehicleId, HubId, MaxActiveOrders, Status) Values
(N'Emre Kaya', '0532 100 00 01', 1, 1, 4, 'Busy'), (N'Seda Tunç', '0532 100 00 02', 2, 1, 4, 'Busy'),
(N'Burak Sönmez', '0532 100 00 03', 3, 2, 4, 'Busy'), (N'Naz Özkan', '0532 100 00 04', 4, 2, 4, 'Available'),
(N'Deniz Aydın', '0532 100 00 05', 5, 2, 6, 'Available'), (N'Okan Polat', '0532 100 00 06', 6, 1, 3, 'Offline');
Insert Into CourierZones (CourierId, ZoneId) Values
(1,1),(1,2),(2,2),(2,3),(3,3),(3,4),(4,4),(4,3),(5,5),(5,6),(6,7),(6,8);
Insert Into CourierShifts (CourierId, ShiftId, ShiftDate) Values
(1,1,Cast(SysDateTime() As Date)), (2,1,Cast(SysDateTime() As Date)), (3,1,Cast(SysDateTime() As Date)),
(4,2,Cast(SysDateTime() As Date)), (5,2,Cast(SysDateTime() As Date)), (6,2,Cast(SysDateTime() As Date));
Insert Into Customers (FullName, Email, Phone, CustomerType) Values
(N'Elif Yıldız', 'elif@ornek.com', '0533 200 00 01', 'Individual'), (N'Mert Aydın', 'mert@ornek.com', '0533 200 00 02', 'Individual'),
(N'Ayşe Kaya', 'ayse@ornek.com', '0533 200 00 03', 'Individual'), (N'Can Demir', 'can@ornek.com', '0533 200 00 04', 'Individual'),
(N'Zeynep Arslan', 'zeynep@ornek.com', '0533 200 00 05', 'Business');
Insert Into CustomerAddresses (CustomerId, ZoneId, Title, AddressLine, Lat, Lng, IsDefault) Values
(1, 1, N'Ev', N'Caferağa Mah., Moda Cd. No: 24, Kadıköy', 40.987400, 29.025600, 1),
(2, 2, N'Ev', N'Altunizade Mah., Üsküdar', 41.022000, 29.043000, 1),
(3, 3, N'İş', N'Levent Mah., Beşiktaş', 41.081000, 29.012000, 1),
(4, 4, N'Ev', N'Mecidiyeköy Mah., Şişli', 41.066000, 28.992000, 1),
(5, 5, N'İş', N'Barbaros Mah., Ataşehir', 40.990000, 29.115000, 1);
Insert Into Merchants (MerchantName, Phone, ZoneId, AddressLine) Values
(N'Moda Kitabevi', '0216 300 00 01', 1, N'Moda Cd., Kadıköy'),
(N'Üsküdar Market', '0216 300 00 02', 2, N'Çarşı, Üsküdar'),
(N'Şişli Elektronik', '0212 300 00 03', 4, N'Halaskargazi Cd., Şişli');
Insert Into ProductCategories (CategoryName) Values (N'Kitap'), (N'Gıda'), (N'Elektronik');
Insert Into Products (MerchantId, ProductCategoryId, ProductName, Sku, Price, WeightKg, StockQty) Values
(1, 1, N'Roman: Sessiz Ev', 'KIT-001', 185.00, 0.4, 40), (1, 1, N'Şiir Seçkisi', 'KIT-002', 120.00, 0.3, 25),
(2, 2, N'Zeytinyağı 1 L', 'GID-001', 410.00, 1.1, 60), (2, 2, N'Kahvaltılık Set', 'GID-002', 260.00, 2.0, 30),
(2, 2, N'Meyve Kutusu', 'GID-003', 220.00, 3.5, 20), (3, 3, N'Kablosuz Kulaklık', 'ELK-001', 1250.00, 0.3, 15),
(3, 3, N'Powerbank 20000', 'ELK-002', 890.00, 0.5, 18), (3, 3, N'USB-C Kablo', 'ELK-003', 150.00, 0.1, 80);
Insert Into PackageTypes (TypeName, MaxWeightKg, IsFragile) Values
(N'Zarf', 0.5, 0), (N'Küçük koli', 5, 0), (N'Büyük koli', 30, 1);
Insert Into SlaPolicies (PolicyName, TargetMinutes, WarnMinutes) Values
(N'Ekspres', 30, 20), (N'Standart', 90, 60), (N'Planlı', 240, 180);
Insert Into OrderStatuses (Code, StatusName, SortOrder, IsFinal) Values
('Created', N'Yeni', 1, 0), ('Assigned', N'Atandı', 2, 0), ('PickedUp', N'Teslim alındı', 3, 0),
('OnTheWay', N'Yolda', 4, 0), ('Delivered', N'Teslim edildi', 5, 1), ('Failed', N'Sorunlu', 6, 1), ('Cancelled', N'İptal', 7, 1);
Insert Into PricingRules (RuleName, ZoneId, BaseFee, PerKmFee, PerKgFee, MinFee) Values
(N'Standart tarife', Null, 25.00, 6.00, 1.50, 35.00), (N'Ekspres tarife', Null, 45.00, 9.00, 2.00, 60.00);
Insert Into Coupons (Code, DiscountType, DiscountValue, ValidFrom, ValidTo, MaxUses) Values
('HOSGELDIN10', 'Percent', 10, '2026-01-01', '2027-12-31', 500), ('SABIT25', 'Amount', 25, '2026-01-01', '2027-12-31', 200);
Insert Into PaymentMethods (MethodName) Values (N'Kredi kartı'), (N'Kapıda ödeme'), (N'Havale');
Insert Into FailureReasons (ReasonName) Values
(N'Müşteri adreste yok'), (N'Adres bulunamadı'), (N'Müşteri teslim almak istemedi'), (N'Araç arızası');
Insert Into IncidentTypes (TypeName) Values (N'Gecikme'), (N'Hasarlı paket'), (N'Kayıp paket'), (N'Kaza');

/* Trafik: saat ve bölgeye göre simüle edilmiş katsayı (sabah ve akşam yoğunluğu) */
With h As (Select 0 As n Union All Select n + 1 From h Where n < 23)
Insert Into TrafficSnapshots (ZoneId, HourOfDay, TrafficFactor)
Select z.ZoneId, h.n,
	Cast(1 + (0.9 + (z.ZoneId % 3) * 0.1) * (Exp(-Power(h.n - 8.75, 2) / 2.42) + Exp(-Power(h.n - 18.0, 2) / 4.5)) + 0.12 * Exp(-Power(h.n - 13.0, 2) / 8.0) As Decimal(4,2))
From Zones z Cross Join h;

/* Siparişler (zamanlar şimdiye göre, panel canlı görünsün) */
Insert Into Orders (OrderNo, CustomerId, MerchantId, HubId, DeliveryAddressId, PackageTypeId, SlaPolicyId, OrderStatusId, CouponId, WeightKg, DistanceKm, DeliveryFee, DiscountAmount, TotalAmount, CreatedAt, PromisedAt) Values
('KO-20411', 5, 3, 2, 5, 2, 2, 5, Null, 1.80, 9.40, 81.40, 0, 1331.40, DateAdd(Hour,-5,SysDateTime()), DateAdd(Minute,-210,SysDateTime())),
('KO-20413', 4, 3, 2, 4, 1, 1, 6, Null, 0.30, 1.60, 59.40, 0, 209.40, DateAdd(Hour,-3,SysDateTime()), DateAdd(Minute,-150,SysDateTime())),
('KO-20415', 4, 3, 2, 4, 1, 1, 4, 1, 0.50, 3.20, 73.80, 7.38, 956.42, DateAdd(Minute,-26,SysDateTime()), DateAdd(Minute,4,SysDateTime())),
('KO-20417', 2, 2, 1, 2, 2, 2, 3, Null, 3.50, 7.90, 72.40, 0, 292.40, DateAdd(Minute,-30,SysDateTime()), DateAdd(Minute,60,SysDateTime())),
('KO-20418', 1, 1, 1, 1, 1, 1, 4, Null, 0.40, 4.20, 82.80, 0, 267.80, DateAdd(Minute,-18,SysDateTime()), DateAdd(Minute,12,SysDateTime())),
('KO-20416', 3, 2, 1, 3, 2, 2, 1, Null, 2.00, 6.10, 61.60, 0, 321.60, DateAdd(Minute,-5,SysDateTime()), DateAdd(Minute,85,SysDateTime()));
Insert Into OrderItems (OrderId, ProductId, ItemName, Quantity, UnitPrice, WeightKg) Values
(1, 6, N'Kablosuz Kulaklık', 1, 1250.00, 0.3), (2, 8, N'USB-C Kablo', 1, 150.00, 0.1),
(3, 7, N'Powerbank 20000', 1, 890.00, 0.5), (4, 5, N'Meyve Kutusu', 1, 220.00, 3.5),
(5, 1, N'Roman: Sessiz Ev', 1, 185.00, 0.4), (6, 4, N'Kahvaltılık Set', 1, 260.00, 2.0);
Insert Into Deliveries (OrderId, CourierId, Status, AssignedAt, PickedUpAt, DeliveredAt, EstimatedMinutes, TrafficFactor, FailureReasonId, Note) Values
(1, 5, 'Delivered', DateAdd(Hour,-5,SysDateTime()), DateAdd(Minute,-285,SysDateTime()), DateAdd(Minute,-230,SysDateTime()), 55, 1.10, Null, Null),
(2, 6, 'Failed', DateAdd(Hour,-3,SysDateTime()), DateAdd(Minute,-170,SysDateTime()), Null, 22, 1.20, 1, N'Zil çalındı, açan olmadı'),
(3, 3, 'OnTheWay', DateAdd(Minute,-25,SysDateTime()), DateAdd(Minute,-15,SysDateTime()), Null, 14, 1.60, Null, Null),
(4, 2, 'PickedUp', DateAdd(Minute,-28,SysDateTime()), DateAdd(Minute,-10,SysDateTime()), Null, 38, 1.55, Null, Null),
(5, 1, 'OnTheWay', DateAdd(Minute,-16,SysDateTime()), DateAdd(Minute,-9,SysDateTime()), Null, 12, 1.45, Null, Null);
Insert Into DeliveryEvents (DeliveryId, OldStatus, NewStatus, Note, CreatedBy) Values
(1, Null, 'Assigned', N'Otomatik atama', N'sistem'), (1, 'Assigned', 'PickedUp', Null, N'Deniz Aydın'),
(1, 'PickedUp', 'Delivered', N'Teslim edildi', N'Deniz Aydın'), (2, Null, 'Assigned', N'Otomatik atama', N'sistem'),
(2, 'Assigned', 'Failed', N'Müşteri adreste yok', N'Okan Polat'), (3, Null, 'Assigned', N'Otomatik atama', N'sistem'),
(3, 'Assigned', 'PickedUp', Null, N'Burak Sönmez'), (3, 'PickedUp', 'OnTheWay', Null, N'Burak Sönmez'),
(4, Null, 'Assigned', N'Otomatik atama', N'sistem'), (4, 'Assigned', 'PickedUp', Null, N'Seda Tunç'),
(5, Null, 'Assigned', N'Otomatik atama', N'sistem'), (5, 'Assigned', 'PickedUp', Null, N'Emre Kaya'), (5, 'PickedUp', 'OnTheWay', Null, N'Emre Kaya');
Insert Into Incidents (OrderId, DeliveryId, CourierId, IncidentTypeId, Severity, Status, Description) Values
(3, 3, 3, 1, 'Medium', 'Open', N'Yoğun trafik nedeniyle söz verilen süre aşılabilir');
Insert Into Ratings (DeliveryId, CustomerId, Score, Comment) Values (1, 5, 5, N'Hızlı ve özenli teslimat');
Insert Into Payments (OrderId, PaymentMethodId, Amount, Status, PaidAt) Values
(1, 1, 1331.40, 'Paid', DateAdd(Hour,-5,SysDateTime())), (3, 1, 956.42, 'Paid', DateAdd(Minute,-26,SysDateTime())),
(5, 2, 267.80, 'Pending', Null);
Insert Into Invoices (OrderId, InvoiceNo, Subtotal, TaxAmount, Total) Values (1, 'FTR-2026-000001', 1109.50, 221.90, 1331.40);
Insert Into CourierLocations (CourierId, Lat, Lng, SpeedKmh) Values
(1, 40.9880, 29.0300, 24.0), (2, 41.0230, 29.0300, 18.5), (3, 41.0650, 28.9950, 12.0), (4, 41.0580, 28.9900, 0.0), (5, 40.9920, 29.1200, 0.0);
Insert Into RoutePlans (CourierId, PlanDate, Status, TotalDistanceKm, EstimatedMinutes) Values (1, Cast(SysDateTime() As Date), 'Active', 12.40, 48);
Insert Into RouteStops (RoutePlanId, DeliveryId, StopOrder, PlannedArrival) Values (1, 5, 1, DateAdd(Minute,12,SysDateTime()));
Insert Into VehicleMaintenance (VehicleId, MaintenanceDate, MaintenanceType, Cost, Description) Values (1, '2026-11-20', N'Periyodik bakım', 1450.00, N'Yağ ve filtre değişimi');
Insert Into FuelLogs (VehicleId, CourierId, LogDate, Liters, TotalCost, OdometerKm) Values (1, 1, '2026-12-02', 6.50, 285.00, 18240);
Insert Into CourierDocuments (CourierId, DocumentType, DocumentNo, ExpiryDate, Status) Values
(1, N'Ehliyet', 'A2-123456', '2030-05-14', 'Valid'), (3, N'Ehliyet', 'A2-654321', '2026-10-01', 'Expired');
Insert Into AuditLogs (ActionName, EntityName, EntityId, Detail) Values (N'Seed', N'Database', Null, N'Örnek veriler yüklendi');
Go
