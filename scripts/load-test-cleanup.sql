-- Yük testi siparişlerini ve yalnızca onlara bağlı satırları siler (scripts/load-test.ps1 ile aynı önek).
-- Kullanım: sqlcmd -S "(localdb)\MSSQLLocalDB" -d KuryeOpsDb -I -f 65001 -v Prefix="LOAD-20261210012345" -i scripts/load-test-cleanup.sql
-- Başka siparişe dokunmaz: yalnızca ExternalRef'i "<Prefix>-" ile başlayanlar. Test müşterisi ("Yük Testi", 0599 000 00 00)
-- başka siparişi kalmadıysa silinir. Aylık kullanım sayacı (UsageCounters) silinen sipariş kadar geri alınır.
SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @prefix nvarchar(60) = N'$(Prefix)';
IF LEN(@prefix) < 6 OR LEFT(@prefix, 5) <> N'LOAD-'
BEGIN
    RAISERROR(N'Önek "LOAD-" ile başlamalı (yanlışlıkla başka sipariş silinmesin).', 16, 1);
    RETURN;
END;

BEGIN TRAN;

DECLARE @orders TABLE (OrderId int PRIMARY KEY, MerchantId int NULL, CreatedAt datetime2 NOT NULL);
INSERT @orders SELECT OrderId, MerchantId, CreatedAt FROM dbo.Orders WHERE ExternalRef LIKE @prefix + N'-%';
DECLARE @deliveries TABLE (DeliveryId int PRIMARY KEY);
INSERT @deliveries SELECT DeliveryId FROM dbo.Deliveries WHERE OrderId IN (SELECT OrderId FROM @orders);

DELETE FROM dbo.WebhookDeliveries WHERE OrderId IN (SELECT OrderId FROM @orders);
DELETE FROM dbo.Notifications     WHERE OrderId IN (SELECT OrderId FROM @orders);
DELETE FROM dbo.Incidents         WHERE OrderId IN (SELECT OrderId FROM @orders);
DELETE FROM dbo.RouteStops        WHERE DeliveryId IN (SELECT DeliveryId FROM @deliveries);
DELETE FROM dbo.Ratings           WHERE DeliveryId IN (SELECT DeliveryId FROM @deliveries);
DELETE FROM dbo.DeliveryEvents    WHERE DeliveryId IN (SELECT DeliveryId FROM @deliveries);
DELETE FROM dbo.Deliveries        WHERE DeliveryId IN (SELECT DeliveryId FROM @deliveries);
DELETE FROM dbo.OrderItems        WHERE OrderId IN (SELECT OrderId FROM @orders);
DELETE FROM dbo.Payments          WHERE OrderId IN (SELECT OrderId FROM @orders);
DELETE FROM dbo.Invoices          WHERE OrderId IN (SELECT OrderId FROM @orders);
DELETE FROM dbo.ReturnRequests    WHERE OrderId IN (SELECT OrderId FROM @orders);
DELETE FROM dbo.Orders            WHERE OrderId IN (SELECT OrderId FROM @orders);

-- Kullanım sayacı: silinen sipariş sayısı kadar (sipariş + API çağrısı), sıfırın altına inmeden.
UPDATE u SET
    u.OrderCount = CASE WHEN u.OrderCount > x.n THEN u.OrderCount - x.n ELSE 0 END,
    u.ApiCalls   = CASE WHEN u.ApiCalls   > x.n THEN u.ApiCalls   - x.n ELSE 0 END
FROM dbo.UsageCounters u
JOIN (SELECT MerchantId, DATEFROMPARTS(YEAR(CreatedAt), MONTH(CreatedAt), 1) AS PeriodStart, COUNT(*) AS n
      FROM @orders WHERE MerchantId IS NOT NULL GROUP BY MerchantId, DATEFROMPARTS(YEAR(CreatedAt), MONTH(CreatedAt), 1)) x
  ON x.MerchantId = u.MerchantId AND x.PeriodStart = u.PeriodStart;

-- Test müşterisi: başka siparişi kalmadıysa adresleriyle birlikte.
DECLARE @customers TABLE (CustomerId int PRIMARY KEY);
INSERT @customers SELECT CustomerId FROM dbo.Customers c
WHERE c.UserId IS NULL AND c.FullName = N'Yük Testi' AND REPLACE(c.Phone, ' ', '') = N'05990000000'
  AND NOT EXISTS (SELECT 1 FROM dbo.Orders o WHERE o.CustomerId = c.CustomerId);
DELETE FROM dbo.CustomerAddresses WHERE CustomerId IN (SELECT CustomerId FROM @customers);
DELETE FROM dbo.Customers         WHERE CustomerId IN (SELECT CustomerId FROM @customers);

COMMIT;
SELECT (SELECT COUNT(*) FROM @orders) AS SilinenSiparis, (SELECT COUNT(*) FROM @customers) AS SilinenMusteri;
