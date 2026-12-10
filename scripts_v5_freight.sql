/* =====================================================================
   KuryeOps v5: deniz (konteyner), hava (AWB) ve demiryolu (CIM/SMGS) yük taşımacılığı.
   scripts_v4_*.sql'den SONRA çalıştırılır. Tekrar çalıştırılabilir (IF NOT EXISTS / MERGE).
   DROP TABLE, veri silme, TRUNCATE yok. Mevcut veri (API anahtarları, siparişler) değişmez.
   Çalıştırma: sqlcmd -S "(localdb)\MSSQLLocalDB" -d KuryeOpsDb -I -f 65001 -i scripts_v5_freight.sql
   Yeni tablolar (11): Locations, Carriers, TransportUnits, Shipments, ShipmentLegs, ShipmentEquipment,
   ShipmentDocuments, MilestoneTemplates, ShipmentMilestones, PositionSnapshots, ShipmentCharges (toplam 62).
   Mevcut tablolara: ApiKeys.Scopes; Plans.FeaturesJson'a mode_sea / mode_air / mode_rail.
   ===================================================================== */
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/* ---------- Konumlar: liman, havalimanı, istasyon, sınır kapısı ---------- */
IF OBJECT_ID(N'dbo.Locations') IS NULL
CREATE TABLE dbo.Locations (
    LocationId    INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Locations PRIMARY KEY,
    Kind          NVARCHAR(10)  NOT NULL CONSTRAINT CK_Locations_Kind CHECK (Kind IN (N'Port', N'Airport', N'Station', N'Border')),
    Code          NVARCHAR(10)  NOT NULL CONSTRAINT UQ_Locations_Code UNIQUE,
    LocationName  NVARCHAR(80)  NOT NULL,
    Country       CHAR(2)       NOT NULL,
    Lat           DECIMAL(9,6)  NOT NULL CONSTRAINT CK_Locations_Lat CHECK (Lat BETWEEN -90 AND 90),
    Lon           DECIMAL(9,6)  NOT NULL CONSTRAINT CK_Locations_Lon CHECK (Lon BETWEEN -180 AND 180),
    GeofenceKm    DECIMAL(6,1)  NOT NULL CONSTRAINT CK_Locations_Geofence CHECK (GeofenceKm > 0)
);
GO

/* ---------- Taşıyıcılar (armatör, havayolu, demiryolu işletmesi) ---------- */
IF OBJECT_ID(N'dbo.Carriers') IS NULL
CREATE TABLE dbo.Carriers (
    CarrierId    INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Carriers PRIMARY KEY,
    Mode         VARCHAR(4)    NOT NULL CONSTRAINT CK_Carriers_Mode CHECK (Mode IN ('sea', 'air', 'rail')),
    CarrierName  NVARCHAR(100) NOT NULL,
    Code         NVARCHAR(10)  NOT NULL CONSTRAINT UQ_Carriers_Code UNIQUE
);
GO

/* ---------- Taşıtlar: gemi, uçuş, tren. ExternalTrackId = canlı akıştaki kimlik (MMSI, icao24, tren no). ---------- */
IF OBJECT_ID(N'dbo.TransportUnits') IS NULL
CREATE TABLE dbo.TransportUnits (
    TransportUnitId  INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_TransportUnits PRIMARY KEY,
    Mode             VARCHAR(4)    NOT NULL CONSTRAINT CK_TransportUnits_Mode CHECK (Mode IN ('sea', 'air', 'rail')),
    Kind             NVARCHAR(10)  NOT NULL CONSTRAINT CK_TransportUnits_Kind CHECK (Kind IN (N'Vessel', N'Flight', N'Train')),
    Ref              NVARCHAR(30)  NOT NULL CONSTRAINT UQ_TransportUnits_Ref UNIQUE,
    UnitName         NVARCHAR(80)  NOT NULL,
    ExternalTrackId  NVARCHAR(40)  NULL,
    CarrierId        INT           NULL CONSTRAINT FK_TransportUnits_Carriers REFERENCES dbo.Carriers(CarrierId),
    IsSimulated      BIT           NOT NULL CONSTRAINT DF_TransportUnits_IsSimulated DEFAULT (1)
);
GO

/* ---------- Sevkiyatlar ---------- */
IF OBJECT_ID(N'dbo.Shipments') IS NULL
CREATE TABLE dbo.Shipments (
    ShipmentId             INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Shipments PRIMARY KEY,
    MerchantId             INT            NOT NULL CONSTRAINT FK_Shipments_Merchants REFERENCES dbo.Merchants(MerchantId),
    Mode                   VARCHAR(4)     NOT NULL CONSTRAINT CK_Shipments_Mode CHECK (Mode IN ('sea', 'air', 'rail')),
    ReferenceNo            NVARCHAR(30)   NOT NULL CONSTRAINT UQ_Shipments_ReferenceNo UNIQUE,
    TrackingToken          VARCHAR(64)    NOT NULL CONSTRAINT UQ_Shipments_TrackingToken UNIQUE
                                          CONSTRAINT CK_Shipments_TrackingToken CHECK (LEN(TrackingToken) = 64),
    OriginLocationId       INT            NOT NULL CONSTRAINT FK_Shipments_Origin REFERENCES dbo.Locations(LocationId),
    DestinationLocationId  INT            NOT NULL CONSTRAINT FK_Shipments_Destination REFERENCES dbo.Locations(LocationId),
    CarrierId              INT            NULL CONSTRAINT FK_Shipments_Carriers REFERENCES dbo.Carriers(CarrierId),
    TransportUnitId        INT            NULL CONSTRAINT FK_Shipments_TransportUnits REFERENCES dbo.TransportUnits(TransportUnitId),
    Shipper                NVARCHAR(120)  NOT NULL,
    Consignee              NVARCHAR(120)  NOT NULL,
    CargoDescription       NVARCHAR(200)  NOT NULL,
    Pieces                 INT            NOT NULL CONSTRAINT CK_Shipments_Pieces CHECK (Pieces > 0),
    WeightKg               DECIMAL(10,2)  NOT NULL CONSTRAINT CK_Shipments_Weight CHECK (WeightKg > 0),
    FreeDays               INT            NOT NULL CONSTRAINT DF_Shipments_FreeDays DEFAULT (0) CONSTRAINT CK_Shipments_FreeDays CHECK (FreeDays >= 0),
    CurrentMilestoneSeq    INT            NOT NULL CONSTRAINT DF_Shipments_CurrentSeq DEFAULT (0),
    Status                 NVARCHAR(12)   NOT NULL CONSTRAINT DF_Shipments_Status DEFAULT (N'Booked')
                                          CONSTRAINT CK_Shipments_Status CHECK (Status IN (N'Booked', N'InTransit', N'Arrived', N'Delivered', N'Cancelled')),
    InternalNote           NVARCHAR(500)  NULL,
    ExternalRef            NVARCHAR(60)   NULL,
    CreatedAt              DATETIME2(0)   NOT NULL CONSTRAINT DF_Shipments_CreatedAt DEFAULT (SYSUTCDATETIME()),
    RowVersion             ROWVERSION     NOT NULL
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Shipments_Merchant_Mode' AND object_id = OBJECT_ID(N'dbo.Shipments'))
    CREATE INDEX IX_Shipments_Merchant_Mode ON dbo.Shipments(MerchantId, Mode, Status);
GO

/* ---------- Ayaklar (liman-liman, uçuş, tren hattı) ---------- */
IF OBJECT_ID(N'dbo.ShipmentLegs') IS NULL
CREATE TABLE dbo.ShipmentLegs (
    ShipmentLegId     INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ShipmentLegs PRIMARY KEY,
    ShipmentId        INT          NOT NULL CONSTRAINT FK_ShipmentLegs_Shipments REFERENCES dbo.Shipments(ShipmentId),
    Seq               INT          NOT NULL,
    FromLocationId    INT          NOT NULL CONSTRAINT FK_ShipmentLegs_From REFERENCES dbo.Locations(LocationId),
    ToLocationId      INT          NOT NULL CONSTRAINT FK_ShipmentLegs_To REFERENCES dbo.Locations(LocationId),
    TransportUnitId   INT          NULL CONSTRAINT FK_ShipmentLegs_TransportUnits REFERENCES dbo.TransportUnits(TransportUnitId),
    PlannedDeparture  DATETIME2(0) NULL,
    PlannedArrival    DATETIME2(0) NULL,
    ActualDeparture   DATETIME2(0) NULL,
    ActualArrival     DATETIME2(0) NULL,
    CONSTRAINT UQ_ShipmentLegs_Seq UNIQUE (ShipmentId, Seq)
);
GO

/* ---------- Ekipman: konteyner, ULD, vagon, platform ---------- */
IF OBJECT_ID(N'dbo.ShipmentEquipment') IS NULL
CREATE TABLE dbo.ShipmentEquipment (
    ShipmentEquipmentId  INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ShipmentEquipment PRIMARY KEY,
    ShipmentId           INT           NOT NULL CONSTRAINT FK_ShipmentEquipment_Shipments REFERENCES dbo.Shipments(ShipmentId),
    Kind                 NVARCHAR(16)  NOT NULL CONSTRAINT CK_ShipmentEquipment_Kind CHECK (Kind IN (N'Container40HC', N'Container20', N'ULD', N'Wagon', N'Platform')),
    Number               NVARCHAR(30)  NOT NULL,
    SealNo               NVARCHAR(30)  NULL,
    WeightKg             DECIMAL(10,2) NULL
);
GO

/* ---------- Belgeler: konşimento, AWB, CIM/SMGS senedi. SupersededAt dolu = tarihçe (yeniden konsinye). ---------- */
IF OBJECT_ID(N'dbo.ShipmentDocuments') IS NULL
CREATE TABLE dbo.ShipmentDocuments (
    ShipmentDocumentId   INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ShipmentDocuments PRIMARY KEY,
    ShipmentId           INT           NOT NULL CONSTRAINT FK_ShipmentDocuments_Shipments REFERENCES dbo.Shipments(ShipmentId),
    Kind                 NVARCHAR(8)   NOT NULL CONSTRAINT CK_ShipmentDocuments_Kind CHECK (Kind IN (N'BL', N'HBL', N'AWB', N'HAWB', N'CIM', N'SMGS', N'Invoice')),
    Number               NVARCHAR(40)  NOT NULL,
    ShipmentEquipmentId  INT           NULL CONSTRAINT FK_ShipmentDocuments_Equipment REFERENCES dbo.ShipmentEquipment(ShipmentEquipmentId),
    IssuedAt             DATETIME2(0)  NOT NULL CONSTRAINT DF_ShipmentDocuments_IssuedAt DEFAULT (SYSUTCDATETIME()),
    SupersededAt         DATETIME2(0)  NULL
);
GO

/* ---------- Kilometre taşı şablonları (mod başına sıralı) ---------- */
IF OBJECT_ID(N'dbo.MilestoneTemplates') IS NULL
CREATE TABLE dbo.MilestoneTemplates (
    MilestoneTemplateId  INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_MilestoneTemplates PRIMARY KEY,
    Mode                 VARCHAR(4)    NOT NULL CONSTRAINT CK_MilestoneTemplates_Mode CHECK (Mode IN ('sea', 'air', 'rail')),
    Seq                  INT           NOT NULL,
    Code                 VARCHAR(8)    NOT NULL,
    NameTr               NVARCHAR(80)  NOT NULL,
    Source               NVARCHAR(8)   NOT NULL CONSTRAINT CK_MilestoneTemplates_Source CHECK (Source IN (N'Manual', N'Auto')),
    AutoRule             NVARCHAR(16)  NOT NULL CONSTRAINT CK_MilestoneTemplates_AutoRule CHECK (AutoRule IN (N'None', N'PortCall', N'Departure', N'Arrival', N'BorderReached')),
    Effect               NVARCHAR(12)  NOT NULL CONSTRAINT DF_MilestoneTemplates_Effect DEFAULT (N'None')
                                       CONSTRAINT CK_MilestoneTemplates_Effect CHECK (Effect IN (N'None', N'Depart', N'Discharge', N'Release', N'Reconsign', N'Arrive', N'Deliver')),
    ButtonTr             NVARCHAR(60)  NULL,
    AutoLocationCode     NVARCHAR(10)  NULL,
    CONSTRAINT UQ_MilestoneTemplates_ModeSeq UNIQUE (Mode, Seq),
    CONSTRAINT UQ_MilestoneTemplates_ModeCode UNIQUE (Mode, Code)
);
GO

/* ---------- Sevkiyatın kilometre taşları: şablon başına tek satır (çift kayıt engeli) ---------- */
IF OBJECT_ID(N'dbo.ShipmentMilestones') IS NULL
CREATE TABLE dbo.ShipmentMilestones (
    ShipmentMilestoneId  INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ShipmentMilestones PRIMARY KEY,
    ShipmentId           INT            NOT NULL CONSTRAINT FK_ShipmentMilestones_Shipments REFERENCES dbo.Shipments(ShipmentId),
    MilestoneTemplateId  INT            NOT NULL CONSTRAINT FK_ShipmentMilestones_Templates REFERENCES dbo.MilestoneTemplates(MilestoneTemplateId),
    Status               NVARCHAR(8)    NOT NULL CONSTRAINT DF_ShipmentMilestones_Status DEFAULT (N'Planned')
                                        CONSTRAINT CK_ShipmentMilestones_Status CHECK (Status IN (N'Planned', N'Actual', N'Skipped')),
    PlannedAt            DATETIME2(0)   NULL,
    ActualAt             DATETIME2(0)   NULL,
    Source               NVARCHAR(8)    NULL CONSTRAINT CK_ShipmentMilestones_Source CHECK (Source IS NULL OR Source IN (N'Manual', N'Auto', N'Api')),
    RecordedByUserId     NVARCHAR(450)  NULL,
    Note                 NVARCHAR(300)  NULL,
    LocationId           INT            NULL CONSTRAINT FK_ShipmentMilestones_Locations REFERENCES dbo.Locations(LocationId),
    CONSTRAINT UQ_ShipmentMilestones_Template UNIQUE (ShipmentId, MilestoneTemplateId)
);
GO

/* ---------- Konum anlık görüntüleri (canlı akış ya da simülasyon) ---------- */
IF OBJECT_ID(N'dbo.PositionSnapshots') IS NULL
CREATE TABLE dbo.PositionSnapshots (
    PositionSnapshotId  BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_PositionSnapshots PRIMARY KEY,
    TransportUnitId     INT           NOT NULL CONSTRAINT FK_PositionSnapshots_TransportUnits REFERENCES dbo.TransportUnits(TransportUnitId),
    Lat                 DECIMAL(9,6)  NOT NULL CONSTRAINT CK_PositionSnapshots_Lat CHECK (Lat BETWEEN -90 AND 90),
    Lon                 DECIMAL(9,6)  NOT NULL CONSTRAINT CK_PositionSnapshots_Lon CHECK (Lon BETWEEN -180 AND 180),
    SpeedKmh            DECIMAL(7,1)  NOT NULL,
    Heading             DECIMAL(5,1)  NOT NULL,
    AltitudeFt          INT           NULL,
    RecordedAt          DATETIME2(0)  NOT NULL,
    Source              NVARCHAR(4)   NOT NULL CONSTRAINT CK_PositionSnapshots_Source CHECK (Source IN (N'Live', N'Sim'))
);
GO
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_PositionSnapshots_Unit_Time' AND object_id = OBJECT_ID(N'dbo.PositionSnapshots'))
    CREATE INDEX IX_PositionSnapshots_Unit_Time ON dbo.PositionSnapshots(TransportUnitId, RecordedAt DESC);
GO

/* ---------- Ücretler: demuraj, detention, elleçleme (takip sayfasında görünmez) ---------- */
IF OBJECT_ID(N'dbo.ShipmentCharges') IS NULL
CREATE TABLE dbo.ShipmentCharges (
    ShipmentChargeId  INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_ShipmentCharges PRIMARY KEY,
    ShipmentId        INT           NOT NULL CONSTRAINT FK_ShipmentCharges_Shipments REFERENCES dbo.Shipments(ShipmentId),
    Kind              NVARCHAR(10)  NOT NULL CONSTRAINT CK_ShipmentCharges_Kind CHECK (Kind IN (N'Demurrage', N'Detention', N'Handling')),
    Amount            DECIMAL(10,2) NOT NULL CONSTRAINT CK_ShipmentCharges_Amount CHECK (Amount >= 0),
    Currency          CHAR(3)       NOT NULL CONSTRAINT DF_ShipmentCharges_Currency DEFAULT ('USD'),
    AccruedAt         DATETIME2(0)  NOT NULL CONSTRAINT DF_ShipmentCharges_AccruedAt DEFAULT (SYSUTCDATETIME())
);
GO

/* ---------- API anahtarı kapsamları (NULL = eski anahtar: yalnızca sipariş uç noktaları, davranış değişmez) ---------- */
IF COL_LENGTH('dbo.ApiKeys', 'Scopes') IS NULL
    ALTER TABLE dbo.ApiKeys ADD Scopes NVARCHAR(200) NULL;
GO

/* ---------- Paket mod yetkileri: Starter yalnızca kurye, Growth + deniz + hava, Scale tüm modlar ---------- */
UPDATE dbo.Plans SET FeaturesJson = JSON_MODIFY(JSON_MODIFY(JSON_MODIFY(FeaturesJson,
        '$.mode_sea',  CAST(CASE WHEN Code IN (N'growth', N'scale') THEN 1 ELSE 0 END AS BIT)),
        '$.mode_air',  CAST(CASE WHEN Code IN (N'growth', N'scale') THEN 1 ELSE 0 END AS BIT)),
        '$.mode_rail', CAST(CASE WHEN Code = N'scale' THEN 1 ELSE 0 END AS BIT))
WHERE JSON_VALUE(FeaturesJson, '$.mode_sea') IS NULL;
GO

/* ---------- Tohum: kilometre taşı şablonları (MilestoneCatalog.cs ile birebir) ---------- */
MERGE dbo.MilestoneTemplates AS t
USING (VALUES
    ('sea', 1, 'BKG', N'Booking onaylandı', N'Manual', N'None', N'None', N'Booking onaylandı işaretle', NULL),
    ('sea', 2, 'EMP', N'Boş konteyner çıkışı', N'Manual', N'None', N'None', N'Boş konteyner çıktı işaretle', NULL),
    ('sea', 3, 'GTI', N'Limana giriş (gate-in)', N'Manual', N'None', N'None', N'Limana giriş işaretle', NULL),
    ('sea', 4, 'LOD', N'Gemiye yüklendi', N'Manual', N'None', N'None', N'Gemiye yüklendi işaretle', NULL),
    ('sea', 5, 'DEP', N'Gemi kalkışı', N'Manual', N'None', N'Depart', N'Gemi kalktı olarak işaretle', NULL),
    ('sea', 6, 'PC1', N'Pire limanı çağrısı', N'Auto', N'PortCall', N'None', NULL, N'GRPIR'),
    ('sea', 7, 'PC2', N'Valencia limanı çağrısı', N'Auto', N'PortCall', N'None', NULL, N'ESVLC'),
    ('sea', 8, 'ARR', N'Rotterdam varış', N'Auto', N'Arrival', N'Arrive', NULL, NULL),
    ('sea', 9, 'DIS', N'Boşaltma tamam', N'Manual', N'None', N'Discharge', N'Boşaltıldı olarak işaretle', NULL),
    ('sea', 10, 'CUS', N'Gümrük serbest', N'Manual', N'None', N'Release', N'Gümrük serbest işaretle', NULL),
    ('sea', 11, 'DLV', N'Teslim edildi', N'Manual', N'None', N'Deliver', N'Teslim edildi işaretle', NULL),
    ('air', 1, 'FWB', N'Belge ve rezervasyon', N'Manual', N'None', N'None', N'Belgeyi onayla (FWB)', NULL),
    ('air', 2, 'RCS', N'Kargo kabul edildi', N'Manual', N'None', N'None', N'Kargo kabul (RCS)', NULL),
    ('air', 3, 'MAN', N'Manifesto hazır', N'Manual', N'None', N'None', N'Manifestoyu onayla (MAN)', NULL),
    ('air', 4, 'DEP', N'Uçak kalktı', N'Manual', N'None', N'Depart', N'Uçak kalktı (DEP) işaretle', NULL),
    ('air', 5, 'ARR', N'Varış havalimanına indi', N'Auto', N'Arrival', N'Arrive', NULL, NULL),
    ('air', 6, 'RCF', N'Uçaktan teslim alındı', N'Manual', N'None', N'None', N'Uçaktan alındı (RCF)', NULL),
    ('air', 7, 'NFD', N'Alıcıya bildirim', N'Manual', N'None', N'None', N'Alıcıya bildir (NFD)', NULL),
    ('air', 8, 'DLV', N'Teslim edildi', N'Manual', N'None', N'Deliver', N'Teslim edildi (DLV)', NULL),
    ('rail', 1, 'CNT', N'Taşıma senedi düzenlendi', N'Manual', N'None', N'None', N'Senet düzenlendi işaretle', NULL),
    ('rail', 2, 'WGN', N'Vagonlar teslim alındı', N'Manual', N'None', N'None', N'Vagonlar alındı işaretle', NULL),
    ('rail', 3, 'DEP', N'İstasyondan hareket', N'Manual', N'None', N'Depart', N'Tren hareket etti işaretle', NULL),
    ('rail', 4, 'BRD', N'Sınıra ulaştı: Ahılkelek', N'Auto', N'BorderReached', N'None', NULL, N'GEAHK'),
    ('rail', 5, 'RCN', N'Yeniden konsinye: CIM → SMGS', N'Manual', N'None', N'Reconsign', N'Yeniden konsinye yap', NULL),
    ('rail', 6, 'CUS', N'Gümrük serbest', N'Manual', N'None', N'Release', N'Gümrük serbest işaretle', NULL),
    ('rail', 7, 'ARR', N'Bakü varış', N'Auto', N'Arrival', N'Arrive', NULL, NULL),
    ('rail', 8, 'DLV', N'Alıcıya teslim', N'Manual', N'None', N'Deliver', N'Teslim edildi işaretle', NULL)
) AS s(Mode, Seq, Code, NameTr, Source, AutoRule, Effect, ButtonTr, AutoLocationCode)
ON t.Mode = s.Mode AND t.Seq = s.Seq
WHEN MATCHED THEN UPDATE SET Code = s.Code, NameTr = s.NameTr, Source = s.Source, AutoRule = s.AutoRule, Effect = s.Effect,
    ButtonTr = s.ButtonTr, AutoLocationCode = s.AutoLocationCode
WHEN NOT MATCHED THEN INSERT (Mode, Seq, Code, NameTr, Source, AutoRule, Effect, ButtonTr, AutoLocationCode)
    VALUES (s.Mode, s.Seq, s.Code, s.NameTr, s.Source, s.AutoRule, s.Effect, s.ButtonTr, s.AutoLocationCode);
GO

/* ---------- Tohum: konumlar (koordinatlar prototipteki dizilerden) ---------- */
MERGE dbo.Locations AS t
USING (VALUES
    (N'Port', N'TRAMB', N'İstanbul / Ambarlı', 'TR', 41.000000, 28.980000, 15.0),
    (N'Port', N'GRPIR', N'Pire', 'GR', 37.940000, 23.640000, 15.0),
    (N'Port', N'ESVLC', N'Valencia', 'ES', 39.440000, -0.320000, 15.0),
    (N'Port', N'NLRTM', N'Rotterdam', 'NL', 51.970000, 3.950000, 15.0),
    (N'Port', N'TRMER', N'Mersin Limanı', 'TR', 36.790000, 34.640000, 15.0),
    (N'Port', N'TRIZM', N'İzmir Limanı', 'TR', 38.440000, 27.140000, 15.0),
    (N'Airport', N'IST', N'İstanbul Havalimanı', 'TR', 41.260000, 28.750000, 8.0),
    (N'Airport', N'SAW', N'Sabiha Gökçen', 'TR', 40.900000, 29.310000, 8.0),
    (N'Airport', N'ESB', N'Ankara Esenboğa', 'TR', 40.120000, 32.990000, 8.0),
    (N'Airport', N'ADB', N'İzmir Adnan Menderes', 'TR', 38.290000, 27.150000, 8.0),
    (N'Airport', N'FRA', N'Frankfurt', 'DE', 50.030000, 8.570000, 8.0),
    (N'Airport', N'LHR', N'Londra Heathrow', 'GB', 51.470000, -0.450000, 8.0),
    (N'Airport', N'CDG', N'Paris Charles de Gaulle', 'FR', 49.010000, 2.550000, 8.0),
    (N'Airport', N'AMS', N'Amsterdam Schiphol', 'NL', 52.310000, 4.760000, 8.0),
    (N'Airport', N'DXB', N'Dubai', 'AE', 25.250000, 55.360000, 8.0),
    (N'Station', N'TRMRS', N'Mersin Garı', 'TR', 36.800000, 34.640000, 5.0),
    (N'Station', N'TRKON', N'Konya', 'TR', 37.870000, 32.480000, 5.0),
    (N'Station', N'TRANK', N'Ankara Garı', 'TR', 39.930000, 32.850000, 5.0),
    (N'Station', N'TRSIV', N'Sivas', 'TR', 39.750000, 37.020000, 5.0),
    (N'Station', N'TRKRS', N'Kars', 'TR', 40.600000, 43.090000, 5.0),
    (N'Border', N'GEAHK', N'Ahılkelek (sınır)', 'GE', 41.400000, 43.490000, 10.0),
    (N'Station', N'GETBS', N'Tiflis', 'GE', 41.720000, 44.800000, 5.0),
    (N'Station', N'AZBAK', N'Bakü', 'AZ', 40.400000, 49.870000, 5.0)
) AS s(Kind, Code, LocationName, Country, Lat, Lon, GeofenceKm)
ON t.Code = s.Code
WHEN MATCHED THEN UPDATE SET Kind = s.Kind, LocationName = s.LocationName, Country = s.Country, Lat = s.Lat, Lon = s.Lon, GeofenceKm = s.GeofenceKm
WHEN NOT MATCHED THEN INSERT (Kind, Code, LocationName, Country, Lat, Lon, GeofenceKm)
    VALUES (s.Kind, s.Code, s.LocationName, s.Country, s.Lat, s.Lon, s.GeofenceKm);
GO

/* ---------- Tohum: taşıyıcılar ve taşıtlar (kurgusal adlar; uçuş numarası prototipteki gibi) ---------- */
MERGE dbo.Carriers AS t
USING (VALUES ('sea', N'Marmara Hat Denizcilik', N'MRL'), ('air', N'Anadolu Kargo Havayolu', N'AKH'), ('rail', N'Orta Koridor Demiryolu', N'OKD'))
    AS s(Mode, CarrierName, Code)
ON t.Code = s.Code
WHEN NOT MATCHED THEN INSERT (Mode, CarrierName, Code) VALUES (s.Mode, s.CarrierName, s.Code);
GO
MERGE dbo.TransportUnits AS t
USING (VALUES
    ('sea', N'Vessel', N'IMO9811000', N'MV Marmara Star', N'MRL'),
    ('air', N'Flight', N'TK6652', N'TK6652 İstanbul–Frankfurt', N'AKH'),
    ('rail', N'Train', N'BT-5521', N'Blok tren BT-5521', N'OKD')
) AS s(Mode, Kind, Ref, UnitName, CarrierCode)
ON t.Ref = s.Ref
WHEN NOT MATCHED THEN INSERT (Mode, Kind, Ref, UnitName, ExternalTrackId, CarrierId, IsSimulated)
    VALUES (s.Mode, s.Kind, s.Ref, s.UnitName, NULL, (SELECT CarrierId FROM dbo.Carriers WHERE Code = s.CarrierCode), 1);
GO

/* ---------- Tohum: üç demo sevkiyat (Moda Kitabevi). Yalnızca yoksa eklenir; ilk adımlar yapılmış durumda. ---------- */
DECLARE @m INT = (SELECT TOP 1 MerchantId FROM dbo.Merchants WHERE MerchantName = N'Moda Kitabevi' ORDER BY MerchantId);
DECLARE @now DATETIME2(0) = SYSUTCDATETIME();
IF @m IS NOT NULL
BEGIN
    DECLARE @loc TABLE (Code NVARCHAR(10), Id INT);
    INSERT @loc SELECT Code, LocationId FROM dbo.Locations;
    DECLARE @s INT;

    /* Deniz: Ambarlı → Pire → Valencia → Rotterdam, 40 ft HC */
    IF NOT EXISTS (SELECT 1 FROM dbo.Shipments WHERE ReferenceNo = N'BKG-24-08817')
    BEGIN
        INSERT dbo.Shipments (MerchantId, Mode, ReferenceNo, TrackingToken, OriginLocationId, DestinationLocationId, CarrierId, TransportUnitId,
            Shipper, Consignee, CargoDescription, Pieces, WeightKg, FreeDays, CurrentMilestoneSeq, Status, CreatedAt)
        VALUES (@m, 'sea', N'BKG-24-08817', LOWER(CONVERT(VARCHAR(64), CRYPT_GEN_RANDOM(32), 2)),
            (SELECT Id FROM @loc WHERE Code = N'TRAMB'), (SELECT Id FROM @loc WHERE Code = N'NLRTM'),
            (SELECT CarrierId FROM dbo.Carriers WHERE Code = N'MRL'), (SELECT TransportUnitId FROM dbo.TransportUnits WHERE Ref = N'IMO9811000'),
            N'Moda Kitabevi A.Ş.', N'Rotterdam Boekhandel B.V.', N'Kitap ve kırtasiye, paletli', 22, 14200, 7, 4, N'Booked', DATEADD(DAY, -2, @now));
        SET @s = SCOPE_IDENTITY();
        INSERT dbo.ShipmentLegs (ShipmentId, Seq, FromLocationId, ToLocationId, TransportUnitId, PlannedDeparture, PlannedArrival)
        SELECT @s, v.Seq, (SELECT Id FROM @loc WHERE Code = v.F), (SELECT Id FROM @loc WHERE Code = v.T),
               (SELECT TransportUnitId FROM dbo.TransportUnits WHERE Ref = N'IMO9811000'), DATEADD(DAY, v.D, @now), DATEADD(DAY, v.A, @now)
        FROM (VALUES (1, N'TRAMB', N'GRPIR', 0, 2), (2, N'GRPIR', N'ESVLC', 2, 6), (3, N'ESVLC', N'NLRTM', 6, 12)) v(Seq, F, T, D, A);
        INSERT dbo.ShipmentEquipment (ShipmentId, Kind, Number, SealNo, WeightKg) VALUES (@s, N'Container40HC', N'TCNU 4826157', N'ML-TR 0093421', 14200);
        INSERT dbo.ShipmentDocuments (ShipmentId, Kind, Number, IssuedAt) VALUES (@s, N'HBL', N'KO-2641-0093', DATEADD(DAY, -2, @now));
        INSERT dbo.ShipmentMilestones (ShipmentId, MilestoneTemplateId, Status, PlannedAt, ActualAt, Source)
        SELECT @s, t.MilestoneTemplateId, CASE WHEN t.Seq <= 4 THEN N'Actual' ELSE N'Planned' END, DATEADD(HOUR, (t.Seq - 4) * 24, @now),
               CASE WHEN t.Seq <= 4 THEN DATEADD(HOUR, (t.Seq - 5) * 12, @now) END, CASE WHEN t.Seq <= 4 THEN N'Manual' END
        FROM dbo.MilestoneTemplates t WHERE t.Mode = 'sea';
    END

    /* Hava: IST → FRA, AWB 235-4417 8821 */
    IF NOT EXISTS (SELECT 1 FROM dbo.Shipments WHERE ReferenceNo = N'235-4417 8821')
    BEGIN
        INSERT dbo.Shipments (MerchantId, Mode, ReferenceNo, TrackingToken, OriginLocationId, DestinationLocationId, CarrierId, TransportUnitId,
            Shipper, Consignee, CargoDescription, Pieces, WeightKg, FreeDays, CurrentMilestoneSeq, Status, CreatedAt)
        VALUES (@m, 'air', N'235-4417 8821', LOWER(CONVERT(VARCHAR(64), CRYPT_GEN_RANDOM(32), 2)),
            (SELECT Id FROM @loc WHERE Code = N'IST'), (SELECT Id FROM @loc WHERE Code = N'FRA'),
            (SELECT CarrierId FROM dbo.Carriers WHERE Code = N'AKH'), (SELECT TransportUnitId FROM dbo.TransportUnits WHERE Ref = N'TK6652'),
            N'Moda Kitabevi A.Ş.', N'Frankfurt Buchmesse Lager GmbH', N'Fuar kitapları', 12, 184, 0, 2, N'Booked', DATEADD(HOUR, -6, @now));
        SET @s = SCOPE_IDENTITY();
        INSERT dbo.ShipmentLegs (ShipmentId, Seq, FromLocationId, ToLocationId, TransportUnitId, PlannedDeparture, PlannedArrival)
        VALUES (@s, 1, (SELECT Id FROM @loc WHERE Code = N'IST'), (SELECT Id FROM @loc WHERE Code = N'FRA'),
            (SELECT TransportUnitId FROM dbo.TransportUnits WHERE Ref = N'TK6652'), DATEADD(HOUR, 2, @now), DATEADD(HOUR, 5, @now));
        INSERT dbo.ShipmentEquipment (ShipmentId, Kind, Number, WeightKg) VALUES (@s, N'ULD', N'AKE 12345 AK', 184);
        INSERT dbo.ShipmentDocuments (ShipmentId, Kind, Number, IssuedAt) VALUES (@s, N'AWB', N'235-4417 8821', DATEADD(HOUR, -6, @now));
        INSERT dbo.ShipmentMilestones (ShipmentId, MilestoneTemplateId, Status, PlannedAt, ActualAt, Source)
        SELECT @s, t.MilestoneTemplateId, CASE WHEN t.Seq <= 2 THEN N'Actual' ELSE N'Planned' END, DATEADD(HOUR, t.Seq - 2, @now),
               CASE WHEN t.Seq <= 2 THEN DATEADD(HOUR, (t.Seq - 3) * 2, @now) END, CASE WHEN t.Seq <= 2 THEN N'Manual' END
        FROM dbo.MilestoneTemplates t WHERE t.Mode = 'air';
    END

    /* Demiryolu: Mersin → Bakü, 4 vagon, vagon başına CIM senedi */
    IF NOT EXISTS (SELECT 1 FROM dbo.Shipments WHERE ReferenceNo = N'BT-5521')
    BEGIN
        INSERT dbo.Shipments (MerchantId, Mode, ReferenceNo, TrackingToken, OriginLocationId, DestinationLocationId, CarrierId, TransportUnitId,
            Shipper, Consignee, CargoDescription, Pieces, WeightKg, FreeDays, CurrentMilestoneSeq, Status, CreatedAt)
        VALUES (@m, 'rail', N'BT-5521', LOWER(CONVERT(VARCHAR(64), CRYPT_GEN_RANDOM(32), 2)),
            (SELECT Id FROM @loc WHERE Code = N'TRMRS'), (SELECT Id FROM @loc WHERE Code = N'AZBAK'),
            (SELECT CarrierId FROM dbo.Carriers WHERE Code = N'OKD'), (SELECT TransportUnitId FROM dbo.TransportUnits WHERE Ref = N'BT-5521'),
            N'Moda Kitabevi A.Ş.', N'Bakü Kitap Dağıtım', N'Kitap, kağıt ve kırtasiye', 4, 96000, 2, 2, N'Booked', DATEADD(DAY, -1, @now));
        SET @s = SCOPE_IDENTITY();
        INSERT dbo.ShipmentLegs (ShipmentId, Seq, FromLocationId, ToLocationId, TransportUnitId, PlannedDeparture, PlannedArrival)
        VALUES (@s, 1, (SELECT Id FROM @loc WHERE Code = N'TRMRS'), (SELECT Id FROM @loc WHERE Code = N'GEAHK'),
                   (SELECT TransportUnitId FROM dbo.TransportUnits WHERE Ref = N'BT-5521'), DATEADD(HOUR, 4, @now), DATEADD(DAY, 3, @now)),
               (@s, 2, (SELECT Id FROM @loc WHERE Code = N'GEAHK'), (SELECT Id FROM @loc WHERE Code = N'AZBAK'),
                   (SELECT TransportUnitId FROM dbo.TransportUnits WHERE Ref = N'BT-5521'), DATEADD(DAY, 3, @now), DATEADD(DAY, 5, @now));
        INSERT dbo.ShipmentEquipment (ShipmentId, Kind, Number, WeightKg)
        VALUES (@s, N'Wagon', N'33 80 4572 118-4', 24000), (@s, N'Wagon', N'33 80 4572 119-2', 24000),
               (@s, N'Wagon', N'33 80 4572 120-0', 24000), (@s, N'Platform', N'31 80 3350 004-7', 24000);
        INSERT dbo.ShipmentDocuments (ShipmentId, Kind, Number, ShipmentEquipmentId, IssuedAt)
        SELECT @s, N'CIM', N'CIM 0412-0' + CAST(ROW_NUMBER() OVER (ORDER BY e.ShipmentEquipmentId) AS NVARCHAR(2)), e.ShipmentEquipmentId, DATEADD(DAY, -1, @now)
        FROM dbo.ShipmentEquipment e WHERE e.ShipmentId = @s;
        INSERT dbo.ShipmentMilestones (ShipmentId, MilestoneTemplateId, Status, PlannedAt, ActualAt, Source)
        SELECT @s, t.MilestoneTemplateId, CASE WHEN t.Seq <= 2 THEN N'Actual' ELSE N'Planned' END, DATEADD(HOUR, (t.Seq - 2) * 12, @now),
               CASE WHEN t.Seq <= 2 THEN DATEADD(HOUR, (t.Seq - 3) * 8, @now) END, CASE WHEN t.Seq <= 2 THEN N'Manual' END
        FROM dbo.MilestoneTemplates t WHERE t.Mode = 'rail';
    END
END
GO

SELECT (SELECT COUNT(*) FROM sys.tables WHERE schema_id = SCHEMA_ID(N'dbo')) AS DboTables,
       (SELECT COUNT(*) FROM dbo.MilestoneTemplates) AS Templates, (SELECT COUNT(*) FROM dbo.Locations) AS Locations,
       (SELECT COUNT(*) FROM dbo.Shipments) AS Shipments, (SELECT COUNT(*) FROM dbo.ShipmentMilestones) AS Milestones;
PRINT 'scripts_v5_freight.sql tamam.';
