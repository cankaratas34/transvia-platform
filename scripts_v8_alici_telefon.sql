/* =====================================================================
   Transvia v8: siparişin alıcı telefonu (bağımsız inceleme, madde 4).
   scripts_v7_toplu.sql'den SONRA çalıştırılır. Tekrar çalıştırılabilir (IF ... IS NULL).
   YALNIZCA EKLEYİCİ: yeni NULL sütun. Veri değiştirmez, silmez; eski siparişlerde boş kalır
   (yeniden planlama doğrulaması o zaman müşteri kartındaki telefona düşer).
   Çalıştırmadan önce yedek: sqlcmd -S "(localdb)\MSSQLLocalDB" -Q "BACKUP DATABASE KuryeOpsDb TO DISK='...\backups\pre-v8.bak' WITH INIT, COPY_ONLY"
   Çalıştırma: sqlcmd -S "(localdb)\MSSQLLocalDB" -d KuryeOpsDb -I -f 65001 -i scripts_v8_alici_telefon.sql
   ===================================================================== */
SET NOCOUNT ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

/* ---------- Siparişte verilen alıcı telefonu (müşteri kartındakinden farklı olabilir) ---------- */
IF COL_LENGTH(N'dbo.Orders', N'RecipientPhone') IS NULL
ALTER TABLE dbo.Orders ADD RecipientPhone NVARCHAR(30) NULL;
GO

PRINT N'scripts_v8_alici_telefon.sql tamam.';
GO
