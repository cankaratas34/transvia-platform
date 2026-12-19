using KuryeOps.Web.Api.V1;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Admin;
using KuryeOps.Web.Services.Freight;
using KuryeOps.Web.Services.Orders;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Food;

public sealed record FoodLine(int MenuItemId, int Quantity);

/// <summary>Sipariş isteği. Mahalle boşsa müşterinin kayıtlı adresi kullanılır. TrackingNo yalnızca seed için (YM-7000x).</summary>
public sealed record PlaceFoodOrder(int FoodCustomerId, string RestaurantCode, IReadOnlyList<FoodLine> Lines,
    int? NeighborhoodId = null, string? AddressLine = null, string? TrackingNo = null);

public enum FoodError { None, NotFound, WrongSide, BelowMinimum, Invalid, Conflict }

/// <summary>Sonuç: hata varsa ErrorKey panel metni anahtarıdır (food.err.*), sipariş değişmemiştir.</summary>
public sealed record FoodResult(FoodError Error, string? ErrorKey = null, FoodOrder? Order = null)
{
    public bool Ok => Error == FoodError.None;
    public static FoodResult Fail(FoodError e, string key) => new(e, key);
}

/// <summary>
/// Yemek siparişi akışı (YEMEK-KURYESI.md Faz 2). İkinci bir teslimat akışı yoktur: sipariş verilince mevcut
/// <see cref="IOrderIntakeService"/> ile bağlı bir kurye siparişi açılır; sonraki her adım <see cref="IOrderStateMachine"/>
/// üzerinden yürür (bildirim, webhook, olay kaydı oradan). Bu servis yalnızca restoran kararlarını ve en yakın kurye seçimini ekler.
/// </summary>
public sealed class FoodOrderService(
    KuryeOpsDbContext db,
    IOrderIntakeService intake,
    IOrderStateMachine machine,
    IAuditService audit,
    ITrackingLinks links,
    TimeProvider clock,
    ILogger<FoodOrderService> logger,
    FoodOptions? foodOptions = null)
{
    private double Speed => (foodOptions ?? new FoodOptions()).Speed;

    public const int LiveNumberBase = 80000;
    public const int MinPrep = 5, MaxPrep = 120, MaxQuantity = 20;
    public const string RejectReason = "Restoran reddetti";

    private DateTime Now()
    {
        var now = TrTime.Now(clock);
        return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond));
    }

    // ------------------------------------------------------------------ 1 Sipariş alındı

    public async Task<FoodResult> PlaceAsync(PlaceFoodOrder req, string actor, CancellationToken ct = default)
    {
        var customer = await db.FoodCustomers.AsNoTracking().FirstOrDefaultAsync(c => c.FoodCustomerId == req.FoodCustomerId, ct);
        var restaurant = await db.Restaurants.AsNoTracking().Include(r => r.MenuItems)
            .FirstOrDefaultAsync(r => r.Code == req.RestaurantCode && r.IsActive, ct);
        if (customer is null || restaurant is null) return FoodResult.Fail(FoodError.NotFound, "food.err.not_found");

        var neighborhoodId = req.NeighborhoodId ?? customer.FoodNeighborhoodId;
        var hood = await db.FoodNeighborhoods.AsNoTracking().Include(n => n.FoodDistrict)
            .FirstOrDefaultAsync(n => n.FoodNeighborhoodId == neighborhoodId, ct);
        if (hood is null) return FoodResult.Fail(FoodError.Invalid, "food.err.address");
        var line = (req.NeighborhoodId is null ? customer.AddressLine : req.AddressLine)?.Trim();
        if (string.IsNullOrEmpty(line) || line.Length > 200) return FoodResult.Fail(FoodError.Invalid, "food.err.address");

        // Yaka kuralı: adresin ilçesinin yakası restoranın yakasıyla aynı olmalı (köprü geçilmez).
        if (hood.FoodDistrict.Side != restaurant.Side) return FoodResult.Fail(FoodError.WrongSide, "food.err.side");

        if (req.Lines.Count == 0 || req.Lines.Any(l => l.Quantity is < 1 or > MaxQuantity))
            return FoodResult.Fail(FoodError.Invalid, "food.err.items");
        var menu = restaurant.MenuItems.Where(m => m.IsActive).ToDictionary(m => m.MenuItemId);
        if (req.Lines.Any(l => !menu.ContainsKey(l.MenuItemId))) return FoodResult.Fail(FoodError.Invalid, "food.err.items");
        var lines = req.Lines.GroupBy(l => l.MenuItemId).Select(g => (Item: menu[g.Key], Qty: g.Sum(x => x.Quantity))).ToList();
        if (lines.Any(l => l.Qty > MaxQuantity)) return FoodResult.Fail(FoodError.Invalid, "food.err.items");
        var total = lines.Sum(l => l.Item.Price * l.Qty);
        if (total < restaurant.MinBasket) return FoodResult.Fail(FoodError.BelowMinimum, "food.err.min_basket");

        if (req.TrackingNo is { } fixedNo && await db.FoodOrders.AnyAsync(f => f.TrackingNo == fixedNo, ct))
            return FoodResult.Fail(FoodError.Conflict, "food.err.duplicate");

        var now = Now();
        var km = GeoPoint.DistanceKm(new GeoPoint((double)restaurant.Lat, (double)restaurant.Lng), new GeoPoint((double)hood.Lat, (double)hood.Lng));
        var order = new FoodOrder
        {
            TrackingNo = req.TrackingNo ?? "YM-TMP-" + Guid.NewGuid().ToString("N")[..10],
            FoodCustomerId = customer.FoodCustomerId,
            RestaurantId = restaurant.RestaurantId,
            Status = FoodStatuses.Received,
            CreatedAt = now,
            // Söz: hazırlık + restorandan müşteriye yol + 10 dk pay (FoodMotion; takip ve kurye ekranındaki süreyle aynı hesap).
            PromisedAt = FoodMotion.PromisedAt(now, FoodPrep.Round(restaurant.PrepMinutes), km, Speed),
            FoodNeighborhoodId = hood.FoodNeighborhoodId,
            AddressLine = line,
            Lat = hood.Lat,
            Lng = hood.Lng,
            TotalAmount = total
        };
        foreach (var (item, qty) in lines)
            order.FoodOrderItems.Add(new FoodOrderItem { ItemName = item.ItemName, Quantity = qty, UnitPrice = item.Price });
        db.FoodOrders.Add(order);
        await db.SaveChangesAsync(ct);
        if (req.TrackingNo is null)
        {
            order.TrackingNo = "YM-" + (LiveNumberBase + order.FoodOrderId);
            await db.SaveChangesAsync(ct);
        }

        // Bağlı kurye siparişi: mevcut sipariş alma servisi (fiyat, SLA, teslimat satırı, bildirim, webhook).
        try
        {
            var created = await intake.CreateAsync(restaurant.MerchantId, new CreateOrderRequest
            {
                ExternalRef = order.TrackingNo,
                Customer = new CustomerInput { Name = customer.FullName, Phone = customer.Phone, Email = customer.Email },
                Dropoff = new DropoffInput { Address = $"{line}, {hood.NeighborhoodName}, {hood.FoodDistrict.DistrictName}", Lat = hood.Lat, Lng = hood.Lng },
                Items = lines.Select(l => new ItemInput { Name = l.Item.ItemName, Quantity = l.Qty }).ToList(),
                WeightKg = 1,
                ServiceLevel = "express"
            }, "food:" + order.TrackingNo, ct);
            order.OrderId = await db.Orders.Where(o => o.OrderNo == created.OrderNo).Select(o => o.OrderId).FirstAsync(ct);
            // İlk hareket yemek dilinde: "Mağaza API'si ile alındı" değil "Sıcak Sepet'ten sipariş verildi".
            var first = await db.DeliveryEvents.Where(e => e.Delivery.OrderId == order.OrderId && e.NewStatus == DeliveryStatuses.Created)
                .OrderBy(e => e.DeliveryEventId).FirstOrDefaultAsync(ct);
            if (first is not null) first.Note = FoodDisplay.Notes["food.ev.placed"];
            // "Siparişiniz alındı" bildirimi yemek satırı bağlanmadan yazıldı: müşteri iç KO- numarasını değil YM- numarasını görür.
            foreach (var n in await db.Notifications.Where(n => n.OrderId == order.OrderId && n.Body != null && n.Body.Contains(created.OrderNo)).ToListAsync(ct))
                n.Body = n.Body!.Replace(created.OrderNo, order.TrackingNo);
            await db.SaveChangesAsync(ct);
        }
        catch (OrderValidationException ex)
        {
            // Bağlı sipariş açılamadıysa yemek siparişi de geri alınır (yalnızca az önce eklenen satır).
            logger.LogWarning("Yemek siparişi {No} için kurye siparişi açılamadı: {Errors}", order.TrackingNo, string.Join("; ", ex.Errors.SelectMany(e => e.Value)));
            db.FoodOrders.Remove(order);
            await db.SaveChangesAsync(ct);
            return FoodResult.Fail(FoodError.Invalid, "food.err.intake");
        }

        await audit.LogAsync(actor, "Ekle", "FoodOrder", order.TrackingNo, $"{restaurant.Code} · {total:0.##} TL · {lines.Sum(l => l.Qty)} kalem", ct);
        return new FoodResult(FoodError.None, null, order);
    }

    // ------------------------------------------------------------------ 2 Restoran hazırlıyor / İptal

    public async Task<FoodResult> AcceptAsync(string trackingNo, int? prepMinutes, FoodScope scope, string actor, CancellationToken ct = default,
        bool assign = true)
    {
        var order = await FindAsync(trackingNo, scope, ct);
        if (order is null) return FoodResult.Fail(FoodError.NotFound, "food.err.not_found");
        if (order.Status != FoodStatuses.Received) return FoodResult.Fail(FoodError.Conflict, "food.err.order");
        var prep = prepMinutes ?? FoodPrep.Round(order.Restaurant.PrepMinutes);
        if (prep is < MinPrep or > MaxPrep) return FoodResult.Fail(FoodError.Invalid, "food.err.prep");

        var now = Now();
        order.Status = FoodStatuses.Preparing;
        order.AcceptedAt = now;
        order.PrepMinutes = prep;
        order.PromisedAt = FoodMotion.PromisedAt(now, prep, Km(order), Speed);
        if (!await SaveAsync(ct)) return FoodResult.Fail(FoodError.Conflict, "food.err.order");

        if (order.OrderId is { } oid)
            await machine.TransitionAsync(oid, DeliveryStatuses.Preparing, Roles.MerchantStaff, actor, FoodDisplay.Notes.F("food.ev.accepted", prep), ct);
        await audit.LogAsync(actor, "Kabul", "FoodOrder", order.TrackingNo, $"Hazırlık {prep} dk", ct);
        if (assign) await TryAssignAsync(order.FoodOrderId, actor, ct);
        return new FoodResult(FoodError.None, null, order);
    }

    public async Task<FoodResult> RejectAsync(string trackingNo, FoodScope scope, string actor, CancellationToken ct = default)
    {
        var order = await FindAsync(trackingNo, scope, ct);
        if (order is null) return FoodResult.Fail(FoodError.NotFound, "food.err.not_found");
        if (order.Status != FoodStatuses.Received) return FoodResult.Fail(FoodError.Conflict, "food.err.order");

        order.Status = FoodStatuses.Cancelled;
        order.CancelledAt = Now();
        order.CancelReason = RejectReason;
        if (!await SaveAsync(ct)) return FoodResult.Fail(FoodError.Conflict, "food.err.order");

        // Müşteri bildirimi mevcut kanaldan: bağlı siparişin iptali "İptal edildi" bildirimini kuyruğa yazar.
        if (order.OrderId is { } oid)
            await machine.TransitionAsync(oid, DeliveryStatuses.Cancelled, Roles.MerchantStaff, actor, RejectReason, ct);
        await NotifyRejectedAsync(order, ct);
        await audit.LogAsync(actor, "Reddet", "FoodOrder", order.TrackingNo, RejectReason, ct);
        return new FoodResult(FoodError.None, null, order);
    }

    // ------------------------------------------------------------------ 3 Kurye atandı

    /// <summary>
    /// Hazırlanan ve kuryesi olmayan siparişe aynı yakadaki en yakın boştaki kuryeyi atar. Kurye yoksa null döner;
    /// sipariş "Restoran hazırlıyor"da kalır ("Kurye aranıyor"), <see cref="FoodAssignmentRetryService"/> yeniden dener.
    /// </summary>
    public async Task<string?> TryAssignAsync(int foodOrderId, string actor, CancellationToken ct = default)
    {
        var order = await db.FoodOrders.Include(f => f.Restaurant)
            .FirstOrDefaultAsync(f => f.FoodOrderId == foodOrderId && f.Status == FoodStatuses.Preparing && f.FoodCourierId == null, ct);
        if (order is null) return null;

        var candidates = await CandidatesAsync(ct);
        var pick = FoodCourierPicker.Pick(candidates, order.Restaurant.Side, new GeoPoint((double)order.Restaurant.Lat, (double)order.Restaurant.Lng));
        if (pick is null) return null;

        var fc = await db.FoodCouriers.Include(c => c.Courier).FirstAsync(c => c.FoodCourierId == pick.FoodCourierId, ct);
        order.FoodCourierId = fc.FoodCourierId;
        order.Status = FoodStatuses.CourierAssigned;
        if (order.OrderId is { } oid)
        {
            var delivery = await db.Deliveries.Where(d => d.OrderId == oid).OrderByDescending(d => d.DeliveryId).FirstOrDefaultAsync(ct);
            if (delivery is not null) delivery.CourierId = fc.CourierId;
        }
        if (fc.Courier.Status == "Available") fc.Courier.Status = "Busy";
        if (!await SaveAsync(ct)) return null;

        // Bağlı sipariş: Hazırlanıyor → Paketlendi; durum makinesi atanmış kuryeyi görüp "Kuryeye atandı"ya geçirir.
        // İki satırın notu da yemek dilinde: "Kurye atandı: Ad Soyad, restorana 2,4 km" (ekranda "Paketlendi" satırı gösterilmez).
        var km = GeoPoint.DistanceKm(new GeoPoint(pick.Lat, pick.Lng), new GeoPoint((double)order.Restaurant.Lat, (double)order.Restaurant.Lng));
        var note = FoodDisplay.Notes.F("food.ev.assigned", fc.Courier.FullName, Math.Round(km, 1));
        if (order.OrderId is { } id)
        {
            await machine.TransitionAsync(id, DeliveryStatuses.Packed, Roles.MerchantStaff, actor, note, ct);
            var auto = await db.DeliveryEvents.Where(e => e.Delivery.OrderId == id && e.NewStatus == DeliveryStatuses.Assigned)
                .OrderByDescending(e => e.DeliveryEventId).FirstOrDefaultAsync(ct);
            if (auto is not null) { auto.Note = note; await db.SaveChangesAsync(ct); }
        }
        await audit.LogAsync(actor, "Kurye atandı", "FoodOrder", order.TrackingNo, $"{fc.Code} {fc.Courier.FullName}", ct);
        return fc.Courier.FullName;
    }

    /// <summary>Kurye bekleyen siparişler (en eskisi önce) için atamayı yeniden dener; atanan sayısını döner.</summary>
    public async Task<int> RetryPendingAsync(CancellationToken ct = default)
    {
        var ids = await db.FoodOrders.AsNoTracking()
            .Where(f => f.Status == FoodStatuses.Preparing && f.FoodCourierId == null)
            .OrderBy(f => f.AcceptedAt).ThenBy(f => f.FoodOrderId).Select(f => f.FoodOrderId).Take(50).ToListAsync(ct);
        var n = 0;
        foreach (var id in ids)
            if (await TryAssignAsync(id, Roles.System, ct) is not null) n++;
        return n;
    }

    /// <summary>
    /// Aday kuryeler: yemek kuryesi kaydı olan, aktif, Offline/OnBreak olmayan. Boşta = üzerinde açık yemek siparişi ve
    /// aktif teslimatı yok. Konum: son kayıtlı konum, yoksa seed başlangıç noktası.
    /// </summary>
    public async Task<IReadOnlyList<FoodCourierCandidate>> CandidatesAsync(CancellationToken ct = default)
    {
        var rows = await db.FoodCouriers.AsNoTracking()
            .Where(c => c.Courier.IsActive && c.Courier.Status != "Offline" && c.Courier.Status != "OnBreak")
            .Select(c => new
            {
                c.FoodCourierId, c.CourierId, c.Code, c.Side, c.StartLat, c.StartLng,
                Busy = c.FoodOrders.Any(f => FoodStatuses.WithCourier.Contains(f.Status))
                       || c.Courier.Deliveries.Any(d => DeliveryStatuses.Active.Contains(d.Status))
            })
            .ToListAsync(ct);
        var ids = rows.Select(r => r.CourierId).ToList();
        var last = (await db.CourierLocations.AsNoTracking().Where(l => ids.Contains(l.CourierId))
                .Select(l => new { l.CourierId, l.Lat, l.Lng, l.RecordedAt, l.CourierLocationId }).ToListAsync(ct))
            .GroupBy(l => l.CourierId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(l => l.RecordedAt).ThenByDescending(l => l.CourierLocationId).First());
        return rows.Select(r => last.TryGetValue(r.CourierId, out var l)
                ? new FoodCourierCandidate(r.FoodCourierId, r.Code, r.Side, r.Busy, (double)l.Lat, (double)l.Lng)
                : new FoodCourierCandidate(r.FoodCourierId, r.Code, r.Side, r.Busy, (double)r.StartLat, (double)r.StartLng))
            .ToList();
    }

    /// <summary>Kuryenin restorana kuş uçuşu uzaklığı (km); konum yoksa başlangıç noktası.</summary>
    public async Task<double?> CourierDistanceKmAsync(FoodOrder order, CancellationToken ct = default)
    {
        if (order.FoodCourierId is not { } id) return null;
        var c = (await CandidatesAsync(ct)).FirstOrDefault(x => x.FoodCourierId == id);
        var r = order.Restaurant ?? await db.Restaurants.AsNoTracking().FirstAsync(x => x.RestaurantId == order.RestaurantId, ct);
        return c is null ? null : Math.Round(GeoPoint.DistanceKm(new GeoPoint(c.Lat, c.Lng), new GeoPoint((double)r.Lat, (double)r.Lng)), 1);
    }

    // ------------------------------------------------------------------ yardımcılar

    public const string RejectedTitle = "Siparişiniz iptal edildi";

    /// <summary>Ret bildirimi (simüle e-posta ve SMS satırı). Kurye siparişi bildirimleri iptalde mesaj yazmadığı için burada.</summary>
    private async Task NotifyRejectedAsync(FoodOrder order, CancellationToken ct)
    {
        var customer = await db.FoodCustomers.AsNoTracking().FirstAsync(c => c.FoodCustomerId == order.FoodCustomerId, ct);
        var token = order.OrderId is { } oid ? await db.Orders.Where(o => o.OrderId == oid).Select(o => o.TrackingToken).FirstOrDefaultAsync(ct) : null;
        var body = $"{order.Restaurant.RestaurantName} {order.TrackingNo} numaralı siparişinizi kabul edemedi. Sebep: {RejectReason}. Ücret alınmadı."
                   + (token is null ? "" : " Takip: " + links.For(token));
        var now = Now();
        foreach (var (channel, to) in new[] { ("Email", customer.Email), ("Sms", customer.Phone) })
            db.Notifications.Add(new Notification
            {
                OrderId = order.OrderId, Channel = channel, Recipient = to, Title = RejectedTitle,
                Body = body.Length > 400 ? body[..400] : body, DeliveryStatus = KuryeOps.Web.Services.Notifications.NotificationService.Simulated, CreatedAt = now
            });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Kapsam dışındaki sipariş "yok" sayılır (başka restoranın siparişi 404).</summary>
    public Task<FoodOrder?> FindAsync(string trackingNo, FoodScope scope, CancellationToken ct)
    {
        var allowed = scope.Restaurants(db).Select(r => r.RestaurantId);
        return db.FoodOrders.Include(f => f.Restaurant)
            .Where(f => f.TrackingNo == trackingNo && allowed.Contains(f.RestaurantId))
            .FirstOrDefaultAsync(ct);
    }

    private static double Km(FoodOrder o) =>
        GeoPoint.DistanceKm(new GeoPoint((double)o.Restaurant.Lat, (double)o.Restaurant.Lng), new GeoPoint((double)o.Lat, (double)o.Lng));

    /// <summary>Status eşzamanlılık belirteci: aynı siparişte iki karar yarışırsa ikincisi false (409) alır.</summary>
    private async Task<bool> SaveAsync(CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); return true; }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }
}
