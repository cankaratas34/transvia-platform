using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Services.Billing;
using KuryeOps.Web.Services.Cargo;
using KuryeOps.Web.Services.Freight;
using KuryeOps.Web.Services.Modes;
using KuryeOps.Web.Services.Orders;
using KuryeOps.Web.Services.Reports;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Home;

/// <summary>Bir mod kartı. Open = kullanıcının bu modu görme hakkı var; kilitliyse MinPlan açan en düşük paket.</summary>
public sealed record ModeCard(string Mode, bool Open, string? MinPlan, int Active, int Moving, int Late, int DeliveredToday, string Href);

/// <summary>"Dikkat gerekenler" satırı. Kind: late | wait. Metin anahtarı (Key) ve argümanlar view'da dile göre birleştirilir.</summary>
public sealed record AttentionItem(string Mode, string Kind, string Key, IReadOnlyList<object> Args, string SubKey, IReadOnlyList<object> SubArgs, string ButtonKey, string Href);

/// <summary>Son hareketler satırı. Zaman İstanbul yerel saati. Chip: ok | mv | nw | late.</summary>
public sealed record FeedItem(DateTime AtLocal, string Mode, string Reference, string Code, string Label, string? Detail, string Chip, string Href);

public sealed record UsageInfo(string PlanName, int UsedOrders, int OrderQuota, int RequestsPerMinute, int ApiCallsThisMonth);

public sealed record PanelHome(
    DateTime NowLocal, string? MerchantName, string? PlanCode, string? PlanName,
    IReadOnlyList<ModeCard> Modes, IReadOnlyList<AttentionItem> Attention, UsageInfo? Usage, IReadOnlyList<FeedItem> Feed)
{
    public IEnumerable<ModeCard> OpenModes => Modes.Where(m => m.Open);
    public int Active => OpenModes.Sum(m => m.Active);
    public int Moving => OpenModes.Sum(m => m.Moving);
    public int Late => OpenModes.Sum(m => m.Late);
    public int DeliveredToday => OpenModes.Sum(m => m.DeliveredToday);
}

/// <summary>
/// Panel ana sayfasının (/Panel) verisi. Hepsi veritabanından, firma kapsamlı (<see cref="PanelScope.MerchantId"/>; null = platform).
/// Kurye siparişleri İstanbul yerel saati, kargo ve yük UTC tutar (bkz. <see cref="TrTime"/>).
/// Tanımlar: aktif = kapanmamış; yolda = kurye PickedUp/OnTheWay, kargo transfer/dağıtımda, yük InTransit;
/// geciken = kurye söz verilen saati geçmiş, kargo kabulden 3 günden eski (<see cref="ModeReportService.CargoOnTime"/>),
/// yük planlı bir kilometre taşının zamanı geçmiş ve gerçekleşmemiş.
/// </summary>
public sealed class PanelHomeService(KuryeOpsDbContext db, IPlanService plans, TimeProvider clock)
{
    public const int FeedSize = 6;

    /// <summary>Paket yapılandırmasında modu açan paket bulunamazsa kullanılan değerler (TUR3-DUZELTME madde 13).</summary>
    public static string FallbackMinPlan(string mode) => mode switch
    {
        OpsModes.Courier => "Starter", OpsModes.Rail => "Scale", _ => "Growth"
    };

    private static readonly string[] CourierClosed = [DeliveryStatuses.Delivered, DeliveryStatuses.Cancelled, DeliveryStatuses.Failed, DeliveryStatuses.Returned];
    private static readonly string[] CourierMoving = [DeliveryStatuses.PickedUp, DeliveryStatuses.OnTheWay];
    private static readonly string[] CargoMoving = [CargoStatuses.ToTransfer, CargoStatuses.OutForDelivery];
    private static readonly string[] FreightOpen = [ShipmentStatuses.Booked, ShipmentStatuses.InTransit, ShipmentStatuses.Arrived];

    /// <summary>Yemek kartının mod kodu. Yemek bir taşıma modu değil, firma modülüdür (Merchants.FoodModuleEnabled); paketten bağımsız.</summary>
    public const string FoodMode = "food";

    public async Task<PanelHome> BuildAsync(int? merchantId, IReadOnlyList<string> allowedModes, string? feedMode, CancellationToken ct, bool food = false)
    {
        var nowLocal = TrTime.Now(clock);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var todayLocal = nowLocal.Date;
        var todayUtc = TrTime.ToUtc(todayLocal);

        string? merchantName = null;
        PlanInfo? plan = null;
        if (merchantId is > 0 and var mid)
        {
            merchantName = await db.Merchants.AsNoTracking().Where(m => m.MerchantId == mid).Select(m => m.MerchantName).FirstOrDefaultAsync(ct);
            plan = await plans.GetPlanAsync(mid, ct);
        }

        var allPlans = await plans.AllAsync(ct);
        var cards = new List<ModeCard>();
        foreach (var mode in OpsModes.All)
        {
            var open = allowedModes.Contains(mode);
            var min = MinPlan(allPlans, mode);
            if (!open) { cards.Add(new ModeCard(mode, false, min, 0, 0, 0, 0, OpsModes.PathOf(mode))); continue; }
            var (a, mv, late, done) = mode switch
            {
                OpsModes.Courier => await CourierAsync(merchantId, nowLocal, todayLocal, ct),
                OpsModes.Cargo => await CargoAsync(merchantId, nowUtc, todayUtc, ct),
                _ => await FreightAsync(mode, merchantId, nowUtc, todayUtc, ct)
            };
            cards.Add(new ModeCard(mode, true, min, a, mv, late, done, mode == OpsModes.Courier ? "/Orders" : OpsModes.PathOf(mode)));
            if (mode == OpsModes.Cargo && food) cards.Add(await FoodAsync(merchantId, nowLocal, todayLocal, ct));
        }
        // Kargo kartı kilitliyse yemek kartı yine kargonun yerinde (tasarımdaki sıra: kurye, kargo, yemek, deniz, hava, demiryolu).
        if (food && cards.All(c => c.Mode != FoodMode))
            cards.Insert(Math.Min(2, cards.Count), await FoodAsync(merchantId, nowLocal, todayLocal, ct));

        var attention = await AttentionAsync(merchantId, allowedModes, nowLocal, nowUtc, ct);
        UsageInfo? usage = null;
        if (merchantId is > 0 and var umid && plan is not null)
        {
            var period = QuotaService.PeriodOf(nowLocal);
            var counter = await db.UsageCounters.AsNoTracking().Where(c => c.MerchantId == umid && c.PeriodStart == period)
                .Select(c => new { c.OrderCount, c.ApiCalls }).FirstOrDefaultAsync(ct);
            usage = new UsageInfo(plan.Name, counter?.OrderCount ?? 0, plan.MonthlyOrderQuota, plan.RequestsPerMinute, counter?.ApiCalls ?? 0);
        }

        IReadOnlyList<string> withFood = food ? [.. allowedModes, FoodMode] : allowedModes;
        var feedModes = (OpsModes.IsValid(feedMode) || feedMode == FoodMode) && withFood.Contains(feedMode!) ? [feedMode!] : withFood;
        var feed = await FeedAsync(merchantId, feedModes, ct);
        return new PanelHome(nowLocal, merchantName, plan?.Code, plan?.Name, cards, attention, usage, feed);
    }

    /// <summary>Modu açan en ucuz aktif paket; yapılandırmada yoksa sabit eşleme.</summary>
    public static string MinPlan(IReadOnlyList<PlanInfo> all, string mode)
    {
        var key = Features.ForMode(mode);
        var found = all.OrderBy(p => p.MonthlyPriceUsd)
            .FirstOrDefault(p => mode == OpsModes.Courier || (p.Features.TryGetValue(key, out var on) && on));
        return found?.Name ?? FallbackMinPlan(mode);
    }

    /// <summary>Yemek kartı: aktif = kapanmamış, yolda = Siparişi aldı/Yolda, geciken = söz verilen saat geçmiş, bugün = bugün teslim. Yerel saat.</summary>
    private async Task<ModeCard> FoodAsync(int? merchantId, DateTime nowLocal, DateTime todayLocal, CancellationToken ct)
    {
        var all = db.FoodOrders.AsNoTracking().Where(f => merchantId == null || f.Restaurant.MerchantId == merchantId);
        var open = all.Where(f => FoodStatuses.Open.Contains(f.Status));
        return new ModeCard(FoodMode, true, null, await open.CountAsync(ct),
            await open.CountAsync(f => f.Status == FoodStatuses.PickedUp || f.Status == FoodStatuses.OnTheWay, ct),
            await open.CountAsync(f => f.PromisedAt != null && f.PromisedAt < nowLocal, ct),
            await all.CountAsync(f => f.Status == FoodStatuses.Delivered && f.DeliveredAt >= todayLocal, ct), "/Yemek");
    }

    private async Task<(int, int, int, int)> CourierAsync(int? merchantId, DateTime nowLocal, DateTime todayLocal, CancellationToken ct)
    {
        // Yemek siparişine bağlı kurye siparişleri yemek kartında sayılır; iki kez sayılmasın.
        var orders = db.Orders.AsNoTracking().Where(o => (merchantId == null || o.MerchantId == merchantId) && o.FoodOrder == null);
        var open = orders.Where(o => !CourierClosed.Contains(o.OrderStatus.Code));
        var active = await open.CountAsync(ct);
        var moving = await open.CountAsync(o => CourierMoving.Contains(o.OrderStatus.Code), ct);
        var late = await open.CountAsync(o => o.PromisedAt != null && o.PromisedAt < nowLocal, ct);
        var done = await orders.CountAsync(o => o.OrderStatus.Code == DeliveryStatuses.Delivered
            && o.Deliveries.Any(d => d.DeliveredAt != null && d.DeliveredAt >= todayLocal), ct);
        return (active, moving, late, done);
    }

    private async Task<(int, int, int, int)> CargoAsync(int? merchantId, DateTime nowUtc, DateTime todayUtc, CancellationToken ct)
    {
        var all = db.CargoShipments.AsNoTracking().Where(c => merchantId == null || c.MerchantId == merchantId);
        var open = all.Where(c => c.Status != CargoStatuses.Delivered);
        var lateBefore = nowUtc - ModeReportService.CargoOnTime;
        return (await open.CountAsync(ct), await open.CountAsync(c => CargoMoving.Contains(c.Status), ct),
            await open.CountAsync(c => c.CreatedAt < lateBefore, ct),
            await all.CountAsync(c => c.Status == CargoStatuses.Delivered && c.DeliveredAt >= todayUtc, ct));
    }

    private async Task<(int, int, int, int)> FreightAsync(string mode, int? merchantId, DateTime nowUtc, DateTime todayUtc, CancellationToken ct)
    {
        var all = db.Shipments.AsNoTracking().Where(s => s.Mode == mode && (merchantId == null || s.MerchantId == merchantId));
        var open = all.Where(s => FreightOpen.Contains(s.Status));
        var late = await open.CountAsync(s => s.ShipmentMilestones.Any(m => m.Status == MilestoneStatus.Planned && m.PlannedAt != null && m.PlannedAt < nowUtc), ct);
        var done = await all.CountAsync(s => s.Status == ShipmentStatuses.Delivered
            && s.ShipmentMilestones.Any(m => m.MilestoneTemplate.Code == "DLV" && m.ActualAt >= todayUtc), ct);
        return (await open.CountAsync(ct), await open.CountAsync(s => s.Status == ShipmentStatuses.InTransit, ct), late, done);
    }

    private async Task<IReadOnlyList<AttentionItem>> AttentionAsync(int? merchantId, IReadOnlyList<string> modes, DateTime nowLocal, DateTime nowUtc, CancellationToken ct)
    {
        var list = new List<AttentionItem>();
        if (modes.Contains(OpsModes.Courier))
        {
            var late = await db.Orders.AsNoTracking()
                .Where(o => (merchantId == null || o.MerchantId == merchantId) && !CourierClosed.Contains(o.OrderStatus.Code)
                            && o.PromisedAt != null && o.PromisedAt < nowLocal)
                .OrderBy(o => o.PromisedAt).Take(3)
                .Select(o => new
                {
                    o.OrderId, OrderNo = o.FoodOrder != null ? o.FoodOrder.TrackingNo : o.OrderNo, o.PromisedAt, Zone = o.DeliveryAddress.Zone.ZoneName,
                    Courier = o.Deliveries.Where(d => d.Courier != null).Select(d => d.Courier!.FullName).FirstOrDefault()
                }).ToListAsync(ct);
            foreach (var o in late)
                list.Add(new AttentionItem(OpsModes.Courier, "late", "attn.order_late", [o.OrderNo],
                    o.Courier is null ? "attn.order_late_sub_nocourier" : "attn.order_late_sub", [o.Courier ?? "", o.Zone, o.PromisedAt!.Value.ToString("HH:mm")],
                    "attn.open_order", $"/Orders/Details/{o.OrderId}"));

            var pending = await db.DeliveryRescheduleRequests.AsNoTracking()
                .Where(r => r.Status == "Pending" && (merchantId == null || r.Order.MerchantId == merchantId))
                .Select(r => r.CreatedAt).ToListAsync(ct);
            if (pending.Count > 0)
                list.Add(new AttentionItem(OpsModes.Courier, "wait", "attn.reschedule", [pending.Count],
                    "attn.reschedule_sub", [TrTime.Local(pending.Min()).ToString("dd.MM HH:mm")], "attn.review", "/YenidenPlanlama"));
        }
        if (modes.Contains(OpsModes.Cargo))
        {
            var lateBefore = nowUtc - ModeReportService.CargoOnTime;
            var lateCargo = await db.CargoShipments.AsNoTracking()
                .CountAsync(c => (merchantId == null || c.MerchantId == merchantId) && c.Status != CargoStatuses.Delivered && c.CreatedAt < lateBefore, ct);
            if (lateCargo > 0)
                list.Add(new AttentionItem(OpsModes.Cargo, "late", "attn.cargo_late", [lateCargo], "attn.cargo_late_sub", [], "attn.open_cargo", "/Kargo"));
        }
        if (modes.Contains(OpsModes.Air))
        {
            var awbs = await db.Shipments.AsNoTracking()
                .Where(s => s.Mode == TransportModes.Air && (merchantId == null || s.MerchantId == merchantId) && FreightOpen.Contains(s.Status)
                            && s.ShipmentMilestones.Any(m => m.MilestoneTemplate.Code == "MAN" && m.Status == MilestoneStatus.Planned)
                            && s.ShipmentMilestones.Any(m => m.MilestoneTemplate.Code == "RCS" && m.Status == MilestoneStatus.Actual))
                .OrderBy(s => s.CreatedAt).Take(3)
                .Select(s => new { s.ReferenceNo, Origin = s.OriginLocation.Code }).ToListAsync(ct);
            foreach (var a in awbs)
                list.Add(new AttentionItem(OpsModes.Air, "wait", "attn.awb_manifest", [a.ReferenceNo], "attn.awb_manifest_sub", [a.Origin],
                    "attn.approve_manifest", "/Hava?ref=" + Uri.EscapeDataString(a.ReferenceNo)));
        }
        var since = nowUtc.AddDays(-7);
        var failed = await db.WebhookDeliveries.AsNoTracking()
            .Where(w => !w.Success && w.Attempts > 0 && (merchantId == null || w.WebhookEndpoint.MerchantId == merchantId))
            .Select(w => w.CreatedAt).ToListAsync(ct);
        failed = failed.Where(c => c >= TrTime.Local(since)).ToList();
        if (failed.Count > 0)
            list.Add(new AttentionItem("api", "late", "attn.webhook_failed", [failed.Count], "attn.webhook_failed_sub", [failed.Max().ToString("dd.MM HH:mm")],
                "attn.see_logs", merchantId is > 0 ? "/Entegrasyonum" : "/ApiKeys"));
        return list;
    }

    private async Task<IReadOnlyList<FeedItem>> FeedAsync(int? merchantId, IReadOnlyList<string> modes, CancellationToken ct)
    {
        var items = new List<FeedItem>();
        if (modes.Contains(OpsModes.Courier))
        {
            var rows = await db.DeliveryEvents.AsNoTracking()
                .Where(e => (merchantId == null || e.Delivery.Order.MerchantId == merchantId) && e.Delivery.Order.FoodOrder == null)
                .OrderByDescending(e => e.CreatedAt).ThenByDescending(e => e.DeliveryEventId).Take(FeedSize)
                .Select(e => new { e.CreatedAt, e.NewStatus, e.Delivery.Order.OrderNo, e.Delivery.OrderId, Zone = e.Delivery.Order.DeliveryAddress.Zone.ZoneName })
                .ToListAsync(ct);
            items.AddRange(rows.Select(r => new FeedItem(r.CreatedAt, OpsModes.Courier, r.OrderNo, r.NewStatus, DeliveryStatuses.DisplayName(r.NewStatus), r.Zone,
                ChipOf(r.NewStatus == DeliveryStatuses.Delivered, r.NewStatus is DeliveryStatuses.Failed or DeliveryStatuses.Cancelled or DeliveryStatuses.Returned,
                    r.NewStatus is DeliveryStatuses.Created), $"/Orders/Details/{r.OrderId}")));
        }
        if (modes.Contains(FoodMode))
        {
            // Yemek: bağlı kurye siparişinin hareketleri, YM numarası ve restoranla. Paketlendi adımı yemekte ayrı görünmez.
            var rows = await db.DeliveryEvents.AsNoTracking()
                .Where(e => e.Delivery.Order.FoodOrder != null && e.NewStatus != DeliveryStatuses.Packed
                            && (merchantId == null || e.Delivery.Order.MerchantId == merchantId))
                .OrderByDescending(e => e.CreatedAt).ThenByDescending(e => e.DeliveryEventId).Take(FeedSize)
                .Select(e => new { e.CreatedAt, e.NewStatus, e.Delivery.Order.FoodOrder!.TrackingNo, e.Delivery.Order.FoodOrder.Restaurant.RestaurantName,
                    District = e.Delivery.Order.FoodOrder.FoodNeighborhood.FoodDistrict.DistrictName })
                .ToListAsync(ct);
            items.AddRange(rows.Select(r => new FeedItem(r.CreatedAt, FoodMode, r.TrackingNo, r.NewStatus, DeliveryStatuses.DisplayName(r.NewStatus),
                $"{r.RestaurantName}, {r.District}",
                ChipOf(r.NewStatus == DeliveryStatuses.Delivered, r.NewStatus is DeliveryStatuses.Failed or DeliveryStatuses.Cancelled,
                    r.NewStatus is DeliveryStatuses.Created), "/Yemek?no=" + Uri.EscapeDataString(r.TrackingNo))));
        }
        if (modes.Contains(OpsModes.Cargo))
        {
            var rows = await db.CargoEvents.AsNoTracking()
                .Where(e => merchantId == null || e.CargoShipment.MerchantId == merchantId)
                .OrderByDescending(e => e.CreatedAt).ThenByDescending(e => e.CargoEventId).Take(FeedSize)
                .Select(e => new { e.CreatedAt, e.Status, e.CargoShipment.TrackingNo, Hub = e.CargoHub == null ? null : e.CargoHub.HubName })
                .ToListAsync(ct);
            items.AddRange(rows.Select(r => new FeedItem(TrTime.Local(r.CreatedAt), OpsModes.Cargo, r.TrackingNo, r.Status, CargoStatuses.Label(r.Status), r.Hub,
                ChipOf(r.Status == CargoStatuses.Delivered, r.Status == CargoStatuses.DeliveryFailed, r.Status == CargoStatuses.Accepted),
                "/Kargo?no=" + Uri.EscapeDataString(r.TrackingNo))));
        }
        foreach (var mode in modes.Where(TransportModes.IsValid))
        {
            var rows = await db.ShipmentMilestones.AsNoTracking()
                .Where(m => m.Shipment.Mode == mode && m.ActualAt != null && (merchantId == null || m.Shipment.MerchantId == merchantId))
                .OrderByDescending(m => m.ActualAt).ThenByDescending(m => m.ShipmentMilestoneId).Take(FeedSize)
                .Select(m => new { m.ActualAt, m.MilestoneTemplate.NameTr, m.MilestoneTemplate.Code, m.MilestoneTemplate.Seq, m.Shipment.ReferenceNo,
                    Place = m.Location != null ? m.Location.LocationName : m.Shipment.OriginLocation.LocationName })
                .ToListAsync(ct);
            items.AddRange(rows.Select(r => new FeedItem(TrTime.Local(r.ActualAt!.Value), mode, r.ReferenceNo, r.Code, r.NameTr, r.Place,
                ChipOf(r.Code == "DLV", false, r.Seq == 1), KuryeOps.Web.Controllers.FreightController.PathOf(mode) + "?ref=" + Uri.EscapeDataString(r.ReferenceNo))));
        }
        return items.OrderByDescending(i => i.AtLocal).Take(FeedSize).ToList();
    }

    private static string ChipOf(bool done, bool problem, bool created) => done ? "ok" : problem ? "late" : created ? "nw" : "mv";
}
