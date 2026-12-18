/* =====================================================================
   Transvia v7: toplu düzeltme (docs/toplu-duzeltme/TOPLU-DUZELTME.md).
   scripts_v6_portal_cargo.sql'den SONRA çalıştırılır. Tekrar çalıştırılabilir (IF ... IS NULL).
   YALNIZCA EKLEYİCİ: yeni tablo, yeni NULL sütun, yeni indeks. Veri değiştirmez, silmez.
   Çalıştırmadan önce yedek: sqlcmd -S "(localdb)\MSSQLLocalDB" -Q "BACKUP DATABASE KuryeOpsDb TO DISK='...\backups\pre-v7.bak' WITH INIT, COPY_ONLY"
   Çalıştırma: sqlcmd -S "(localdb)\MSSQLLocalDB" -d KuryeOpsDb -I -f 65001 -i scripts_v7_toplu.sql
   Yeni tablolar: MerchantCargoHubs (firma-şube sözleşmesi), CargoVehicles (kargo araçları, firma sahipliği),
                  DeliveryRescheduleRequests (teslimatı yeniden planlama talepleri).
   Yeni sütunlar: Merchants.Slug, CargoHubs.City, CargoShipments.DestinationHubId / CargoVehicleId, QuoteRequests.PlanCode.
   ===================================================================== */
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/* ---------- Firma kısa adı (seed eşlemesi). Mevcut firmalarda boş kalır. ---------- */
IF COL_LENGTH(N'dbo.Merchants', N'Slug') IS NULL
ALTER TABLE dbo.Merchants ADD Slug NVARCHAR(60) NULL;
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_Merchants_Slug')
CREATE UNIQUE INDEX UX_Merchants_Slug ON dbo.Merchants(Slug) WHERE Slug IS NOT NULL;
GO

/* ---------- Kargo şubesinin şehri (İstanbul dışı şubeler) ---------- */
IF COL_LENGTH(N'dbo.CargoHubs', N'City') IS NULL
ALTER TABLE dbo.CargoHubs ADD City NVARCHAR(40) NULL;
GO

/* ---------- Firma - şube sözleşmesi: firma yalnızca sözleşmeli şubeleri görür ---------- */
IF OBJECT_ID(N'dbo.MerchantCargoHubs') IS NULL
CREATE TABLE dbo.MerchantCargoHubs (
    MerchantCargoHubId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_MerchantCargoHubs PRIMARY KEY,
    MerchantId    INT          NOT NULL CONSTRAINT FK_MerchantCargoHubs_Merchants REFERENCES dbo.Merchants(MerchantId),
    CargoHubId    INT          NOT NULL CONSTRAINT FK_MerchantCargoHubs_CargoHubs REFERENCES dbo.CargoHubs(CargoHubId),
    ContractedAt  DATETIME2(0) NOT NULL CONSTRAINT DF_MerchantCargoHubs_ContractedAt DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT UQ_MerchantCargoHubs UNIQUE (MerchantId, CargoHubId)
);
GO

/* ---------- Kargo araçları: MerchantId boşsa Transvia filosu (yalnızca yönetici görür) ---------- */
IF OBJECT_ID(N'dbo.CargoVehicles') IS NULL
CREATE TABLE dbo.CargoVehicles (
    CargoVehicleId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_CargoVehicles PRIMARY KEY,
    PlateNo       NVARCHAR(16)  NOT NULL CONSTRAINT UQ_CargoVehicles_PlateNo UNIQUE,
    VehicleKind   NVARCHAR(20)  NOT NULL,
    CapacityKg    INT           NOT NULL CONSTRAINT CK_CargoVehicles_Capacity CHECK (CapacityKg > 0),
    MerchantId    INT           NULL CONSTRAINT FK_CargoVehicles_Merchants REFERENCES dbo.Merchants(MerchantId),
    HomeHubId     INT           NULL CONSTRAINT FK_CargoVehicles_CargoHubs REFERENCES dbo.CargoHubs(CargoHubId),
    Status        NVARCHAR(20)  NOT NULL CONSTRAINT DF_CargoVehicles_Status DEFAULT (N'Available')
                  CONSTRAINT CK_CargoVehicles_Status CHECK (Status IN (N'Available', N'OnRoute', N'Maintenance')),
    CreatedAt     DATETIME2(0)  NOT NULL CONSTRAINT DF_CargoVehicles_CreatedAt DEFAULT (SYSUTCDATETIME())
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_CargoVehicles_MerchantId')
CREATE INDEX IX_CargoVehicles_MerchantId ON dbo.CargoVehicles(MerchantId);
GO

/* ---------- Kargo gönderisi: varış şubesi ve araç (eski satırlarda boş) ---------- */
IF COL_LENGTH(N'dbo.CargoShipments', N'DestinationHubId') IS NULL
ALTER TABLE dbo.CargoShipments ADD DestinationHubId INT NULL CONSTRAINT FK_CargoShipments_DestinationHub REFERENCES dbo.CargoHubs(CargoHubId);
GO
IF COL_LENGTH(N'dbo.CargoShipments', N'CargoVehicleId') IS NULL
ALTER TABLE dbo.CargoShipments ADD CargoVehicleId INT NULL CONSTRAINT FK_CargoShipments_CargoVehicles REFERENCES dbo.CargoVehicles(CargoVehicleId);
GO

/* ---------- Teklif talebinde seçilen paket: starter | growth | scale | undecided ---------- */
IF COL_LENGTH(N'dbo.QuoteRequests', N'PlanCode') IS NULL
ALTER TABLE dbo.QuoteRequests ADD PlanCode NVARCHAR(20) NULL;
GO

/* ---------- Teslimatı yeniden planlama talepleri ---------- */
IF OBJECT_ID(N'dbo.DeliveryRescheduleRequests') IS NULL
CREATE TABLE dbo.DeliveryRescheduleRequests (
    DeliveryRescheduleRequestId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_DeliveryRescheduleRequests PRIMARY KEY,
    OrderId       INT            NOT NULL CONSTRAINT FK_DeliveryRescheduleRequests_Orders REFERENCES dbo.Orders(OrderId),
    RequestedDate DATE           NOT NULL,
    WindowStart   TIME(0)        NOT NULL,
    WindowEnd     TIME(0)        NOT NULL,
    ReasonCode    NVARCHAR(20)   NOT NULL CONSTRAINT CK_DeliveryRescheduleRequests_Reason
                  CHECK (ReasonCode IN (N'not_home', N'other_address', N'other_day', N'other')),
    Note          NVARCHAR(500)  NULL,
    Status        NVARCHAR(12)   NOT NULL CONSTRAINT DF_DeliveryRescheduleRequests_Status DEFAULT (N'Pending')
                  CONSTRAINT CK_DeliveryRescheduleRequests_Status CHECK (Status IN (N'Pending', N'Approved', N'Rejected')),
    RejectReason  NVARCHAR(300)  NULL,
    CreatedAt     DATETIME2(0)   NOT NULL CONSTRAINT DF_DeliveryRescheduleRequests_CreatedAt DEFAULT (SYSUTCDATETIME()),
    DecidedAt     DATETIME2(0)   NULL,
    DecidedBy     NVARCHAR(256)  NULL,
    CONSTRAINT CK_DeliveryRescheduleRequests_Window CHECK (WindowEnd > WindowStart)
);
GO
-- Bir siparişte aynı anda yalnızca bir bekleyen talep.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_DeliveryRescheduleRequests_Pending')
CREATE UNIQUE INDEX UX_DeliveryRescheduleRequests_Pending ON dbo.DeliveryRescheduleRequests(OrderId) WHERE Status = N'Pending';
GO

PRINT N'scripts_v7_toplu.sql tamam.';
GO
