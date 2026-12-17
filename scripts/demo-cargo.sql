/* Transvia kargo demosu: kargocu1@ → Kadıköy Sahil + Kadıköy İç, kargocu2@ → Üsküdar Merkez; mağaza 1 (Moda Kitabevi) adına 12 örnek kargo.
   scripts_v6_portal_cargo.sql'den ve uygulamanın bir kez açılmasından (demo kullanıcıları) SONRA çalıştırılır. Tekrar çalıştırılabilir:
   örnek kargolar "KG-9000xx" takip numarasıyla bir kez eklenir; başka kayıt değişmez. Siparişlere (KO-...) dokunmaz. */
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;

/* kargocu ↔ bölge */
MERGE dbo.CargoCourierZones AS t
USING (SELECT u.Id AS UserId, x.CourierName, z.DistributionZoneId FROM (VALUES
    (N'kargocu1@kuryeops.local', N'Murat Aydın', N'KDK-1'),
    (N'kargocu1@kuryeops.local', N'Murat Aydın', N'KDK-2'),
    (N'kargocu2@kuryeops.local', N'Elif Şahin',  N'USK-1')
) AS x (Email, CourierName, ZoneCode)
JOIN auth.AspNetUsers u ON u.NormalizedEmail = UPPER(x.Email)
JOIN dbo.DistributionZones z ON z.Code = x.ZoneCode) AS s
ON t.UserId = s.UserId AND t.DistributionZoneId = s.DistributionZoneId
WHEN NOT MATCHED THEN INSERT (UserId, CourierName, DistributionZoneId) VALUES (s.UserId, s.CourierName, s.DistributionZoneId);

IF NOT EXISTS (SELECT 1 FROM dbo.CargoCourierZones)
    PRINT N'Uyarı: kargocu kullanıcıları bulunamadı. Önce SeedDemo:Password ile uygulamayı bir kez açın.';

DECLARE @now DATETIME2(0) = SYSUTCDATETIME();
DECLARE @merchant INT = (SELECT MIN(MerchantId) FROM dbo.Merchants WHERE MerchantId = 1);
IF @merchant IS NULL SET @merchant = (SELECT MIN(MerchantId) FROM dbo.Merchants);

/* 12 örnek kargo: farklı aşamalarda (takip no, alıcı, ilçe, mahalle, adres, kg, desi, durum, kabul şubesi, saat önce) */
DECLARE @rows TABLE (TrackingNo NVARCHAR(20), Recipient NVARCHAR(100), District NVARCHAR(40), Hood NVARCHAR(60), Address NVARCHAR(200),
                     Kg DECIMAL(8,2), Desi DECIMAL(8,2), Status VARCHAR(16), Origin NVARCHAR(12), HoursAgo INT);
INSERT @rows VALUES
 (N'KG-900001', N'Ayşe Yılmaz',   N'Kadıköy', N'Caferağa',  N'Moda Cad. No:12 D:3',        1.2, 2,  'Accepted',       N'IST-KDK', 1),
 (N'KG-900002', N'Mehmet Kara',   N'Kadıköy', N'Osmanağa',  N'Söğütlüçeşme Cad. No:40',    0.8, 1,  'AtBranch',       N'IST-KDK', 3),
 (N'KG-900003', N'Zeynep Arslan', N'Kadıköy', N'Fenerbahçe',N'Fener Kalamış Cad. No:8',    3.5, 6,  'ToTransfer',     N'IST-USK', 6),
 (N'KG-900004', N'Burak Çelik',   N'Kadıköy', N'Koşuyolu',  N'Mahmut Şevket Paşa Sk. 5',   2.0, 3,  'AtTransfer',     N'IST-USK', 9),
 (N'KG-900005', N'Selin Öztürk',  N'Kadıköy', N'Göztepe',   N'Tütüncü Mehmet Efendi 21',   5.0, 9,  'AtDistribution', N'IST-USK', 20),
 (N'KG-900006', N'Emre Doğan',    N'Kadıköy', N'Caferağa',  N'Neşet Ömer Sk. No:2',        0.5, 1,  'AtDistribution', N'IST-USK', 22),
 (N'KG-900007', N'Deniz Aksoy',   N'Kadıköy', N'Osmanağa',  N'Yasa Cad. No:31',            1.7, 2,  'OutForDelivery', N'IST-USK', 26),
 (N'KG-900008', N'Gizem Polat',   N'Kadıköy', N'Fikirtepe', N'Dumlupınar Cad. No:77',      4.2, 7,  'DeliveryFailed', N'IST-USK', 30),
 (N'KG-900009', N'Hakan Yurt',    N'Üsküdar', N'Mimar Sinan', N'Hakimiyeti Milliye Cad. 60', 2.3, 4, 'AtDistribution', N'IST-KDK', 21),
 (N'KG-900010', N'İrem Koç',      N'Üsküdar', N'Altunizade', N'Kısıklı Cad. No:14',        1.1, 2,  'OutForDelivery', N'IST-KDK', 27),
 (N'KG-900011', N'Okan Er',       N'Üsküdar', N'Aziz Mahmut Hüdayi', N'Selman Ağa Sk. 3',   0.9, 1,  'Delivered',      N'IST-KDK', 40),
 (N'KG-900012', N'Ece Tan',       N'Üsküdar', N'Altunizade', N'Ord. Prof. Fahrettin Kerim Gökay 9', 6.0, 11, 'HeldAtBranch', N'IST-KDK', 44);

DECLARE @steps TABLE (Seq INT, Status VARCHAR(16));
INSERT @steps VALUES (1,'Accepted'),(2,'AtBranch'),(3,'ToTransfer'),(4,'AtTransfer'),(5,'AtDistribution'),(6,'OutForDelivery'),(7,'Delivered'),(7,'DeliveryFailed'),(8,'HeldAtBranch');

DECLARE @no NVARCHAR(20), @rec NVARCHAR(100), @d NVARCHAR(40), @h NVARCHAR(60), @a NVARCHAR(200), @kg DECIMAL(8,2), @desi DECIMAL(8,2),
        @st VARCHAR(16), @origin NVARCHAR(12), @ago INT;
DECLARE c CURSOR LOCAL FAST_FORWARD FOR SELECT * FROM @rows r WHERE NOT EXISTS (SELECT 1 FROM dbo.CargoShipments s WHERE s.TrackingNo = r.TrackingNo);
OPEN c;
FETCH NEXT FROM c INTO @no, @rec, @d, @h, @a, @kg, @desi, @st, @origin, @ago;
WHILE @@FETCH_STATUS = 0
BEGIN
    DECLARE @area INT, @zone INT, @lat DECIMAL(9,6), @lon DECIMAL(9,6), @hub INT, @distHub INT, @transfer INT, @courier NVARCHAR(450);
    SELECT @zone = a.DistributionZoneId, @lat = a.CenterLat + (ABS(CHECKSUM(@no)) % 40 - 20) / 10000.0, @lon = a.CenterLon + (ABS(CHECKSUM(@rec)) % 40 - 20) / 10000.0
        FROM dbo.DistributionZoneAreas a WHERE a.District = @d AND a.Neighbourhood = @h;
    SELECT @hub = CargoHubId FROM dbo.CargoHubs WHERE Code = @origin;
    SELECT @distHub = CargoHubId FROM dbo.DistributionZones WHERE DistributionZoneId = @zone;
    SELECT TOP 1 @transfer = CargoHubId FROM dbo.CargoHubs WHERE Kind = N'Transfer' ORDER BY CargoHubId;
    SELECT TOP 1 @courier = UserId FROM dbo.CargoCourierZones WHERE DistributionZoneId = @zone AND IsActive = 1 ORDER BY CargoCourierZoneId;

    DECLARE @created DATETIME2(0) = DATEADD(HOUR, -@ago, @now);
    INSERT dbo.CargoShipments (MerchantId, TrackingNo, TrackingToken, SenderName, SenderPhone, RecipientName, RecipientPhone, District, Neighbourhood,
        AddressLine, Lat, Lon, WeightKg, Desi, Status, OriginHubId, DistributionZoneId, CourierUserId, CreatedAt, UpdatedAt, DeliveredAt)
    VALUES (@merchant, @no, LOWER(CONVERT(VARCHAR(64), CRYPT_GEN_RANDOM(32), 2)), N'Moda Kitabevi', N'+90 216 000 00 00', @rec, N'+90 530 000 00 00',
        @d, @h, @a, @lat, @lon, @kg, @desi, @st, @hub, @zone, @courier, @created, @now, CASE WHEN @st = 'Delivered' THEN DATEADD(HOUR, -1, @now) END);
    DECLARE @id INT = SCOPE_IDENTITY();

    /* durum geçmişi: hedef duruma kadar ana adımlar, sorunlu yolda Teslim edilemedi / Şubede bekliyor */
    DECLARE @target INT = (SELECT MAX(Seq) FROM @steps WHERE Status = @st);
    INSERT dbo.CargoEvents (CargoShipmentId, Status, CargoHubId, Note, ActorRole, CreatedBy, CreatedAt)
    SELECT @id, s.Status,
        CASE s.Status WHEN 'Accepted' THEN @hub WHEN 'AtBranch' THEN @hub WHEN 'AtTransfer' THEN @transfer WHEN 'AtDistribution' THEN @distHub WHEN 'HeldAtBranch' THEN @distHub END,
        CASE s.Status WHEN 'DeliveryFailed' THEN N'Alıcı adreste yok' END,
        CASE WHEN s.Status IN ('OutForDelivery', 'Delivered', 'DeliveryFailed') THEN N'CargoCourier' ELSE N'CargoOperator' END,
        N'demo-cargo', DATEADD(MINUTE, s.Seq * (@ago * 60 / (@target + 1)), @created)
    FROM @steps s
    WHERE s.Seq <= @target
      AND (s.Status NOT IN ('Delivered', 'DeliveryFailed', 'HeldAtBranch') OR s.Status = @st
           OR (@st = 'HeldAtBranch' AND s.Status = 'DeliveryFailed'));

    FETCH NEXT FROM c INTO @no, @rec, @d, @h, @a, @kg, @desi, @st, @origin, @ago;
END
CLOSE c; DEALLOCATE c;

SELECT COUNT(*) AS DemoCargo FROM dbo.CargoShipments WHERE TrackingNo LIKE N'KG-9000%';
