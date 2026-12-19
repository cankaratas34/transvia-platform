/* =====================================================================
   Transvia v9 (TUR3 madde 11): firmanın kendi eklediği taşıt.
   scripts_v8_alici_telefon.sql'den SONRA çalıştırılır. Tekrar çalıştırılabilir (IF ... IS NULL).
   YALNIZCA EKLEYİCİ: TransportUnits'e iki NULL sütun ve bir yabancı anahtar. Veri değiştirmez, silmez.
     MerchantId NULL = ortak taşıt (herkes görür); dolu = yalnızca o firmanın listesinde görünür.
     IsHired = kiralık / dış taşıyıcı işareti (NULL = belirtilmemiş, eski satırlar).
   Çalıştırmadan önce yedek: sqlcmd -S "(localdb)\MSSQLLocalDB" -Q "BACKUP DATABASE KuryeOpsDb TO DISK='...\backups\pre-v9.bak' WITH INIT, COPY_ONLY"
   Çalıştırma: sqlcmd -S "(localdb)\MSSQLLocalDB" -d KuryeOpsDb -I -f 65001 -i scripts_v9_tur3.sql
   ===================================================================== */
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

IF COL_LENGTH(N'dbo.TransportUnits', N'MerchantId') IS NULL
ALTER TABLE dbo.TransportUnits ADD MerchantId INT NULL CONSTRAINT FK_TransportUnits_Merchants REFERENCES dbo.Merchants(MerchantId);
GO

IF COL_LENGTH(N'dbo.TransportUnits', N'IsHired') IS NULL
ALTER TABLE dbo.TransportUnits ADD IsHired BIT NULL;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_TransportUnits_MerchantId' AND object_id = OBJECT_ID(N'dbo.TransportUnits'))
CREATE INDEX IX_TransportUnits_MerchantId ON dbo.TransportUnits (MerchantId);
GO

PRINT N'scripts_v9_tur3.sql tamam.';
GO
