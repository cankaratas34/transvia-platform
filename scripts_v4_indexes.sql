-- Gece 2 / G9: ölçüme dayalı indeksler (docs/PERFORMANS.md). Tekrar çalıştırılabilir; yalnızca ekler, veri değiştirmez.
-- Çalıştırma: sqlcmd -S "(localdb)\MSSQLLocalDB" -d KuryeOpsDb -I -f 65001 -i scripts_v4_indexes.sql
SET NOCOUNT ON;

-- 1) Sipariş listesi ve raporlar her sipariş için "en son teslimat"ı (OrderId'ye göre, DeliveryId azalan) okur.
--    Eski IX_Deliveries_OrderId yalnızca OrderId: her satırda anahtar araması (key lookup) yapılıyordu.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Deliveries_Order_Latest' AND object_id = OBJECT_ID(N'dbo.Deliveries'))
    CREATE INDEX IX_Deliveries_Order_Latest ON dbo.Deliveries (OrderId, DeliveryId DESC)
        INCLUDE (CourierId, Status, AssignedAt, PickedUpAt, DeliveredAt, FailureReasonId);

-- 2) Panel zaman çizelgesi "bugünkü olaylar"ı CreatedAt ile süzer; DeliveryEvents'te bu kolonda indeks yoktu (tam tarama).
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_DeliveryEvents_CreatedAt' AND object_id = OBJECT_ID(N'dbo.DeliveryEvents'))
    CREATE INDEX IX_DeliveryEvents_CreatedAt ON dbo.DeliveryEvents (CreatedAt) INCLUDE (DeliveryId, NewStatus);

-- 3) Kurye yükü (aktif teslimat sayısı) atamada, panelde ve kurye ekranında sürekli sayılır: CourierId + Status birlikte.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_Deliveries_Courier_Status' AND object_id = OBJECT_ID(N'dbo.Deliveries'))
    CREATE INDEX IX_Deliveries_Courier_Status ON dbo.Deliveries (CourierId, Status);

PRINT N'scripts_v4_indexes.sql tamam.';
