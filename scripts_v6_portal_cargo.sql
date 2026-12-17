/* =====================================================================
   Transvia v6: kargo modülü (şube / aktarma merkezi / depo, mahalle bazlı dağıtım bölgeleri, kargocu ↔ bölge,
   kargo gönderileri ve durum geçmişi), açılış sitesi teklif talepleri, servis durumu ölçümleri ve olayları.
   scripts_v5_freight.sql'den SONRA çalıştırılır. Tekrar çalıştırılabilir (IF NOT EXISTS / MERGE).
   DROP TABLE, veri silme, TRUNCATE yok. Mevcut veri (API anahtarları, siparişler, sevkiyatlar) değişmez.
   Çalıştırmadan önce yedek: sqlcmd -S "(localdb)\MSSQLLocalDB" -Q "BACKUP DATABASE KuryeOpsDb TO DISK='...\backups\pre-v6.bak' WITH INIT, COPY_ONLY"
   Çalıştırma: sqlcmd -S "(localdb)\MSSQLLocalDB" -d KuryeOpsDb -I -f 65001 -i scripts_v6_portal_cargo.sql
   Yeni tablolar: CargoHubs, DistributionZones, DistributionZoneAreas, CargoCourierZones, CargoShipments, CargoEvents
   (mevcut "Hubs" tablosu kurye siparişlerinin merkezidir; kargo şubeleri ayrı tabloda tutulur).
   Mevcut tablolara: Plans.FeaturesJson'a mode_cargo (Growth ve Scale); Merchants'a TaxNumber ve Email (firma bilgileri, /Hesap).
   Açılış sitesi ve servis durumu: QuoteRequests, ServiceHealthSamples, ServiceIncidents.
   ===================================================================== */
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/* ---------- Kargo noktaları: şube, aktarma merkezi, depo ---------- */
IF OBJECT_ID(N'dbo.CargoHubs') IS NULL
CREATE TABLE dbo.CargoHubs (
    CargoHubId    INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_CargoHubs PRIMARY KEY,
    Code          NVARCHAR(12)  NOT NULL CONSTRAINT UQ_CargoHubs_Code UNIQUE,
    HubName       NVARCHAR(80)  NOT NULL,
    Kind          NVARCHAR(10)  NOT NULL CONSTRAINT CK_CargoHubs_Kind CHECK (Kind IN (N'Branch', N'Transfer', N'Depot')),
    District      NVARCHAR(40)  NOT NULL,
    AddressLine   NVARCHAR(200) NOT NULL,
    Phone         NVARCHAR(20)  NULL,
    OpeningHours  NVARCHAR(60)  NULL,
    CapacityPerDay INT          NULL CONSTRAINT CK_CargoHubs_Capacity CHECK (CapacityPerDay IS NULL OR CapacityPerDay > 0),
    Lat           DECIMAL(9,6)  NOT NULL CONSTRAINT CK_CargoHubs_Lat CHECK (Lat BETWEEN -90 AND 90),
    Lon           DECIMAL(9,6)  NOT NULL CONSTRAINT CK_CargoHubs_Lon CHECK (Lon BETWEEN -180 AND 180),
    IsActive      BIT           NOT NULL CONSTRAINT DF_CargoHubs_IsActive DEFAULT (1)
);
GO

/* ---------- Dağıtım bölgeleri: bir dağıtım şubesine bağlı mahalle grubu ---------- */
IF OBJECT_ID(N'dbo.DistributionZones') IS NULL
CREATE TABLE dbo.DistributionZones (
    DistributionZoneId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_DistributionZones PRIMARY KEY,
    Code          NVARCHAR(12)  NOT NULL CONSTRAINT UQ_DistributionZones_Code UNIQUE,
    ZoneName      NVARCHAR(80)  NOT NULL,
    District      NVARCHAR(40)  NOT NULL,
    CargoHubId    INT           NOT NULL CONSTRAINT FK_DistributionZones_CargoHubs REFERENCES dbo.CargoHubs(CargoHubId),
    IsActive      BIT           NOT NULL CONSTRAINT DF_DistributionZones_IsActive DEFAULT (1)
);
GO

/* ---------- Bölgenin mahalleleri: bir mahalle (ilçe + mahalle) yalnızca bir bölgeye aittir ---------- */
IF OBJECT_ID(N'dbo.DistributionZoneAreas') IS NULL
CREATE TABLE dbo.DistributionZoneAreas (
    DistributionZoneAreaId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_DistributionZoneAreas PRIMARY KEY,
    DistributionZoneId INT       NOT NULL CONSTRAINT FK_DistributionZoneAreas_Zones REFERENCES dbo.DistributionZones(DistributionZoneId),
    District      NVARCHAR(40)  NOT NULL,
    Neighbourhood NVARCHAR(60)  NOT NULL,
    CenterLat     DECIMAL(9,6)  NOT NULL CONSTRAINT CK_DistributionZoneAreas_Lat CHECK (CenterLat BETWEEN -90 AND 90),
    CenterLon     DECIMAL(9,6)  NOT NULL CONSTRAINT CK_DistributionZoneAreas_Lon CHECK (CenterLon BETWEEN -180 AND 180),
    CONSTRAINT UQ_DistributionZoneAreas_Place UNIQUE (District, Neighbourhood)
);
GO

/* ---------- Kargocu ↔ bölge (kargocu = Identity kullanıcısı, CargoCourier rolü) ---------- */
IF OBJECT_ID(N'dbo.CargoCourierZones') IS NULL
CREATE TABLE dbo.CargoCourierZones (
    CargoCourierZoneId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_CargoCourierZones PRIMARY KEY,
    UserId        NVARCHAR(450) NOT NULL,
    CourierName   NVARCHAR(80)  NOT NULL,
    DistributionZoneId INT       NOT NULL CONSTRAINT FK_CargoCourierZones_Zones REFERENCES dbo.DistributionZones(DistributionZoneId),
    IsActive      BIT           NOT NULL CONSTRAINT DF_CargoCourierZones_IsActive DEFAULT (1),
    CONSTRAINT UQ_CargoCourierZones_UserZone UNIQUE (UserId, DistributionZoneId)
);
GO

/* ---------- Kargo gönderileri ---------- */
IF OBJECT_ID(N'dbo.CargoShipments') IS NULL
CREATE TABLE dbo.CargoShipments (
    CargoShipmentId   INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_CargoShipments PRIMARY KEY,
    MerchantId        INT            NOT NULL CONSTRAINT FK_CargoShipments_Merchants REFERENCES dbo.Merchants(MerchantId),
    TrackingNo        NVARCHAR(20)   NOT NULL CONSTRAINT UQ_CargoShipments_TrackingNo UNIQUE,
    TrackingToken     VARCHAR(64)    NOT NULL CONSTRAINT UQ_CargoShipments_TrackingToken UNIQUE,
    SenderName        NVARCHAR(100)  NOT NULL,
    SenderPhone       NVARCHAR(20)   NULL,
    RecipientName     NVARCHAR(100)  NOT NULL,
    RecipientPhone    NVARCHAR(20)   NULL,
    District          NVARCHAR(40)   NOT NULL,
    Neighbourhood     NVARCHAR(60)   NOT NULL,
    AddressLine       NVARCHAR(200)  NOT NULL,
    Lat               DECIMAL(9,6)   NOT NULL CONSTRAINT CK_CargoShipments_Lat CHECK (Lat BETWEEN -90 AND 90),
    Lon               DECIMAL(9,6)   NOT NULL CONSTRAINT CK_CargoShipments_Lon CHECK (Lon BETWEEN -180 AND 180),
    WeightKg          DECIMAL(8,2)   NOT NULL CONSTRAINT CK_CargoShipments_Weight CHECK (WeightKg > 0),
    Desi              DECIMAL(8,2)   NOT NULL CONSTRAINT CK_CargoShipments_Desi CHECK (Desi > 0),
    Status            VARCHAR(16)    NOT NULL CONSTRAINT CK_CargoShipments_Status CHECK (Status IN
                          ('Accepted', 'AtBranch', 'ToTransfer', 'AtTransfer', 'AtDistribution', 'OutForDelivery', 'Delivered', 'DeliveryFailed', 'HeldAtBranch')),
    OriginHubId       INT            NOT NULL CONSTRAINT FK_CargoShipments_OriginHub REFERENCES dbo.CargoHubs(CargoHubId),
    DistributionZoneId INT           NULL CONSTRAINT FK_CargoShipments_Zone REFERENCES dbo.DistributionZones(DistributionZoneId),
    CourierUserId     NVARCHAR(450)  NULL,
    CreatedAt         DATETIME2(0)   NOT NULL,
    UpdatedAt         DATETIME2(0)   NOT NULL,
    DeliveredAt       DATETIME2(0)   NULL,
    RowVersion        ROWVERSION     NOT NULL
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_CargoShipments_Zone_Status')
    CREATE INDEX IX_CargoShipments_Zone_Status ON dbo.CargoShipments (DistributionZoneId, Status);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_CargoShipments_Merchant_Created')
    CREATE INDEX IX_CargoShipments_Merchant_Created ON dbo.CargoShipments (MerchantId, CreatedAt DESC);
GO

/* ---------- Durum geçmişi (her geçiş bir satır) ---------- */
IF OBJECT_ID(N'dbo.CargoEvents') IS NULL
CREATE TABLE dbo.CargoEvents (
    CargoEventId      BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_CargoEvents PRIMARY KEY,
    CargoShipmentId   INT            NOT NULL CONSTRAINT FK_CargoEvents_Shipments REFERENCES dbo.CargoShipments(CargoShipmentId),
    Status            VARCHAR(16)    NOT NULL,
    CargoHubId        INT            NULL CONSTRAINT FK_CargoEvents_Hubs REFERENCES dbo.CargoHubs(CargoHubId),
    Note              NVARCHAR(200)  NULL,
    ActorRole         NVARCHAR(30)   NOT NULL,
    CreatedBy         NVARCHAR(256)  NULL,
    CreatedAt         DATETIME2(0)   NOT NULL
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_CargoEvents_Shipment')
    CREATE INDEX IX_CargoEvents_Shipment ON dbo.CargoEvents (CargoShipmentId, CreatedAt);
GO

/* ---------- Paket: kargo modülü Growth ve Scale'de açık ---------- */
UPDATE dbo.Plans SET FeaturesJson = JSON_MODIFY(FeaturesJson, '$.mode_cargo', CAST(CASE WHEN Code IN (N'growth', N'scale') THEN 1 ELSE 0 END AS BIT))
WHERE JSON_VALUE(FeaturesJson, '$.mode_cargo') IS NULL;
GO

/* ---------- Örnek kargo ağı (İstanbul): 2 şube, 1 aktarma merkezi, 1 depo, 3 bölge ---------- */
MERGE dbo.CargoHubs AS t
USING (VALUES
    (N'IST-KDK', N'Kadıköy Şubesi',            N'Branch',   N'Kadıköy',  N'Caferağa Mah. Moda Cad. No:42, Kadıköy',          N'+90 216 000 00 01', N'Hafta içi 08:30-19:00, Cumartesi 09:00-14:00', 1200, 40.986900, 29.026100),
    (N'IST-USK', N'Üsküdar Şubesi',            N'Branch',   N'Üsküdar',  N'Mimar Sinan Mah. Hakimiyeti Milliye Cad. No:18',  N'+90 216 000 00 02', N'Hafta içi 08:30-19:00, Cumartesi 09:00-14:00', 900,  41.025600, 29.015300),
    (N'IST-TRF', N'Anadolu Aktarma Merkezi',   N'Transfer', N'Tuzla',    N'Orhanlı Mah. Lojistik Cad. No:3, Tuzla',          N'+90 216 000 00 10', N'7/24',                                         25000, 40.876200, 29.357800),
    (N'IST-DEP', N'Ataşehir Depo',             N'Depot',    N'Ataşehir', N'Küçükbakkalköy Mah. Depo Sk. No:7, Ataşehir',     N'+90 216 000 00 20', N'Hafta içi 07:00-22:00',                        5000, 40.983100, 29.110600)
) AS s (Code, HubName, Kind, District, AddressLine, Phone, OpeningHours, CapacityPerDay, Lat, Lon)
ON t.Code = s.Code
WHEN NOT MATCHED THEN INSERT (Code, HubName, Kind, District, AddressLine, Phone, OpeningHours, CapacityPerDay, Lat, Lon)
    VALUES (s.Code, s.HubName, s.Kind, s.District, s.AddressLine, s.Phone, s.OpeningHours, s.CapacityPerDay, s.Lat, s.Lon);
GO

MERGE dbo.DistributionZones AS t
USING (SELECT z.Code, z.ZoneName, z.District, h.CargoHubId FROM (VALUES
    (N'KDK-1', N'Kadıköy Sahil',   N'Kadıköy', N'IST-KDK'),
    (N'KDK-2', N'Kadıköy İç',      N'Kadıköy', N'IST-KDK'),
    (N'USK-1', N'Üsküdar Merkez',  N'Üsküdar', N'IST-USK')
) AS z (Code, ZoneName, District, HubCode) JOIN dbo.CargoHubs h ON h.Code = z.HubCode) AS s
ON t.Code = s.Code
WHEN NOT MATCHED THEN INSERT (Code, ZoneName, District, CargoHubId) VALUES (s.Code, s.ZoneName, s.District, s.CargoHubId);
GO

MERGE dbo.DistributionZoneAreas AS t
USING (SELECT z.DistributionZoneId, a.District, a.Neighbourhood, a.Lat, a.Lon FROM (VALUES
    (N'KDK-1', N'Kadıköy', N'Caferağa',     40.984800, 29.025300),
    (N'KDK-1', N'Kadıköy', N'Osmanağa',     40.990400, 29.029600),
    (N'KDK-1', N'Kadıköy', N'Fenerbahçe',   40.972500, 29.040800),
    (N'KDK-2', N'Kadıköy', N'Koşuyolu',     41.003100, 29.040500),
    (N'KDK-2', N'Kadıköy', N'Fikirtepe',    40.994700, 29.049900),
    (N'KDK-2', N'Kadıköy', N'Göztepe',      40.977900, 29.061600),
    (N'USK-1', N'Üsküdar', N'Mimar Sinan',  41.025600, 29.015300),
    (N'USK-1', N'Üsküdar', N'Aziz Mahmut Hüdayi', 41.022400, 29.012100),
    (N'USK-1', N'Üsküdar', N'Altunizade',   41.021300, 29.043800)
) AS a (ZoneCode, District, Neighbourhood, Lat, Lon) JOIN dbo.DistributionZones z ON z.Code = a.ZoneCode) AS s
ON t.District = s.District AND t.Neighbourhood = s.Neighbourhood
WHEN NOT MATCHED THEN INSERT (DistributionZoneId, District, Neighbourhood, CenterLat, CenterLon)
    VALUES (s.DistributionZoneId, s.District, s.Neighbourhood, s.Lat, s.Lon);
GO

/* ---------- Firma bilgileri (/Hesap): vergi no ve e-posta ---------- */
IF COL_LENGTH(N'dbo.Merchants', N'TaxNumber') IS NULL
    ALTER TABLE dbo.Merchants ADD TaxNumber NVARCHAR(20) NULL;
GO
IF COL_LENGTH(N'dbo.Merchants', N'Email') IS NULL
    ALTER TABLE dbo.Merchants ADD Email NVARCHAR(256) NULL;
GO

/* ---------- Açılış sitesi: kurumsal teklif talepleri ---------- */
IF OBJECT_ID(N'dbo.QuoteRequests') IS NULL
CREATE TABLE dbo.QuoteRequests (
    QuoteRequestId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_QuoteRequests PRIMARY KEY,
    FullName      NVARCHAR(120)  NOT NULL,
    Company       NVARCHAR(160)  NOT NULL,
    Email         NVARCHAR(256)  NOT NULL,
    Phone         NVARCHAR(40)   NULL,
    Modes         NVARCHAR(100)  NULL,   -- virgülle: courier,cargo,sea,air,rail
    MonthlyVolume NVARCHAR(60)   NULL,
    Message       NVARCHAR(2000) NULL,
    Language      NVARCHAR(2)    NOT NULL CONSTRAINT DF_QuoteRequests_Language DEFAULT (N'tr')
                  CONSTRAINT CK_QuoteRequests_Language CHECK (Language IN (N'tr', N'en')),
    Status        NVARCHAR(12)   NOT NULL CONSTRAINT DF_QuoteRequests_Status DEFAULT (N'New')
                  CONSTRAINT CK_QuoteRequests_Status CHECK (Status IN (N'New', N'Contacted', N'Closed')),
    CreatedAt     DATETIME2(0)   NOT NULL CONSTRAINT DF_QuoteRequests_CreatedAt DEFAULT (SYSUTCDATETIME())
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_QuoteRequests_CreatedAt')
    CREATE INDEX IX_QuoteRequests_CreatedAt ON dbo.QuoteRequests (CreatedAt DESC);
GO

/* ---------- Servis durumu: 60 sn'lik sağlık ölçümleri (90 gün tutulur) ---------- */
IF OBJECT_ID(N'dbo.ServiceHealthSamples') IS NULL
CREATE TABLE dbo.ServiceHealthSamples (
    ServiceHealthSampleId BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ServiceHealthSamples PRIMARY KEY,
    Service       NVARCHAR(20)  NOT NULL,   -- panel, tracking, api, webhooks, realtime, maps
    Status        NVARCHAR(12)  NOT NULL CONSTRAINT CK_ServiceHealthSamples_Status CHECK (Status IN (N'Operational', N'Degraded', N'Outage')),
    ResponseMs    INT           NULL CONSTRAINT CK_ServiceHealthSamples_ResponseMs CHECK (ResponseMs IS NULL OR ResponseMs >= 0),
    CheckedAtUtc  DATETIME2(0)  NOT NULL
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ServiceHealthSamples_Service_CheckedAt')
    CREATE INDEX IX_ServiceHealthSamples_Service_CheckedAt ON dbo.ServiceHealthSamples (Service, CheckedAtUtc) INCLUDE (Status, ResponseMs);
GO

/* ---------- Servis durumu: olaylar ve duyurular ---------- */
IF OBJECT_ID(N'dbo.ServiceIncidents') IS NULL
CREATE TABLE dbo.ServiceIncidents (
    ServiceIncidentId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ServiceIncidents PRIMARY KEY,
    Service       NVARCHAR(20)  NOT NULL,
    Title         NVARCHAR(200) NOT NULL,
    Status        NVARCHAR(14)  NOT NULL CONSTRAINT CK_ServiceIncidents_Status CHECK (Status IN (N'Investigating', N'Identified', N'Fixing', N'Resolved')),
    IsAutomatic   BIT           NOT NULL CONSTRAINT DF_ServiceIncidents_IsAutomatic DEFAULT (0),
    StartedUtc    DATETIME2(0)  NOT NULL,
    ResolvedUtc   DATETIME2(0)  NULL,
    Updates       NVARCHAR(MAX) NOT NULL CONSTRAINT DF_ServiceIncidents_Updates DEFAULT (N'[]'),   -- JSON: [{at, status, note}]
    CONSTRAINT CK_ServiceIncidents_Resolved CHECK ((Status = N'Resolved' AND ResolvedUtc IS NOT NULL) OR (Status <> N'Resolved' AND ResolvedUtc IS NULL))
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ServiceIncidents_StartedUtc')
    CREATE INDEX IX_ServiceIncidents_StartedUtc ON dbo.ServiceIncidents (StartedUtc DESC);
GO

PRINT N'scripts_v6_portal_cargo.sql: kargo, teklif ve servis durumu tabloları hazır.';
GO
