/* =====================================================================
   KuryeOps v3 (yönetim ekranları): scripts.sql ve scripts_v2_api.sql'den SONRA.
   Tekrar çalıştırılabilir; tablo silme / veri silme yok, yalnızca sütun, indeks ve seed ekler.
   Çalıştırma: sqlcmd -S "(localdb)\MSSQLLocalDB" -d KuryeOpsDb -I -f 65001 -i scripts_v3_admin.sql
   ===================================================================== */
Set NoCount On;
Set Quoted_Identifier On;
Set Ansi_Nulls On;
Go

/* ---------- Bölge trafik katsayısı: o saat için TrafficSnapshots yoksa yedek ---------- */
If Col_Length('dbo.Zones', 'TrafficFactor') Is Null
	Alter Table Zones Add TrafficFactor Decimal(4,2) Not Null Constraint DF_Zones_TrafficFactor Default (1.00);
Go
If Not Exists (Select 1 From sys.check_constraints Where name = 'CK_Zones_TrafficFactor')
	Alter Table Zones Add Constraint CK_Zones_TrafficFactor Check (TrafficFactor >= 0.5 And TrafficFactor <= 4);
Go

/* ---------- Kurye belgeleri: yüklenen dosya (wwwroot dışı, rastgele ad) ---------- */
If Col_Length('dbo.CourierDocuments', 'StoredFileName') Is Null
	Alter Table CourierDocuments Add
		StoredFileName Nvarchar(100) Null,
		OriginalFileName Nvarchar(260) Null,
		ContentType Nvarchar(100) Null,
		FileSizeBytes Int Null,
		UploadedAt Datetime2(0) Null;
Go

/* ---------- Olay tipleri: kod (SLA izleme servisi SLA_RISK / SLA_LATE arar) ---------- */
If Col_Length('dbo.IncidentTypes', 'Code') Is Null
	Alter Table IncidentTypes Add Code Nvarchar(30) Null;
Go
If Not Exists (Select 1 From sys.indexes Where name = 'UX_IncidentTypes_Code')
	Create Unique Index UX_IncidentTypes_Code On IncidentTypes(Code) Where Code Is Not Null;
Go
Update IncidentTypes Set Code = 'DELAY'    Where TypeName = N'Gecikme'       And Code Is Null;
Update IncidentTypes Set Code = 'DAMAGED'  Where TypeName = N'Hasarlı paket' And Code Is Null;
Update IncidentTypes Set Code = 'LOST'     Where TypeName = N'Kayıp paket'   And Code Is Null;
Update IncidentTypes Set Code = 'ACCIDENT' Where TypeName = N'Kaza'          And Code Is Null;
If Not Exists (Select 1 From IncidentTypes Where Code = 'SLA_RISK')
	Insert IncidentTypes (TypeName, Code) Values (N'SLA riski', 'SLA_RISK');
If Not Exists (Select 1 From IncidentTypes Where Code = 'SLA_LATE')
	Insert IncidentTypes (TypeName, Code) Values (N'SLA gecikmesi', 'SLA_LATE');
Go

/* ---------- Puan: teslimat başına tek puan (scripts.sql'de UQ_Ratings_Delivery varsa dokunulmaz) ---------- */
If Not Exists (Select 1 From sys.indexes Where object_id = Object_Id('dbo.Ratings') And name In ('UQ_Ratings_Delivery', 'UX_Ratings_DeliveryId'))
	And Not Exists (Select DeliveryId From Ratings Group By DeliveryId Having Count(*) > 1)
	Create Unique Index UX_Ratings_DeliveryId On Ratings(DeliveryId);
Go

/* ---------- İade talebi: sipariş başına tek talep ---------- */
If Not Exists (Select 1 From sys.indexes Where name = 'UX_ReturnRequests_OrderId')
	And Not Exists (Select OrderId From ReturnRequests Group By OrderId Having Count(*) > 1)
	Create Unique Index UX_ReturnRequests_OrderId On ReturnRequests(OrderId);
Go

/* ---------- Bölge trafik katsayısı başlangıç değerleri (yalnızca hâlâ 1.00 olanlar) ---------- */
Update z Set TrafficFactor = Cast(Round(x.AvgFactor, 2) As Decimal(4,2))
From Zones z
Cross Apply (Select Avg(TrafficFactor) As AvgFactor From TrafficSnapshots t Where t.ZoneId = z.ZoneId) x
Where z.TrafficFactor = 1.00 And x.AvgFactor Is Not Null;
Go
Print N'scripts_v3_admin.sql tamam.';
