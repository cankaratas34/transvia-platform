using System.Collections;
using System.ComponentModel.DataAnnotations;
using KuryeOps.Web.Api.V1;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Notifications;
using KuryeOps.Web.Services.Webhooks;
using Microsoft.EntityFrameworkCore;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services.Orders;

/// <summary>
/// Mağaza API'sinden gelen siparişi kaydeder: müşteri (telefona göre bulunur ya da açılır, hesabı yoktur),
/// adres ve bölge, SLA'ya göre söz verilen zaman, takip token'ı, teslimat satırı ve "Alındı" olayı.
/// </summary>
public sealed class OrderIntakeService(
    KuryeOpsDbContext db,
    IOrderStateMachine machine,
    INotificationService notifications,
    IWebhookDispatcher webhooks,
    ITrackingLinks links,
    TimeProvider clock,
    ILogger<OrderIntakeService> logger,
    KuryeOps.Web.Services.Realtime.IRealtimePublisher? realtime = null) : IOrderIntakeService
{
    /// <summary>Sipariş numarası = "KO-" + (taban + OrderId); örnek verideki KO-204xx ile çakışmaz.</summary>
    private const int OrderNoBase = 30000;
    private const double RoadDetourFactor = 1.3;

    public async Task<IntakeResult> CreateAsync(int merchantId, CreateOrderRequest req, string? idempotencyKey, CancellationToken ct = default)
    {
        idempotencyKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim();
        if (idempotencyKey is { Length: > 100 })
            throw new OrderValidationException(new Dictionary<string, string[]> { ["Idempotency-Key"] = ["Idempotency-Key en fazla 100 karakter olabilir."] });

        // Aynı anahtarla gelen tekrar: ilk sipariş aynen döner, yeni sipariş açılmaz.
        if (idempotencyKey is not null && await FindByKeyAsync(merchantId, idempotencyKey, ct) is { } existing)
            return existing;

        Validate(req);
        var customerIn = req.Customer!;
        var dropoff = req.Dropoff!;
        // Sütunlar datetime2(0): saniyeye kesilir ki ilk yanıt ile tekrar yanıtı aynı zamanı göstersin.
        var now = TrTime.Now(clock);
        now = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond));
        var point = new GeoPoint((double)dropoff.Lat!.Value, (double)dropoff.Lng!.Value);

        var zoneId = await ResolveZoneAsync(dropoff.ZoneId, point, ct)
            ?? throw Invalid("Dropoff.ZoneId", "Teslimat bölgesi belirlenemedi.");
        var sla = await db.SlaPolicies.FirstOrDefaultAsync(p => p.Code == req.ServiceLevel, ct)
            ?? throw Invalid("ServiceLevel", "Bu servis seviyesi için SLA politikası tanımlı değil.");
        var package = await PackageTypeAsync(req.WeightKg, ct);
        var hub = await NearestHubAsync(point, ct);
        var distanceKm = hub is null ? 0 : GeoPoint.DistanceKm(new GeoPoint((double)hub.Lat, (double)hub.Lng), point) * RoadDetourFactor;
        var fee = await FeeAsync(req.ServiceLevel!, distanceKm, req.WeightKg, ct);
        var (coupon, discount) = await CouponAsync(req.CouponCode, fee, DateOnly.FromDateTime(now), ct);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        try
        {
            var customer = await FindOrCreateCustomerAsync(customerIn, now, ct);
            var address = await FindOrCreateAddressAsync(customer, zoneId, dropoff, ct);

            var order = new Order
            {
                OrderNo = "TMP-" + Guid.NewGuid().ToString("N")[..16],
                Customer = customer,
                MerchantId = merchantId,
                HubId = hub?.HubId,
                DeliveryAddress = address,
                PackageTypeId = package.PackageTypeId,
                SlaPolicyId = sla.SlaPolicyId,
                OrderStatusId = await StatusIdAsync(DeliveryStatuses.Created, ct),
                WeightKg = req.WeightKg,
                DistanceKm = Math.Round((decimal)distanceKm, 2),
                DeliveryFee = fee,
                Coupon = coupon,
                DiscountAmount = discount,
                TotalAmount = fee - discount,
                CreatedAt = now,
                PromisedAt = now.AddMinutes(sla.TargetMinutes),
                ExternalRef = req.ExternalRef?.Trim(),
                // Müşteri e-postayla eşleşince kartındaki telefon eski kalabilir; alıcının bu siparişteki telefonu ayrıca saklanır.
                RecipientPhone = NormalizePhone(customerIn.Phone!),
                IdempotencyKey = idempotencyKey,
                TrackingToken = TrackingTokens.New(),
                RowVersion = []
            };
            db.Orders.Add(order);

            var skus = req.Items!.Where(i => !string.IsNullOrWhiteSpace(i.Sku)).Select(i => i.Sku!.Trim()).ToList();
            var products = await db.Products.Where(p => p.MerchantId == merchantId && skus.Contains(p.Sku))
                .ToDictionaryAsync(p => p.Sku, ct);
            foreach (var item in req.Items!)
            {
                products.TryGetValue(item.Sku?.Trim() ?? "", out var product);
                order.OrderItems.Add(new OrderItem
                {
                    ProductId = product?.ProductId,
                    ItemName = item.Name!.Trim(),
                    Quantity = item.Quantity,
                    UnitPrice = product?.Price ?? 0,
                    WeightKg = product?.WeightKg ?? 0
                });
            }

            // Sipariş alındığı anda teslimat satırı açılır; ilk olay "Alındı".
            var delivery = new Delivery { Order = order, Status = DeliveryStatuses.Created };
            delivery.DeliveryEvents.Add(new DeliveryEvent
            {
                NewStatus = DeliveryStatuses.Created,
                Note = "Mağaza API'si ile alındı",
                CreatedAt = now,
                CreatedBy = "API"
            });
            db.Deliveries.Add(delivery);
            await db.SaveChangesAsync(ct);

            order.OrderNo = "KO-" + (OrderNoBase + order.OrderId);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            logger.LogInformation("Mağaza {MerchantId} siparişi alındı: {OrderNo}", merchantId, order.OrderNo);
            await SideEffectsAsync(order.OrderId, ct);
            if (realtime is not null)
                await realtime.OrderChangedAsync(merchantId, order.OrderNo, DeliveryStatuses.Created, order.TrackingToken, ct);
            return new IntakeResult(order.OrderNo, links.For(order.TrackingToken), DeliveryStatuses.Created, order.PromisedAt!.Value, Duplicate: false);
        }
        catch (DbUpdateException) when (idempotencyKey is not null)
        {
            // Aynı anahtarla eşzamanlı iki istek: benzersiz indeks ikincisini durdurur, ilki döner.
            await tx.RollbackAsync(CancellationToken.None);
            db.ChangeTracker.Clear();
            return await FindByKeyAsync(merchantId, idempotencyKey, ct) ?? throw new InvalidOperationException("Sipariş kaydedilemedi.");
        }
    }

    public async Task<OrderStatusResponse?> GetAsync(int merchantId, string orderNo, CancellationToken ct = default)
    {
        var order = await db.Orders.AsNoTracking()
            .Where(o => o.OrderNo == orderNo && o.MerchantId == merchantId)
            .Select(o => new
            {
                o.OrderId, o.OrderNo, o.ExternalRef, o.OrderStatus.Code, o.OrderStatus.StatusName,
                o.CreatedAt, o.PromisedAt, o.TrackingToken,
                Courier = o.Deliveries.OrderByDescending(d => d.DeliveryId).Select(d => d.Courier!.FullName).FirstOrDefault()
            })
            .FirstOrDefaultAsync(ct);
        if (order is null) return null;

        var events = await db.DeliveryEvents.AsNoTracking()
            .Where(e => e.Delivery.OrderId == order.OrderId)
            .OrderBy(e => e.CreatedAt).ThenBy(e => e.DeliveryEventId)
            .Select(e => new { e.CreatedAt, e.NewStatus, e.Note })
            .ToListAsync(ct);

        return new OrderStatusResponse(order.OrderNo, order.ExternalRef, order.Code, order.StatusName,
            order.CreatedAt, order.PromisedAt, links.For(order.TrackingToken), order.Courier,
            events.Select(e => new OrderEventDto(e.CreatedAt, e.NewStatus, DeliveryStatuses.DisplayName(e.NewStatus), e.Note)).ToList());
    }

    public async Task<TransitionResult?> CancelAsync(int merchantId, string orderNo, string? reason, CancellationToken ct = default)
    {
        var orderId = await db.Orders.AsNoTracking()
            .Where(o => o.OrderNo == orderNo && o.MerchantId == merchantId)
            .Select(o => (int?)o.OrderId)
            .FirstOrDefaultAsync(ct);
        if (orderId is null) return null;

        var note = string.IsNullOrWhiteSpace(reason) ? "Mağaza API'si ile iptal" : reason.Trim();
        return await machine.TransitionAsync(orderId.Value, DeliveryStatuses.Cancelled, Roles.MerchantStaff, $"api:merchant:{merchantId}", note, ct);
    }

    // ---------------------------------------------------------------- yardımcılar

    private async Task<IntakeResult?> FindByKeyAsync(int merchantId, string key, CancellationToken ct)
    {
        var o = await db.Orders.AsNoTracking()
            .Where(x => x.MerchantId == merchantId && x.IdempotencyKey == key)
            .Select(x => new { x.OrderNo, x.TrackingToken, x.OrderStatus.Code, x.PromisedAt, x.CreatedAt })
            .FirstOrDefaultAsync(ct);
        return o is null ? null : new IntakeResult(o.OrderNo, links.For(o.TrackingToken), o.Code, o.PromisedAt ?? o.CreatedAt, Duplicate: true);
    }

    private async Task<Customer> FindOrCreateCustomerAsync(CustomerInput input, DateTime now, CancellationToken ct)
    {
        var phone = NormalizePhone(input.Phone!);
        var email = string.IsNullOrWhiteSpace(input.Email) ? null : input.Email.Trim().ToLowerInvariant();

        // Hesabı olmayan (UserId boş) müşteri telefona göre yeniden kullanılır; kayıtlarda boşluk/tire olabilir.
        var customer = await db.Customers
            .Where(c => c.UserId == null && c.Phone != null &&
                        c.Phone.Replace(" ", "").Replace("-", "").Replace("(", "").Replace(")", "") == phone)
            .OrderBy(c => c.CustomerId)
            .FirstOrDefaultAsync(ct);
        // E-postaya göre de yalnızca hesabı olmayan kayıt: mağaza siparişi bir portal hesabına bağlanmaz.
        if (customer is null && email is not null)
            customer = await db.Customers.FirstOrDefaultAsync(c => c.UserId == null && c.Email == email, ct);

        if (customer is null)
        {
            // E-posta benzersiz; bir portal hesabında kayıtlıysa yeni kayıtta boş bırakılır (bildirim SMS ile gider).
            var emailTaken = email is not null && await db.Customers.AnyAsync(c => c.Email == email, ct);
            customer = new Customer
            {
                FullName = input.Name!.Trim(),
                Phone = phone,
                Email = emailTaken ? null : email,
                CustomerType = "Individual",
                CreatedAt = now
            };
            db.Customers.Add(customer);
        }
        else if (customer.Email is null && email is not null && !await db.Customers.AnyAsync(c => c.Email == email, ct))
        {
            customer.Email = email;
        }
        return customer;
    }

    private async Task<CustomerAddress> FindOrCreateAddressAsync(Customer customer, int zoneId, DropoffInput dropoff, CancellationToken ct)
    {
        var line = dropoff.Address!.Trim();
        var address = customer.CustomerId == 0 ? null
            : await db.CustomerAddresses.FirstOrDefaultAsync(a => a.CustomerId == customer.CustomerId && a.AddressLine == line, ct);
        if (address is null)
        {
            var first = customer.CustomerId == 0 || !await db.CustomerAddresses.AnyAsync(a => a.CustomerId == customer.CustomerId, ct);
            address = new CustomerAddress { Customer = customer, Title = "Teslimat", AddressLine = line, IsDefault = first };
            db.CustomerAddresses.Add(address);
        }
        address.ZoneId = zoneId;
        address.Lat = Math.Round(dropoff.Lat!.Value, 6);
        address.Lng = Math.Round(dropoff.Lng!.Value, 6);
        return address;
    }

    /// <summary>Verilen bölge geçerliyse o, değilse koordinata en yakın aktif bölge merkezi.</summary>
    private async Task<int?> ResolveZoneAsync(int? zoneId, GeoPoint point, CancellationToken ct)
    {
        if (zoneId is { } id && await db.Zones.AnyAsync(z => z.ZoneId == id && z.IsActive, ct)) return id;
        var zones = await db.Zones.AsNoTracking().Where(z => z.IsActive)
            .Select(z => new { z.ZoneId, z.CenterLat, z.CenterLng }).ToListAsync(ct);
        return zones
            .OrderBy(z => GeoPoint.DistanceKm(new GeoPoint((double)z.CenterLat, (double)z.CenterLng), point))
            .Select(z => (int?)z.ZoneId)
            .FirstOrDefault();
    }

    private async Task<PackageType> PackageTypeAsync(decimal weightKg, CancellationToken ct)
    {
        var types = await db.PackageTypes.AsNoTracking().OrderBy(p => p.MaxWeightKg).ToListAsync(ct);
        if (types.Count == 0) throw new InvalidOperationException("PackageTypes tablosu boş.");
        return types.FirstOrDefault(p => p.MaxWeightKg >= weightKg) ?? types[^1];
    }

    private async Task<Hub?> NearestHubAsync(GeoPoint point, CancellationToken ct)
    {
        var hubs = await db.Hubs.AsNoTracking().Where(h => h.IsActive).ToListAsync(ct);
        return hubs.OrderBy(h => GeoPoint.DistanceKm(new GeoPoint((double)h.Lat, (double)h.Lng), point)).FirstOrDefault();
    }

    /// <summary>Ekspres için en yüksek, diğerleri için en düşük taban ücretli aktif tarife.</summary>
    /// <summary>
    /// Kupon: etkin, tarih aralığında ve kullanım hakkı kalmış olmalı. Tutar indirimi ücreti aşamaz, yüzde indirimi kuruşa yuvarlanır.
    /// Kullanım sayacı siparişle aynı işlemde artar (veritabanında UsedCount ≤ MaxUses kısıtı da var).
    /// </summary>
    private async Task<(Coupon? Coupon, decimal Discount)> CouponAsync(string? code, decimal fee, DateOnly today, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(code)) return (null, 0m);
        var normalized = code.Trim().ToUpperInvariant();
        var coupon = await db.Coupons.FirstOrDefaultAsync(c => c.Code.ToUpper() == normalized, ct);
        if (coupon is null || !coupon.IsActive || today < coupon.ValidFrom) throw Invalid("CouponCode", "Kupon geçerli değil.");
        if (today > coupon.ValidTo) throw Invalid("CouponCode", "Kuponun süresi dolmuş.");
        if (coupon.UsedCount >= coupon.MaxUses) throw Invalid("CouponCode", "Kuponun kullanım hakkı dolmuş.");

        var discount = coupon.DiscountType == "Percent"
            ? Math.Round(fee * Math.Min(coupon.DiscountValue, 100m) / 100m, 2, MidpointRounding.AwayFromZero)
            : Math.Min(coupon.DiscountValue, fee);
        coupon.UsedCount++;
        return (coupon, discount);
    }

    private async Task<decimal> FeeAsync(string serviceLevel, double distanceKm, decimal weightKg, CancellationToken ct)
    {
        var rules = await db.PricingRules.AsNoTracking().Where(r => r.IsActive && r.ZoneId == null).OrderBy(r => r.BaseFee).ToListAsync(ct);
        if (rules.Count == 0) return 0;
        var rule = serviceLevel == "express" ? rules[^1] : rules[0];
        var fee = rule.BaseFee + rule.PerKmFee * (decimal)distanceKm + rule.PerKgFee * weightKg;
        return Math.Round(Math.Max(rule.MinFee, fee), 2);
    }

    private async Task<int> StatusIdAsync(string code, CancellationToken ct) =>
        await db.OrderStatuses.Where(s => s.Code == code).Select(s => s.OrderStatusId).SingleAsync(ct);

    private async Task SideEffectsAsync(int orderId, CancellationToken ct)
    {
        try { await notifications.EnqueueStatusAsync(orderId, DeliveryStatuses.Created, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogError(ex, "Bildirim kuyruğa yazılamadı ({OrderId}).", orderId); }
        try { await webhooks.EnqueueAsync(orderId, OrderStateMachine.StatusChangedEvent, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogError(ex, "Webhook kuyruğa yazılamadı ({OrderId}).", orderId); }
    }

    internal static string NormalizePhone(string phone) =>
        new(phone.Trim().Where((c, i) => char.IsDigit(c) || (c == '+' && i == 0)).ToArray());

    private static OrderValidationException Invalid(string field, string message) =>
        new(new Dictionary<string, string[]> { [field] = [message] });

    /// <summary>DataAnnotations doğrulaması, iç içe nesneler ve listeler dahil (API dışından çağrılsa da aynı kurallar).</summary>
    private static void Validate(CreateOrderRequest req)
    {
        var errors = new Dictionary<string, List<string>>();
        ValidateObject(req, "", errors);
        if (errors.Count > 0)
            throw new OrderValidationException(errors.ToDictionary(e => e.Key, e => e.Value.ToArray()));
    }

    private static void ValidateObject(object obj, string prefix, Dictionary<string, List<string>> errors)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(obj, new ValidationContext(obj), results, validateAllProperties: true);
        foreach (var r in results)
        {
            foreach (var member in r.MemberNames.DefaultIfEmpty(""))
            {
                var key = prefix + member;
                if (!errors.TryGetValue(key, out var list)) errors[key] = list = [];
                list.Add(r.ErrorMessage ?? "Geçersiz değer.");
            }
        }

        foreach (var prop in obj.GetType().GetProperties())
        {
            var value = prop.GetValue(obj);
            if (value is null || value is string || prop.PropertyType.IsValueType) continue;
            if (value is IEnumerable list)
            {
                var i = 0;
                foreach (var item in list)
                    if (item is not null) ValidateObject(item, $"{prefix}{prop.Name}[{i++}].", errors);
            }
            else
            {
                ValidateObject(value, prefix + prop.Name + ".", errors);
            }
        }
    }
}
