/* =====================================================================
   Transvia v10: yemek kuryesi modülü (Sıcak Sepet). Kaynak: docs/tur3/YEMEK-KURYESI.md, Faz 1.
   scripts_v9_tur3.sql'den SONRA çalıştırılır. Tekrar çalıştırılabilir (IF ... IS NULL).
   YALNIZCA EKLEYİCİ: yeni tablolar ve Merchants'a bir NULL sütun. Var olan veriyi değiştirmez, silmez.
     FoodDistricts / FoodNeighborhoods  ilçe ve mahalle (yaka, merkez koordinatı)
     Restaurants / MenuItems            yemek platformu firmasının restoranları ve menüleri
     FoodCustomers                      Sıcak Sepet müşterileri (kayıtlı adres)
     FoodCouriers                       yemek kuryesinin yakası ve başlangıç noktası (Couriers satırına bağlı)
     FoodOrders / FoodOrderItems        yemek siparişi; OrderId bağlı kurye siparişi (Orders)
     Merchants.FoodModuleEnabled        yemek modülü açık mı (NULL = kapalı)
   Saatler sipariş alanı kuralıyla İstanbul yerel saati (TrTime).
   Çalıştırmadan önce yedek: sqlcmd -S "(localdb)\MSSQLLocalDB" -Q "BACKUP DATABASE KuryeOpsDb TO DISK='...\backups\pre-v10.bak' WITH INIT, COPY_ONLY"
   Çalıştırma: sqlcmd -S "(localdb)\MSSQLLocalDB" -d KuryeOpsDb -I -f 65001 -i scripts_v10_yemek.sql
   ===================================================================== */
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

IF COL_LENGTH(N'dbo.Merchants', N'FoodModuleEnabled') IS NULL
ALTER TABLE dbo.Merchants ADD FoodModuleEnabled BIT NULL;
GO

IF OBJECT_ID(N'dbo.FoodDistricts') IS NULL
CREATE TABLE dbo.FoodDistricts (
    FoodDistrictId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_FoodDistricts PRIMARY KEY,
    Side           NVARCHAR(10)  NOT NULL CONSTRAINT CK_FoodDistricts_Side CHECK (Side IN (N'Anadolu', N'Avrupa')),
    DistrictName   NVARCHAR(60)  NOT NULL CONSTRAINT UQ_FoodDistricts_Name UNIQUE,
    Lat            DECIMAL(9,6)  NOT NULL,
    Lng            DECIMAL(9,6)  NOT NULL
);
GO

IF OBJECT_ID(N'dbo.FoodNeighborhoods') IS NULL
CREATE TABLE dbo.FoodNeighborhoods (
    FoodNeighborhoodId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_FoodNeighborhoods PRIMARY KEY,
    FoodDistrictId     INT           NOT NULL CONSTRAINT FK_FoodNeighborhoods_Districts REFERENCES dbo.FoodDistricts(FoodDistrictId),
    NeighborhoodName   NVARCHAR(60)  NOT NULL,
    Lat                DECIMAL(9,6)  NOT NULL,
    Lng                DECIMAL(9,6)  NOT NULL,
    CONSTRAINT UQ_FoodNeighborhoods UNIQUE (FoodDistrictId, NeighborhoodName)
);
GO

IF OBJECT_ID(N'dbo.Restaurants') IS NULL
CREATE TABLE dbo.Restaurants (
    RestaurantId       INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Restaurants PRIMARY KEY,
    Code               NVARCHAR(20)  NOT NULL CONSTRAINT UQ_Restaurants_Code UNIQUE,
    RestaurantName     NVARCHAR(100) NOT NULL,
    MerchantId         INT           NOT NULL CONSTRAINT FK_Restaurants_Merchants REFERENCES dbo.Merchants(MerchantId),
    FoodNeighborhoodId INT           NOT NULL CONSTRAINT FK_Restaurants_Neighborhoods REFERENCES dbo.FoodNeighborhoods(FoodNeighborhoodId),
    Side               NVARCHAR(10)  NOT NULL CONSTRAINT CK_Restaurants_Side CHECK (Side IN (N'Anadolu', N'Avrupa')),
    Lat                DECIMAL(9,6)  NOT NULL,
    Lng                DECIMAL(9,6)  NOT NULL,
    Cuisine            NVARCHAR(40)  NOT NULL,
    PrepMinutes        INT           NOT NULL CONSTRAINT CK_Restaurants_Prep CHECK (PrepMinutes BETWEEN 1 AND 180),
    MinBasket          DECIMAL(10,2) NOT NULL CONSTRAINT CK_Restaurants_MinBasket CHECK (MinBasket >= 0),
    IsActive           BIT           NOT NULL CONSTRAINT DF_Restaurants_IsActive DEFAULT (1)
);
GO

IF OBJECT_ID(N'dbo.MenuItems') IS NULL
CREATE TABLE dbo.MenuItems (
    MenuItemId   INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_MenuItems PRIMARY KEY,
    RestaurantId INT           NOT NULL CONSTRAINT FK_MenuItems_Restaurants REFERENCES dbo.Restaurants(RestaurantId),
    ItemName     NVARCHAR(100) NOT NULL,
    Price        DECIMAL(10,2) NOT NULL CONSTRAINT CK_MenuItems_Price CHECK (Price >= 0),
    IsActive     BIT           NOT NULL CONSTRAINT DF_MenuItems_IsActive DEFAULT (1),
    CONSTRAINT UQ_MenuItems UNIQUE (RestaurantId, ItemName)
);
GO

IF OBJECT_ID(N'dbo.FoodCustomers') IS NULL
CREATE TABLE dbo.FoodCustomers (
    FoodCustomerId     INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_FoodCustomers PRIMARY KEY,
    Email              NVARCHAR(256) NOT NULL CONSTRAINT UQ_FoodCustomers_Email UNIQUE,
    FullName           NVARCHAR(100) NOT NULL,
    Phone              NVARCHAR(30)  NOT NULL,
    FoodNeighborhoodId INT           NOT NULL CONSTRAINT FK_FoodCustomers_Neighborhoods REFERENCES dbo.FoodNeighborhoods(FoodNeighborhoodId),
    AddressLine        NVARCHAR(250) NOT NULL,
    CreatedAt          DATETIME2(0)  NOT NULL
);
GO

IF OBJECT_ID(N'dbo.FoodCouriers') IS NULL
CREATE TABLE dbo.FoodCouriers (
    FoodCourierId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_FoodCouriers PRIMARY KEY,
    CourierId     INT          NOT NULL CONSTRAINT FK_FoodCouriers_Couriers REFERENCES dbo.Couriers(CourierId) CONSTRAINT UQ_FoodCouriers_Courier UNIQUE,
    Code          NVARCHAR(20) NOT NULL CONSTRAINT UQ_FoodCouriers_Code UNIQUE,
    Side          NVARCHAR(10) NOT NULL CONSTRAINT CK_FoodCouriers_Side CHECK (Side IN (N'Anadolu', N'Avrupa')),
    StartLat      DECIMAL(9,6) NOT NULL,
    StartLng      DECIMAL(9,6) NOT NULL
);
GO

IF OBJECT_ID(N'dbo.FoodOrders') IS NULL
CREATE TABLE dbo.FoodOrders (
    FoodOrderId        INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_FoodOrders PRIMARY KEY,
    TrackingNo         NVARCHAR(20)  NOT NULL CONSTRAINT UQ_FoodOrders_TrackingNo UNIQUE,
    FoodCustomerId     INT           NOT NULL CONSTRAINT FK_FoodOrders_Customers REFERENCES dbo.FoodCustomers(FoodCustomerId),
    RestaurantId       INT           NOT NULL CONSTRAINT FK_FoodOrders_Restaurants REFERENCES dbo.Restaurants(RestaurantId),
    Status             NVARCHAR(20)  NOT NULL CONSTRAINT CK_FoodOrders_Status CHECK (Status IN
                           (N'Received', N'Preparing', N'CourierAssigned', N'PickedUp', N'OnTheWay', N'Delivered', N'Cancelled')),
    CreatedAt          DATETIME2(0)  NOT NULL,
    AcceptedAt         DATETIME2(0)  NULL,
    PrepMinutes        INT           NULL,
    PickedUpAt         DATETIME2(0)  NULL,
    DeliveredAt        DATETIME2(0)  NULL,
    CancelledAt        DATETIME2(0)  NULL,
    CancelReason       NVARCHAR(200) NULL,
    PromisedAt         DATETIME2(0)  NULL,
    FoodNeighborhoodId INT           NOT NULL CONSTRAINT FK_FoodOrders_Neighborhoods REFERENCES dbo.FoodNeighborhoods(FoodNeighborhoodId),
    AddressLine        NVARCHAR(250) NOT NULL,
    Lat                DECIMAL(9,6)  NOT NULL,
    Lng                DECIMAL(9,6)  NOT NULL,
    TotalAmount        DECIMAL(10,2) NOT NULL,
    FoodCourierId      INT           NULL CONSTRAINT FK_FoodOrders_FoodCouriers REFERENCES dbo.FoodCouriers(FoodCourierId),
    OrderId            INT           NULL CONSTRAINT FK_FoodOrders_Orders REFERENCES dbo.Orders(OrderId)
);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_FoodOrders_OrderId' AND object_id = OBJECT_ID(N'dbo.FoodOrders'))
CREATE UNIQUE INDEX UX_FoodOrders_OrderId ON dbo.FoodOrders (OrderId) WHERE OrderId IS NOT NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_FoodOrders_Restaurant_Status' AND object_id = OBJECT_ID(N'dbo.FoodOrders'))
CREATE INDEX IX_FoodOrders_Restaurant_Status ON dbo.FoodOrders (RestaurantId, Status, CreatedAt);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_FoodOrders_Customer' AND object_id = OBJECT_ID(N'dbo.FoodOrders'))
CREATE INDEX IX_FoodOrders_Customer ON dbo.FoodOrders (FoodCustomerId, CreatedAt);
GO

IF OBJECT_ID(N'dbo.FoodOrderItems') IS NULL
CREATE TABLE dbo.FoodOrderItems (
    FoodOrderItemId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_FoodOrderItems PRIMARY KEY,
    FoodOrderId     INT           NOT NULL CONSTRAINT FK_FoodOrderItems_FoodOrders REFERENCES dbo.FoodOrders(FoodOrderId),
    ItemName        NVARCHAR(100) NOT NULL,
    Quantity        INT           NOT NULL CONSTRAINT CK_FoodOrderItems_Qty CHECK (Quantity BETWEEN 1 AND 99),
    UnitPrice       DECIMAL(10,2) NOT NULL
);
GO

PRINT N'scripts_v10_yemek.sql tamam.';
GO
