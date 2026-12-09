/* =====================================================================
   KuryeOps v2: dış API, durum makinesi, takip linki, webhook
   scripts.sql'den SONRA çalıştırılır. Tekrar çalıştırılabilir (IF NOT EXISTS).
   Çalıştırma: sqlcmd -S "(localdb)\MSSQLLocalDB" -d KuryeOpsDb -I -f 65001 -i scripts_v2_api.sql
   Yeni tablolar: ApiKeys, WebhookEndpoints, WebhookDeliveries, OrderStatusTransitions (toplam 47)
   ===================================================================== */
Set NoCount On;
Set Quoted_Identifier On;
Set Ansi_Nulls On;
Go

/* ---------- Sipariş durumları: yeni aşamalar ve Türkçe adlar ---------- */
Merge OrderStatuses As t
Using (Values
	('Created',   N'Alındı',               1, 0),
	('Preparing', N'Depoda hazırlanıyor',  2, 0),
	('Packed',    N'Paketlendi',           3, 0),
	('Assigned',  N'Kuryeye atandı',       4, 0),
	('PickedUp',  N'Kurye teslim aldı',    5, 0),
	('OnTheWay',  N'Yolda',                6, 0),
	('Delivered', N'Teslim edildi',        7, 1),
	('Failed',    N'Teslim edilemedi',     8, 0),  -- artık son durum değil: Failed → Returned
	('Cancelled', N'İptal',                9, 1),
	('Returned',  N'İade',                10, 1)
) As s(Code, StatusName, SortOrder, IsFinal)
On t.Code = s.Code
When Matched Then Update Set StatusName = s.StatusName, SortOrder = s.SortOrder, IsFinal = s.IsFinal
When Not Matched Then Insert (Code, StatusName, SortOrder, IsFinal) Values (s.Code, s.StatusName, s.SortOrder, s.IsFinal);
Go

/* ---------- SLA politikası kodu (API'deki serviceLevel ile eşleşir) ---------- */
If Col_Length('dbo.SlaPolicies', 'Code') Is Null
	Alter Table SlaPolicies Add Code Nvarchar(20) Null;
Go
Update SlaPolicies Set Code = 'express'   Where PolicyName = N'Ekspres'  And Code Is Null;
Update SlaPolicies Set Code = 'standard'  Where PolicyName = N'Standart' And Code Is Null;
Update SlaPolicies Set Code = 'scheduled' Where PolicyName = N'Planlı'   And Code Is Null;
If Not Exists (Select 1 From sys.indexes Where name = 'UX_SlaPolicies_Code')
	Create Unique Index UX_SlaPolicies_Code On SlaPolicies(Code) Where Code Is Not Null;
Go

/* ---------- Mağazanın sektör profili (geçiş kuralları buna göre seçilir) ---------- */
If Col_Length('dbo.Merchants', 'SectorProfileId') Is Null
Begin
	Alter Table Merchants Add SectorProfileId Int Null
		Constraint FK_Merchants_SectorProfiles Foreign Key References SectorProfiles(SectorProfileId);
End
Go

/* ---------- Müşteri: API'den gelen müşterinin e-postası olmayabilir ---------- */
If Exists (Select 1 From sys.key_constraints Where name = 'UQ_Customers_Email')
	Alter Table Customers Drop Constraint UQ_Customers_Email;
Go
If Exists (Select 1 From sys.columns Where object_id = Object_Id('dbo.Customers') And name = 'Email' And is_nullable = 0)
	Alter Table Customers Alter Column Email Nvarchar(150) Null;
Go
If Not Exists (Select 1 From sys.indexes Where name = 'UX_Customers_Email')
	Create Unique Index UX_Customers_Email On Customers(Email) Where Email Is Not Null;
If Not Exists (Select 1 From sys.indexes Where name = 'IX_Customers_Phone')
	Create Index IX_Customers_Phone On Customers(Phone);
Go

/* ---------- Teslimat: sipariş alındığı anda (kurye yokken) açılabilsin ---------- */
If Exists (Select 1 From sys.columns Where object_id = Object_Id('dbo.Deliveries') And name = 'CourierId' And is_nullable = 0)
Begin
	Drop Index IX_Deliveries_CourierId On Deliveries;
	Alter Table Deliveries Alter Column CourierId Int Null;
	Create Index IX_Deliveries_CourierId On Deliveries(CourierId);
End
Go
If Exists (Select 1 From sys.default_constraints Where name = 'DF_Deliveries_AssignedAt')
	Alter Table Deliveries Drop Constraint DF_Deliveries_AssignedAt;
If Exists (Select 1 From sys.check_constraints Where name = 'CK_Deliveries_Times')
	Alter Table Deliveries Drop Constraint CK_Deliveries_Times;
Go
If Exists (Select 1 From sys.columns Where object_id = Object_Id('dbo.Deliveries') And name = 'AssignedAt' And is_nullable = 0)
	Alter Table Deliveries Alter Column AssignedAt Datetime2(0) Null;
Go
Alter Table Deliveries Add Constraint CK_Deliveries_Times Check(
	(PickedUpAt Is Null Or AssignedAt Is Null Or PickedUpAt >= AssignedAt) And
	(DeliveredAt Is Null Or AssignedAt Is Null Or DeliveredAt >= AssignedAt));
Go
If Exists (Select 1 From sys.check_constraints Where name = 'CK_Deliveries_Status')
	Alter Table Deliveries Drop Constraint CK_Deliveries_Status;
If Exists (Select 1 From sys.default_constraints Where name = 'DF_Deliveries_Status')
	Alter Table Deliveries Drop Constraint DF_Deliveries_Status;
Go
Alter Table Deliveries Add Constraint DF_Deliveries_Status Default('Created') For Status;
Alter Table Deliveries Add Constraint CK_Deliveries_Status Check(Status In
	('Created','Preparing','Packed','Assigned','PickedUp','OnTheWay','Delivered','Failed','Cancelled','Returned'));
/* Atanmış (ve sonrası) aşamada kurye zorunlu */
If Not Exists (Select 1 From sys.check_constraints Where name = 'CK_Deliveries_Courier')
	Alter Table Deliveries Add Constraint CK_Deliveries_Courier Check(
		CourierId Is Not Null Or Status In ('Created','Preparing','Packed','Cancelled'));
Go

/* ---------- Bildirim: müşteri hesabı yok; kanal ve alıcı tutulur ---------- */
If Exists (Select 1 From sys.columns Where object_id = Object_Id('dbo.Notifications') And name = 'UserId' And is_nullable = 0)
Begin
	Drop Index IX_Notifications_UserId On Notifications;
	Alter Table Notifications Alter Column UserId Nvarchar(450) Null;
	Create Index IX_Notifications_UserId On Notifications(UserId);
End
Go
If Col_Length('dbo.Notifications', 'Channel') Is Null
Begin
	Alter Table Notifications Add
		Channel Nvarchar(10) Not Null Constraint DF_Notifications_Channel Default('InApp'),
		Recipient Nvarchar(150) Null,
		DeliveryStatus Nvarchar(20) Not Null Constraint DF_Notifications_DeliveryStatus Default(N'Simüle');
End
Go
If Not Exists (Select 1 From sys.check_constraints Where name = 'CK_Notifications_Channel')
	Alter Table Notifications Add Constraint CK_Notifications_Channel Check(Channel In ('InApp','Email','Sms'));
If Not Exists (Select 1 From sys.indexes Where name = 'IX_Notifications_CreatedAt')
	Create Index IX_Notifications_CreatedAt On Notifications(CreatedAt);
Go

/* ---------- Siparişler: takip token'ı, dış referans, idempotency, eşzamanlılık ---------- */
If Col_Length('dbo.Orders', 'TrackingToken') Is Null
	Alter Table Orders Add TrackingToken Varchar(64) Null;
If Col_Length('dbo.Orders', 'ExternalRef') Is Null
	Alter Table Orders Add ExternalRef Nvarchar(100) Null;
If Col_Length('dbo.Orders', 'IdempotencyKey') Is Null
	Alter Table Orders Add IdempotencyKey Nvarchar(100) Null;
If Col_Length('dbo.Orders', 'RowVersion') Is Null
	Alter Table Orders Add RowVersion Rowversion Not Null;
Go
/* Mevcut siparişlere 32 bayt (64 hex karakter) rastgele token */
Update Orders Set TrackingToken = Lower(Convert(Varchar(64), Crypt_Gen_Random(32), 2)) Where TrackingToken Is Null;
Go
If Exists (Select 1 From sys.columns Where object_id = Object_Id('dbo.Orders') And name = 'TrackingToken' And is_nullable = 1)
	Alter Table Orders Alter Column TrackingToken Varchar(64) Not Null;
Go
If Not Exists (Select 1 From sys.indexes Where name = 'UX_Orders_TrackingToken')
	Create Unique Index UX_Orders_TrackingToken On Orders(TrackingToken);
If Not Exists (Select 1 From sys.check_constraints Where name = 'CK_Orders_TrackingToken')
	Alter Table Orders Add Constraint CK_Orders_TrackingToken Check(Len(TrackingToken) >= 24);
If Not Exists (Select 1 From sys.indexes Where name = 'UX_Orders_Merchant_Idempotency')
	Create Unique Index UX_Orders_Merchant_Idempotency On Orders(MerchantId, IdempotencyKey) Where IdempotencyKey Is Not Null;
If Not Exists (Select 1 From sys.indexes Where name = 'IX_Orders_Merchant_ExternalRef')
	Create Index IX_Orders_Merchant_ExternalRef On Orders(MerchantId, ExternalRef);
Go

/* ---------- API anahtarları (yalnızca SHA-256 özeti saklanır) ---------- */
If Object_Id('dbo.ApiKeys') Is Null
Create Table ApiKeys
(
	ApiKeyId Int Identity Not Null Constraint PK_ApiKeys Primary Key,
	MerchantId Int Not Null,
	Name Nvarchar(100) Not Null,
	KeyPrefix Varchar(12) Not Null,
	KeyHash Char(64) Not Null,
	IsActive Bit Not Null Constraint DF_ApiKeys_IsActive Default(1),
	CreatedAt Datetime2(0) Not Null Constraint DF_ApiKeys_CreatedAt Default(SysDateTime()),
	LastUsedAt Datetime2(0) Null,
	Constraint FK_ApiKeys_Merchants Foreign Key(MerchantId) References Merchants(MerchantId),
	Constraint UQ_ApiKeys_KeyHash Unique(KeyHash)
);
Go
If Not Exists (Select 1 From sys.indexes Where name = 'IX_ApiKeys_KeyPrefix')
	Create Index IX_ApiKeys_KeyPrefix On ApiKeys(KeyPrefix);
If Not Exists (Select 1 From sys.indexes Where name = 'IX_ApiKeys_MerchantId')
	Create Index IX_ApiKeys_MerchantId On ApiKeys(MerchantId);
Go

/* ---------- Webhook adresleri ve gönderim kuyruğu ---------- */
If Object_Id('dbo.WebhookEndpoints') Is Null
Create Table WebhookEndpoints
(
	WebhookEndpointId Int Identity Not Null Constraint PK_WebhookEndpoints Primary Key,
	MerchantId Int Not Null,
	Url Nvarchar(500) Not Null,
	Secret Nvarchar(100) Not Null,
	IsActive Bit Not Null Constraint DF_WebhookEndpoints_IsActive Default(1),
	CreatedAt Datetime2(0) Not Null Constraint DF_WebhookEndpoints_CreatedAt Default(SysDateTime()),
	Constraint FK_WebhookEndpoints_Merchants Foreign Key(MerchantId) References Merchants(MerchantId),
	Constraint CK_WebhookEndpoints_Url Check(Url Like 'http://%' Or Url Like 'https://%')
);
Go
If Not Exists (Select 1 From sys.indexes Where name = 'IX_WebhookEndpoints_MerchantId')
	Create Index IX_WebhookEndpoints_MerchantId On WebhookEndpoints(MerchantId);
Go
If Object_Id('dbo.WebhookDeliveries') Is Null
Create Table WebhookDeliveries
(
	WebhookDeliveryId Bigint Identity Not Null Constraint PK_WebhookDeliveries Primary Key,
	WebhookEndpointId Int Not Null,
	OrderId Int Not Null,
	EventType Nvarchar(50) Not Null,
	Payload Nvarchar(Max) Not Null,
	Success Bit Not Null Constraint DF_WebhookDeliveries_Success Default(0),
	Attempts Int Not Null Constraint DF_WebhookDeliveries_Attempts Default(0),
	NextAttemptAt Datetime2(0) Null,
	LastStatusCode Int Null,
	LastError Nvarchar(300) Null,
	CreatedAt Datetime2(0) Not Null Constraint DF_WebhookDeliveries_CreatedAt Default(SysDateTime()),
	Constraint FK_WebhookDeliveries_Endpoints Foreign Key(WebhookEndpointId) References WebhookEndpoints(WebhookEndpointId),
	Constraint FK_WebhookDeliveries_Orders Foreign Key(OrderId) References Orders(OrderId),
	Constraint CK_WebhookDeliveries_Attempts Check(Attempts >= 0)
);
Go
If Not Exists (Select 1 From sys.indexes Where name = 'IX_WebhookDeliveries_Pending')
	Create Index IX_WebhookDeliveries_Pending On WebhookDeliveries(Success, NextAttemptAt);
If Not Exists (Select 1 From sys.indexes Where name = 'IX_WebhookDeliveries_OrderId')
	Create Index IX_WebhookDeliveries_OrderId On WebhookDeliveries(OrderId);
Go

/* ---------- Durum geçiş kuralları (sektör profili + rol) ---------- */
If Object_Id('dbo.OrderStatusTransitions') Is Null
Create Table OrderStatusTransitions
(
	OrderStatusTransitionId Int Identity Not Null Constraint PK_OrderStatusTransitions Primary Key,
	SectorProfileId Int Not Null,
	FromStatusId Int Not Null,
	ToStatusId Int Not Null,
	AllowedRole Nvarchar(30) Not Null,
	Constraint FK_OrderStatusTransitions_SectorProfiles Foreign Key(SectorProfileId) References SectorProfiles(SectorProfileId),
	Constraint FK_OrderStatusTransitions_From Foreign Key(FromStatusId) References OrderStatuses(OrderStatusId),
	Constraint FK_OrderStatusTransitions_To Foreign Key(ToStatusId) References OrderStatuses(OrderStatusId),
	Constraint UQ_OrderStatusTransitions Unique(SectorProfileId, FromStatusId, ToStatusId, AllowedRole),
	Constraint CK_OrderStatusTransitions_Different Check(FromStatusId <> ToStatusId),
	Constraint CK_OrderStatusTransitions_Role Check(AllowedRole In ('Admin','Dispatcher','MerchantStaff','Courier','System'))
);
Go

/* Geçiş seed'i: her sektör profili için aynı şablon (gemi/tır sonra kendi şablonunu alabilir) */
With Rules(FromCode, ToCode, RoleName) As
(
	Select * From (Values
		('Created','Preparing','MerchantStaff'), ('Created','Preparing','Dispatcher'), ('Created','Preparing','Admin'),
		('Preparing','Packed','MerchantStaff'), ('Preparing','Packed','Dispatcher'), ('Preparing','Packed','Admin'),
		('Packed','Assigned','System'), ('Packed','Assigned','Dispatcher'), ('Packed','Assigned','Admin'),
		('Assigned','PickedUp','Courier'), ('Assigned','PickedUp','Dispatcher'), ('Assigned','PickedUp','Admin'),
		('PickedUp','OnTheWay','Courier'), ('PickedUp','OnTheWay','Dispatcher'), ('PickedUp','OnTheWay','Admin'),
		('OnTheWay','Delivered','Courier'), ('OnTheWay','Delivered','Dispatcher'), ('OnTheWay','Delivered','Admin'),
		('OnTheWay','Failed','Courier'), ('OnTheWay','Failed','Dispatcher'), ('OnTheWay','Failed','Admin'),
		('Failed','Returned','Dispatcher'), ('Failed','Returned','Admin'),
		('Created','Cancelled','MerchantStaff'), ('Created','Cancelled','Dispatcher'), ('Created','Cancelled','Admin'),
		('Preparing','Cancelled','MerchantStaff'), ('Preparing','Cancelled','Dispatcher'), ('Preparing','Cancelled','Admin'),
		('Packed','Cancelled','MerchantStaff'), ('Packed','Cancelled','Dispatcher'), ('Packed','Cancelled','Admin')
	) v(FromCode, ToCode, RoleName)
)
Insert Into OrderStatusTransitions (SectorProfileId, FromStatusId, ToStatusId, AllowedRole)
Select sp.SectorProfileId, f.OrderStatusId, t.OrderStatusId, r.RoleName
From Rules r
Join OrderStatuses f On f.Code = r.FromCode
Join OrderStatuses t On t.Code = r.ToCode
Cross Join SectorProfiles sp
Where Not Exists (Select 1 From OrderStatusTransitions x
	Where x.SectorProfileId = sp.SectorProfileId And x.FromStatusId = f.OrderStatusId
	  And x.ToStatusId = t.OrderStatusId And x.AllowedRole = r.RoleName);
Go

/* Mevcut mağazalar varsayılan profilde */
Update m Set SectorProfileId = sp.SectorProfileId
From Merchants m Cross Join (Select SectorProfileId From SectorProfiles Where Code = 'courier') sp
Where m.SectorProfileId Is Null;
Go

Print N'scripts_v2_api.sql tamamlandı.';
Go
