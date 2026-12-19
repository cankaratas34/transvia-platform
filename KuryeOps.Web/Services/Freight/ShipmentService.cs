using System.Security.Cryptography;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Billing;
using KuryeOps.Web.Services.Orders;
using KuryeOps.Web.Services.Webhooks;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Freight;

/// <summary>
/// Yük sevkiyatlarının tek giriş noktası (panel ekranları, API, otomatik kilometre taşı servisi aynı yolu kullanır).
/// Kilometre taşı yazımı tek SaveChanges'tir: satır, sevkiyatın sırası ve yan etkiler (ayak saatleri, belge) birlikte.
/// Eşzamanlılık: Shipments.CurrentMilestoneSeq ve ShipmentMilestones.Status belirteçtir; iki sekme aynı taşı aynı anda
/// yazarsa biri kazanır, diğeri Conflict alır. Webhook ve bildirim kaydı izler; hataları kaydı geri almaz.
/// </summary>
public sealed class ShipmentService(
    KuryeOpsDbContext db,
    IFeatureGate features,
    IQuotaService quota,
    IWebhookDispatcher webhooks,
    TimeProvider clock,
    ILogger<ShipmentService> logger,
    IShipmentEvents? events = null) : IShipmentService
{
    public const string MilestoneRecordedEvent = "shipment.milestone.recorded";
    public const string CreatedEvent = "shipment.created";

    private DateTime UtcNow()
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond));
    }

    public async Task<Shipment> CreateAsync(CreateShipmentRequest r, int merchantId, CancellationToken ct = default)
    {
        if (!TransportModes.IsValid(r.Mode))
            throw new FreightValidationException(FreightErrors.Validation, "Taşıma modu 'sea', 'air' ya da 'rail' olmalı.");
        if (!await features.IsEnabledAsync(merchantId, Features.ForMode(r.Mode), ct))
            throw new FreightValidationException(FreightErrors.ModeNotInPlan, FeatureGate.UpgradeMessage(Features.ForMode(r.Mode)));

        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(r.Shipper)) errors.Add("Gönderici zorunlu.");
        if (string.IsNullOrWhiteSpace(r.Consignee)) errors.Add("Alıcı zorunlu.");
        if (string.IsNullOrWhiteSpace(r.CargoDescription)) errors.Add("Yük tanımı zorunlu.");
        if (r.Pieces <= 0) errors.Add("Kap adedi 0'dan büyük olmalı.");
        if (r.WeightKg <= 0) errors.Add("Ağırlık 0'dan büyük olmalı.");
        if (r.FreeDays is < 0 or > 60) errors.Add("Serbest gün 0 ile 60 arasında olmalı.");

        var codes = new[] { r.OriginCode }.Concat(r.ViaCodes ?? []).Append(r.DestinationCode)
            .Select(c => (c ?? "").Trim().ToUpperInvariant()).ToList();
        var locations = await db.Locations.Where(l => codes.Contains(l.Code)).ToDictionaryAsync(l => l.Code, ct);
        foreach (var c in codes.Distinct().Where(c => !locations.ContainsKey(c)))
            errors.Add(c.Length == 0 ? "Çıkış ve varış noktası zorunlu." : $"Bilinmeyen konum kodu: {c}.");
        if (codes.Count >= 2 && codes[0] == codes[^1]) errors.Add("Çıkış ve varış noktası aynı olamaz.");
        if (errors.Count == 0)
        {
            var allowed = AllowedKinds(r.Mode);
            foreach (var c in new[] { codes[0], codes[^1] }.Where(c => !allowed.Contains(locations[c].Kind)))
                errors.Add($"{c} bu taşıma modu için uygun bir nokta değil.");
        }

        TransportUnit? unit = null;
        if (!string.IsNullOrWhiteSpace(r.TransportUnitRef))
        {
            // Başka firmanın eklediği taşıt seçilemez (TUR3 madde 11); ortak taşıtlar (MerchantId boş) herkese açık.
            unit = await db.TransportUnits.FirstOrDefaultAsync(u => u.Ref == r.TransportUnitRef && u.Mode == r.Mode
                && (u.MerchantId == null || u.MerchantId == merchantId), ct);
            if (unit is null) errors.Add($"Taşıt bulunamadı: {r.TransportUnitRef}.");
        }
        if (errors.Count > 0) throw new FreightValidationException(FreightErrors.Validation, string.Join(" ", errors));

        var reference = string.IsNullOrWhiteSpace(r.ReferenceNo) ? await NewReferenceAsync(r.Mode, ct) : r.ReferenceNo.Trim();
        if (await db.Shipments.AnyAsync(s => s.ReferenceNo == reference, ct))
            throw new FreightValidationException(FreightErrors.Duplicate, $"{reference} referanslı sevkiyat zaten var.");

        var now = UtcNow();
        var shipment = new Shipment
        {
            MerchantId = merchantId,
            Mode = r.Mode,
            ReferenceNo = reference,
            TrackingToken = TrackingTokens.New(),
            OriginLocationId = locations[codes[0]].LocationId,
            DestinationLocationId = locations[codes[^1]].LocationId,
            CarrierId = unit?.CarrierId,
            TransportUnitId = unit?.TransportUnitId,
            Shipper = r.Shipper.Trim(),
            Consignee = r.Consignee.Trim(),
            CargoDescription = r.CargoDescription.Trim(),
            Pieces = r.Pieces,
            WeightKg = r.WeightKg,
            FreeDays = r.FreeDays,
            CurrentMilestoneSeq = 0,
            Status = ShipmentStatuses.Booked,
            InternalNote = r.InternalNote,
            ExternalRef = r.ExternalRef,
            CreatedAt = now,
            RowVersion = new byte[8]
        };

        for (var i = 1; i < codes.Count; i++)
            shipment.ShipmentLegs.Add(new ShipmentLeg
            {
                Seq = i,
                FromLocationId = locations[codes[i - 1]].LocationId,
                ToLocationId = locations[codes[i]].LocationId,
                TransportUnitId = unit?.TransportUnitId,
                PlannedDeparture = i == 1 ? r.PlannedDepartureUtc : null
            });

        AddEquipmentAndDocuments(shipment, r, reference, now);

        var onRoute = codes.ToHashSet();
        var templates = await db.MilestoneTemplates.Where(t => t.Mode == r.Mode).OrderBy(t => t.Seq).ToListAsync(ct);
        foreach (var t in templates)
            shipment.ShipmentMilestones.Add(new ShipmentMilestone
            {
                MilestoneTemplateId = t.MilestoneTemplateId,
                MilestoneTemplate = t,
                // Rotada olmayan ara liman / sınır çağrısı hiç gerçekleşmeyecek: sırayı tıkamasın diye baştan atlanır.
                Status = t.AutoLocationCode is { } loc && !onRoute.Contains(loc) ? MilestoneStatus.Skipped : MilestoneStatus.Planned
            });

        db.Shipments.Add(shipment);
        await db.SaveChangesAsync(ct);

        await quota.CountOrderAsync(merchantId, ct);   // her sevkiyat kotada 1 sipariş
        await SafeAsync(() => webhooks.EnqueueShipmentAsync(shipment.ShipmentId, CreatedEvent, null, ct), shipment.ShipmentId);
        if (events is not null) await SafeAsync(() => events.ShipmentChangedAsync(shipment, ct), shipment.ShipmentId);
        return shipment;
    }

    public async Task<MilestoneResult> RecordMilestoneAsync(int shipmentId, string code, MilestoneSource source, string actorRole, string? userId,
        string? note, DateTime? atUtc, CancellationToken ct = default)
    {
        var shipment = await db.Shipments.FirstOrDefaultAsync(s => s.ShipmentId == shipmentId, ct);
        if (shipment is null) return MilestoneResult.NotFound;

        var rows = await db.ShipmentMilestones.Include(m => m.MilestoneTemplate)
            .Where(m => m.ShipmentId == shipmentId).ToListAsync(ct);
        var target = rows.FirstOrDefault(m => string.Equals(m.MilestoneTemplate.Code, code, StringComparison.OrdinalIgnoreCase));
        if (target is null) return MilestoneResult.UnknownCode;
        if (!MilestoneEngine.CanRecord(source, actorRole, target.MilestoneTemplate.Source)) return MilestoneResult.NotAllowed;
        if (MilestoneEngine.Check(target, rows) is { } refused) return refused;

        var now = UtcNow();
        var at = atUtc is { } given && given <= now ? DateTime.SpecifyKind(given, DateTimeKind.Utc) : now;
        var t = target.MilestoneTemplate;

        target.Status = MilestoneStatus.Actual;
        target.ActualAt = at;
        target.Source = source.ToString();
        target.RecordedByUserId = userId;
        target.Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim()[..Math.Min(300, note.Trim().Length)];
        shipment.CurrentMilestoneSeq = t.Seq;

        Location? place = null;
        if (t.AutoLocationCode is { } locCode)
            place = await db.Locations.FirstOrDefaultAsync(l => l.Code == locCode, ct);
        else if (t.Effect == nameof(MilestoneEffect.Arrive))
            place = await db.Locations.FirstOrDefaultAsync(l => l.LocationId == shipment.DestinationLocationId, ct);
        target.LocationId = place?.LocationId;

        await ApplyEffectAsync(shipment, t, place, at, ct);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            logger.LogInformation("Sevkiyat {ShipmentId} kilometre taşı {Code}: eşzamanlı güncelleme, ikinci istek reddedildi.", shipmentId, code);
            return MilestoneResult.Conflict;
        }
        catch (DbUpdateException ex)
        {
            logger.LogWarning(ex, "Sevkiyat {ShipmentId} kilometre taşı {Code} yazılamadı.", shipmentId, code);
            return MilestoneResult.Conflict;
        }

        await SafeAsync(() => webhooks.EnqueueShipmentAsync(shipmentId, MilestoneRecordedEvent, t.Code, ct), shipmentId);
        await SafeAsync(() => NotifyAsync(shipment, t, ct), shipmentId);
        if (events is not null) await SafeAsync(() => events.ShipmentChangedAsync(shipment, ct), shipmentId);
        return MilestoneResult.Recorded;
    }

    public async Task<(MilestoneResult Result, string? Code)> UndoLastAsync(int shipmentId, string actorRole, CancellationToken ct = default)
    {
        if (!MilestoneEngine.CanMarkInPanel(actorRole)) return (MilestoneResult.NotAllowed, null);
        var shipment = await db.Shipments.FirstOrDefaultAsync(s => s.ShipmentId == shipmentId, ct);
        if (shipment is null) return (MilestoneResult.NotFound, null);
        var rows = await db.ShipmentMilestones.Include(m => m.MilestoneTemplate).Where(m => m.ShipmentId == shipmentId).ToListAsync(ct);
        var last = rows.Where(m => m.Status == MilestoneStatus.Actual).MaxBy(m => m.MilestoneTemplate.Seq);
        if (last is null) return (MilestoneResult.UnknownCode, null);
        // Teslim edildi kilitler; otomatik (konumdan) gelen taş elle geri alınmaz.
        if (shipment.Status == ShipmentStatuses.Delivered || last.MilestoneTemplate.Effect == nameof(MilestoneEffect.Deliver)
            || last.Source != nameof(MilestoneSource.Manual) || last.MilestoneTemplate.Effect == nameof(MilestoneEffect.Reconsign))
            return (MilestoneResult.NotAllowed, last.MilestoneTemplate.Code);

        last.Status = MilestoneStatus.Planned;
        last.ActualAt = null;
        last.RecordedByUserId = null;
        last.Note = null;
        var remaining = rows.Where(m => m.Status == MilestoneStatus.Actual).Select(m => m.MilestoneTemplate).ToList();
        shipment.CurrentMilestoneSeq = remaining.Count == 0 ? 0 : remaining.Max(t => t.Seq);
        shipment.Status = remaining.Any(t => t.Effect == nameof(MilestoneEffect.Arrive)) ? ShipmentStatuses.Arrived
            : remaining.Any(t => t.Effect == nameof(MilestoneEffect.Depart)) ? ShipmentStatuses.InTransit : ShipmentStatuses.Booked;
        if (last.MilestoneTemplate.Effect == nameof(MilestoneEffect.Depart))
            foreach (var leg in db.ShipmentLegs.Where(l => l.ShipmentId == shipmentId && l.Seq == 1)) leg.ActualDeparture = null;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return (MilestoneResult.Conflict, last.MilestoneTemplate.Code); }
        if (events is not null) await SafeAsync(() => events.ShipmentChangedAsync(shipment, ct), shipmentId);
        return (MilestoneResult.Recorded, last.MilestoneTemplate.Code);
    }

    public async Task<bool> SetLegTimesAsync(int shipmentId, int seq, DateTime? arrivalUtc, DateTime? departureUtc, CancellationToken ct = default)
    {
        var now = UtcNow();
        if (arrivalUtc > now || departureUtc > now || (arrivalUtc is { } a && departureUtc is { } d && d < a)) return false;
        var legs = await db.ShipmentLegs.Where(l => l.ShipmentId == shipmentId).OrderBy(l => l.Seq).ToListAsync(ct);
        // Durak = bir ayağın varış noktası: varış o ayağa, ayrılış sonraki ayağa yazılır.
        var leg = legs.FirstOrDefault(l => l.Seq == seq);
        var next = legs.FirstOrDefault(l => l.Seq == seq + 1);
        if (leg is null || next is null) return false;
        leg.ActualArrival = arrivalUtc is { } aa ? DateTime.SpecifyKind(aa, DateTimeKind.Utc) : null;
        next.ActualDeparture = departureUtc is { } dd ? DateTime.SpecifyKind(dd, DateTimeKind.Utc) : null;
        await db.SaveChangesAsync(ct);
        return true;
    }

    private async Task ApplyEffectAsync(Shipment s, MilestoneTemplate t, Location? place, DateTime at, CancellationToken ct)
    {
        var legs = await db.ShipmentLegs.Where(l => l.ShipmentId == s.ShipmentId).OrderBy(l => l.Seq).ToListAsync(ct);

        // Ara nokta (liman çağrısı, sınır): o noktaya varan ayak bitti, sonraki başladı.
        if (place is not null && t.Effect != nameof(MilestoneEffect.Arrive))
        {
            var leg = legs.FirstOrDefault(l => l.ToLocationId == place.LocationId);
            if (leg is not null)
            {
                leg.ActualArrival ??= at;
                var next = legs.FirstOrDefault(l => l.Seq == leg.Seq + 1);
                if (next is not null) next.ActualDeparture ??= at;
            }
        }

        switch (Enum.TryParse<MilestoneEffect>(t.Effect, out var e) ? e : MilestoneEffect.None)
        {
            case MilestoneEffect.Depart:
                s.Status = ShipmentStatuses.InTransit;
                if (legs.FirstOrDefault() is { } first) first.ActualDeparture ??= at;
                break;
            case MilestoneEffect.Arrive:
                s.Status = ShipmentStatuses.Arrived;
                if (legs.LastOrDefault() is { } last) last.ActualArrival ??= at;
                break;
            case MilestoneEffect.Deliver:
                s.Status = ShipmentStatuses.Delivered;
                break;
            case MilestoneEffect.Reconsign:
                // CIM senetleri tarihçeye alınır, her vagon için SMGS senedi düzenlenir.
                var cims = await db.ShipmentDocuments.Where(d => d.ShipmentId == s.ShipmentId && d.Kind == "CIM" && d.SupersededAt == null).ToListAsync(ct);
                foreach (var d in cims)
                {
                    d.SupersededAt = at;
                    db.ShipmentDocuments.Add(new ShipmentDocument
                    {
                        ShipmentId = s.ShipmentId,
                        Kind = "SMGS",
                        Number = d.Number.StartsWith("CIM", StringComparison.Ordinal) ? "SMGS" + d.Number[3..] : "SMGS " + d.Number,
                        ShipmentEquipmentId = d.ShipmentEquipmentId,
                        IssuedAt = at
                    });
                }
                break;
        }
    }

    private static void AddEquipmentAndDocuments(Shipment s, CreateShipmentRequest r, string reference, DateTime now)
    {
        switch (r.Mode)
        {
            case TransportModes.Rail:
                var wagons = r.Wagons is { Count: > 0 } ? r.Wagons : [r.EquipmentNumber ?? $"{reference}-V1"];
                var i = 0;
                foreach (var w in wagons.Where(w => !string.IsNullOrWhiteSpace(w)))
                {
                    i++;
                    var eq = new ShipmentEquipment { Kind = r.EquipmentKind is "Platform" ? "Platform" : "Wagon", Number = w.Trim() };
                    s.ShipmentEquipments.Add(eq);
                    s.ShipmentDocuments.Add(new ShipmentDocument { Kind = "CIM", Number = $"CIM {reference}-{i:00}", ShipmentEquipment = eq, IssuedAt = now });
                }
                break;
            case TransportModes.Air:
                if (!string.IsNullOrWhiteSpace(r.EquipmentNumber))
                    s.ShipmentEquipments.Add(new ShipmentEquipment { Kind = "ULD", Number = r.EquipmentNumber.Trim(), WeightKg = r.WeightKg });
                s.ShipmentDocuments.Add(new ShipmentDocument { Kind = "AWB", Number = r.DocumentNumber?.Trim() is { Length: > 0 } awb ? awb : reference, IssuedAt = now });
                break;
            default:
                var kind = r.EquipmentKind is "Container20" ? "Container20" : "Container40HC";
                if (!string.IsNullOrWhiteSpace(r.EquipmentNumber))
                    s.ShipmentEquipments.Add(new ShipmentEquipment { Kind = kind, Number = r.EquipmentNumber.Trim(), WeightKg = r.WeightKg });
                s.ShipmentDocuments.Add(new ShipmentDocument { Kind = "HBL", Number = r.DocumentNumber?.Trim() is { Length: > 0 } hbl ? hbl : "HBL-" + reference, IssuedAt = now });
                break;
        }
    }

    public static string[] AllowedKinds(string mode) => mode switch
    {
        TransportModes.Sea => ["Port"],
        TransportModes.Air => ["Airport"],
        TransportModes.Rail => ["Station", "Border"],
        _ => []
    };

    /// <summary>Tahmin edilemez ama okunur referans: deniz BKG-yy-#####, hava AWB 235-#### #### (mod 7 denetim haneli), demiryolu BT-####.</summary>
    private async Task<string> NewReferenceAsync(string mode, CancellationToken ct)
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var candidate = mode switch
            {
                TransportModes.Air => Awb(),
                TransportModes.Rail => $"BT-{RandomNumberGenerator.GetInt32(1000, 10000)}",
                _ => $"BKG-{clock.GetUtcNow():yy}-{RandomNumberGenerator.GetInt32(10000, 100000)}"
            };
            if (!await db.Shipments.AnyAsync(s => s.ReferenceNo == candidate, ct)) return candidate;
        }
        throw new InvalidOperationException("Benzersiz sevkiyat referansı üretilemedi.");

        static string Awb()
        {
            var serial = RandomNumberGenerator.GetInt32(1_000_000, 10_000_000);
            var check = serial % 7;
            var s = $"{serial}{check}";
            return $"235-{s[..4]} {s[4..]}";
        }
    }

    private async Task NotifyAsync(Shipment s, MilestoneTemplate t, CancellationToken ct)
    {
        db.Notifications.Add(new Notification
        {
            OrderId = null,
            Channel = "InApp",
            Title = $"{s.ReferenceNo}: {t.NameTr}",
            Body = $"{TransportModes.Label(s.Mode)} sevkiyatı {s.ReferenceNo} için \"{t.NameTr}\" işaretlendi.",
            DeliveryStatus = "Simüle",
            CreatedAt = TrTime.Now(clock)
        });
        await db.SaveChangesAsync(ct);
    }

    private async Task SafeAsync(Func<Task> action, int shipmentId)
    {
        try { await action(); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Sevkiyat {ShipmentId} yan etkisi (webhook/bildirim/canlı) yazılamadı.", shipmentId);
        }
    }
}

/// <summary>Sevkiyat değişince canlı ekranlara dürtü (SignalR). Uygulaması Task 4'te; testlerde yok.</summary>
public interface IShipmentEvents
{
    Task ShipmentChangedAsync(Shipment shipment, CancellationToken ct = default);
}
