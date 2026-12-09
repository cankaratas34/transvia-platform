/* KuryeOps v4: mağaza self-servis "Test olayı gönder" (order.test).
   Test olayının siparişi yoktur: WebhookDeliveries.OrderId boş olabilir.
   Tekrar çalıştırılabilir. DROP TABLE / veri silme yok; yalnızca indeks düşer ve yeniden kurulur.
   Çalıştırma: sqlcmd -S "(localdb)\MSSQLLocalDB" -d KuryeOpsDb -I -f 65001 -i scripts_v4_webhooks.sql */
SET NOCOUNT ON;

IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.WebhookDeliveries') AND name = N'OrderId' AND is_nullable = 0)
BEGIN
    IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_WebhookDeliveries_OrderId' AND object_id = OBJECT_ID(N'dbo.WebhookDeliveries'))
        DROP INDEX IX_WebhookDeliveries_OrderId ON dbo.WebhookDeliveries;
    ALTER TABLE dbo.WebhookDeliveries ALTER COLUMN OrderId INT NULL;
END
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_WebhookDeliveries_OrderId' AND object_id = OBJECT_ID(N'dbo.WebhookDeliveries'))
    CREATE INDEX IX_WebhookDeliveries_OrderId ON dbo.WebhookDeliveries(OrderId);

/* Mağaza ekranı teslimat geçmişini uç nokta + tarih sırasıyla okur. */
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_WebhookDeliveries_Endpoint_Created' AND object_id = OBJECT_ID(N'dbo.WebhookDeliveries'))
    CREATE INDEX IX_WebhookDeliveries_Endpoint_Created ON dbo.WebhookDeliveries(WebhookEndpointId, CreatedAt DESC);

PRINT 'scripts_v4_webhooks.sql tamam.';
