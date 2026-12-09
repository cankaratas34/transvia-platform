/* KuryeOps v3: paketler, abonelik, ek paket, kullanım sayaçları, aylık mağaza faturası.
   Tekrar çalıştırılabilir; DROP / veri silme yok. Fiyatlar demo değeridir (gerçek fiyat değil). */
SET NOCOUNT ON;
SET XACT_ABORT ON;
BEGIN TRAN;

IF OBJECT_ID(N'dbo.Plans') IS NULL
CREATE TABLE dbo.Plans (
    PlanId              INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Plans PRIMARY KEY,
    Code                NVARCHAR(20)  NOT NULL CONSTRAINT UQ_Plans_Code UNIQUE,
    PlanName            NVARCHAR(60)  NOT NULL,
    MonthlyPriceUsd     DECIMAL(10,2) NOT NULL CONSTRAINT CK_Plans_Price CHECK (MonthlyPriceUsd >= 0),
    MonthlyOrderQuota   INT           NOT NULL CONSTRAINT CK_Plans_Quota CHECK (MonthlyOrderQuota > 0),
    RequestsPerMinute   INT           NOT NULL CONSTRAINT CK_Plans_Rpm CHECK (RequestsPerMinute > 0),
    OverageUsdPerOrder  DECIMAL(10,4) NOT NULL CONSTRAINT CK_Plans_Overage CHECK (OverageUsdPerOrder >= 0),
    FeaturesJson        NVARCHAR(MAX) NOT NULL CONSTRAINT CK_Plans_FeaturesJson CHECK (ISJSON(FeaturesJson) = 1),
    IsActive            BIT           NOT NULL CONSTRAINT DF_Plans_IsActive DEFAULT (1)
);

IF OBJECT_ID(N'dbo.Subscriptions') IS NULL
CREATE TABLE dbo.Subscriptions (
    SubscriptionId  INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Subscriptions PRIMARY KEY,
    MerchantId      INT          NOT NULL CONSTRAINT FK_Subscriptions_Merchants REFERENCES dbo.Merchants(MerchantId),
    PlanId          INT          NOT NULL CONSTRAINT FK_Subscriptions_Plans REFERENCES dbo.Plans(PlanId),
    StartedAt       DATETIME2(0) NOT NULL CONSTRAINT DF_Subscriptions_StartedAt DEFAULT (SYSDATETIME()),
    Status          NVARCHAR(20) NOT NULL CONSTRAINT CK_Subscriptions_Status CHECK (Status IN (N'Active', N'Cancelled'))
);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_Subscriptions_ActiveMerchant')
    CREATE UNIQUE INDEX UX_Subscriptions_ActiveMerchant ON dbo.Subscriptions(MerchantId) WHERE Status = N'Active';

IF OBJECT_ID(N'dbo.MerchantAddOns') IS NULL
CREATE TABLE dbo.MerchantAddOns (
    MerchantAddOnId INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_MerchantAddOns PRIMARY KEY,
    MerchantId      INT           NOT NULL CONSTRAINT FK_MerchantAddOns_Merchants REFERENCES dbo.Merchants(MerchantId),
    AddOnCode       NVARCHAR(40)  NOT NULL,
    IsEnabled       BIT           NOT NULL CONSTRAINT DF_MerchantAddOns_IsEnabled DEFAULT (0),
    ChangedBy       NVARCHAR(450) NULL,
    ChangedAt       DATETIME2(0)  NOT NULL CONSTRAINT DF_MerchantAddOns_ChangedAt DEFAULT (SYSDATETIME()),
    CONSTRAINT UQ_MerchantAddOns UNIQUE (MerchantId, AddOnCode)
);

IF OBJECT_ID(N'dbo.UsageCounters') IS NULL
CREATE TABLE dbo.UsageCounters (
    UsageCounterId  INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_UsageCounters PRIMARY KEY,
    MerchantId      INT  NOT NULL CONSTRAINT FK_UsageCounters_Merchants REFERENCES dbo.Merchants(MerchantId),
    PeriodStart     DATE NOT NULL,
    OrderCount      INT  NOT NULL CONSTRAINT DF_UsageCounters_OrderCount DEFAULT (0),
    OverageOrders   INT  NOT NULL CONSTRAINT DF_UsageCounters_Overage DEFAULT (0),
    ApiCalls        INT  NOT NULL CONSTRAINT DF_UsageCounters_ApiCalls DEFAULT (0),
    AiCalls         INT  NOT NULL CONSTRAINT DF_UsageCounters_AiCalls DEFAULT (0),
    CONSTRAINT UQ_UsageCounters_Period UNIQUE (MerchantId, PeriodStart),
    CONSTRAINT CK_UsageCounters_PeriodStart CHECK (DAY(PeriodStart) = 1)
);

/* Aylık mağaza (abonelik) faturası: siparişe bağlı değil. OrderId boş olabilir; dönem başına tek fatura. */
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.Invoices') AND name = N'OrderId' AND is_nullable = 0)
BEGIN
    DROP INDEX IX_Invoices_OrderId ON dbo.Invoices;   -- yalnızca indeks; veri silinmez, aşağıda yeniden kurulur
    ALTER TABLE dbo.Invoices ALTER COLUMN OrderId INT NULL;
    CREATE INDEX IX_Invoices_OrderId ON dbo.Invoices(OrderId);
END
IF COL_LENGTH(N'dbo.Invoices', N'MerchantId') IS NULL
    ALTER TABLE dbo.Invoices ADD MerchantId INT NULL CONSTRAINT FK_Invoices_Merchants REFERENCES dbo.Merchants(MerchantId);
IF COL_LENGTH(N'dbo.Invoices', N'PeriodStart') IS NULL
    ALTER TABLE dbo.Invoices ADD PeriodStart DATE NULL;
IF COL_LENGTH(N'dbo.Invoices', N'Currency') IS NULL
    ALTER TABLE dbo.Invoices ADD Currency NVARCHAR(3) NOT NULL CONSTRAINT DF_Invoices_Currency DEFAULT (N'TRY');
COMMIT;
GO

SET NOCOUNT ON;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_Invoices_MerchantPeriod')
    CREATE UNIQUE INDEX UX_Invoices_MerchantPeriod ON dbo.Invoices(MerchantId, PeriodStart) WHERE MerchantId IS NOT NULL AND PeriodStart IS NOT NULL;
IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_Invoices_Target')
    ALTER TABLE dbo.Invoices ADD CONSTRAINT CK_Invoices_Target CHECK (OrderId IS NOT NULL OR (MerchantId IS NOT NULL AND PeriodStart IS NOT NULL));

/* Seed: üç paket (demo fiyatları). */
IF NOT EXISTS (SELECT 1 FROM dbo.Plans WHERE Code = N'starter')
    INSERT dbo.Plans (Code, PlanName, MonthlyPriceUsd, MonthlyOrderQuota, RequestsPerMinute, OverageUsdPerOrder, FeaturesJson)
    VALUES (N'starter', N'Starter', 49, 1000, 30, 0.05, N'{"webhooks":false,"reports":false,"sla":false,"priority_assignment":false}');
IF NOT EXISTS (SELECT 1 FROM dbo.Plans WHERE Code = N'growth')
    INSERT dbo.Plans (Code, PlanName, MonthlyPriceUsd, MonthlyOrderQuota, RequestsPerMinute, OverageUsdPerOrder, FeaturesJson)
    VALUES (N'growth', N'Growth', 199, 10000, 120, 0.05, N'{"webhooks":true,"reports":true,"sla":true,"priority_assignment":false}');
IF NOT EXISTS (SELECT 1 FROM dbo.Plans WHERE Code = N'scale')
    INSERT dbo.Plans (Code, PlanName, MonthlyPriceUsd, MonthlyOrderQuota, RequestsPerMinute, OverageUsdPerOrder, FeaturesJson)
    VALUES (N'scale', N'Scale', 599, 50000, 600, 0.05, N'{"webhooks":true,"reports":true,"sla":true,"priority_assignment":true}');

/* Aboneliği olmayan her mağazaya Growth; yapay zeka ek paketi kapalı. */
INSERT dbo.Subscriptions (MerchantId, PlanId, StartedAt, Status)
SELECT m.MerchantId, p.PlanId, SYSDATETIME(), N'Active'
FROM dbo.Merchants m CROSS JOIN dbo.Plans p
WHERE p.Code = N'growth' AND NOT EXISTS (SELECT 1 FROM dbo.Subscriptions s WHERE s.MerchantId = m.MerchantId AND s.Status = N'Active');

INSERT dbo.MerchantAddOns (MerchantId, AddOnCode, IsEnabled, ChangedBy, ChangedAt)
SELECT m.MerchantId, N'AI_ASSISTANT', 0, N'System', SYSDATETIME()
FROM dbo.Merchants m
WHERE NOT EXISTS (SELECT 1 FROM dbo.MerchantAddOns a WHERE a.MerchantId = m.MerchantId AND a.AddOnCode = N'AI_ASSISTANT');

SELECT (SELECT COUNT(*) FROM dbo.Plans) AS Plans, (SELECT COUNT(*) FROM dbo.Subscriptions) AS Subscriptions,
       (SELECT COUNT(*) FROM dbo.MerchantAddOns) AS AddOns, (SELECT COUNT(*) FROM dbo.Invoices) AS Invoices;
