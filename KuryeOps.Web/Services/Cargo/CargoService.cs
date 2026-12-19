using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Orders;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Cargo;

/// <summary>
/// Kargo durumları (PTT / Sürat mantığı). Ana sıra: Kabul edildi → Şubede → Aktarma merkezine yolda → Aktarma merkezinde →
/// Dağıtım şubesinde → Dağıtıma çıktı → Teslim edildi. Alternatif: Dağıtıma çıktı → Teslim edilemedi → Şubede bekliyor → Dağıtıma çıktı.
/// </summary>
public static class CargoStatuses
{
    public const string Accepted = "Accepted";
    public const string AtBranch = "AtBranch";
    public const string ToTransfer = "ToTransfer";
    public const string AtTransfer = "AtTransfer";
    public const string AtDistribution = "AtDistribution";
    public const string OutForDelivery = "OutForDelivery";
    public const string Delivered = "Delivered";
    public const string DeliveryFailed = "DeliveryFailed";
    public const string HeldAtBranch = "HeldAtBranch";

    /// <summary>Takip sayfasında gösterilen ana adımlar.</summary>
    public static readonly string[] Steps = [Accepted, AtBranch, ToTransfer, AtTransfer, AtDistribution, OutForDelivery, Delivered];

    public static readonly string[] All = [.. Steps, DeliveryFailed, HeldAtBranch];

    /// <summary>Kargocunun işleyebildiği durumlar; geri kalanını şube operatörü işler.</summary>
    public static readonly string[] CourierStatuses = [OutForDelivery, Delivered, DeliveryFailed];

    public static bool IsValid(string? s) => s is not null && All.Contains(s);

    public static string Label(string s) => s switch
    {
        Accepted => "Kabul edildi",
        AtBranch => "Şubede",
        ToTransfer => "Aktarma merkezine yolda",
        AtTransfer => "Aktarma merkezinde",
        AtDistribution => "Dağıtım şubesinde",
        OutForDelivery => "Dağıtıma çıktı",
        Delivered => "Teslim edildi",
        DeliveryFailed => "Teslim edilemedi",
        HeldAtBranch => "Şubede bekliyor",
        _ => s
    };

    /// <summary>Bu durumdan geçilebilecek durumlar.</summary>
    public static IReadOnlyList<string> Next(string s) => s switch
    {
        Accepted => [AtBranch],
        AtBranch => [ToTransfer],
        ToTransfer => [AtTransfer],
        AtTransfer => [AtDistribution],
        AtDistribution => [OutForDelivery],
        OutForDelivery => [Delivered, DeliveryFailed],
        DeliveryFailed => [HeldAtBranch],
        HeldAtBranch => [OutForDelivery],
        _ => []
    };

    public static bool IsOpen(string s) => s != Delivered;

    /// <summary>Takip adımında "tamamlandı" sayılan ana adım sayısı.</summary>
    public static int StepIndex(string s) => s switch
    {
        DeliveryFailed or HeldAtBranch => Array.IndexOf(Steps, AtDistribution),
        _ => Array.IndexOf(Steps, s)
    };
}

/// <summary>İsteği yapanın kapsamı: rol, firma (MerchantStaff / firmaya bağlı operatör), kargocu kullanıcı kimliği.</summary>
public sealed record CargoScope(string ActorRole, int? MerchantId, string? CourierUserId)
{
    public bool IsCourier => ActorRole == Roles.CargoCourier;
    /// <summary>TUR3 madde 8: firma kullanıcısı kendi kargolarını ilerletir (liste ve kayıt sorguları firmaya göre süzülür).</summary>
    public bool CanOperate => ActorRole is Roles.Admin or Roles.CargoOperator or Roles.MerchantStaff;

    public static CargoScope? For(ClaimsPrincipal user)
    {
        int? merchant = int.TryParse(user.FindFirst(AppClaims.MerchantId)?.Value, out var m) ? m : null;
        if (user.IsInRole(Roles.Admin)) return new(Roles.Admin, null, null);
        if (user.IsInRole(Roles.CargoOperator)) return new(Roles.CargoOperator, merchant, null);
        if (user.IsInRole(Roles.MerchantStaff)) return new(Roles.MerchantStaff, merchant ?? 0, null);
        if (user.IsInRole(Roles.CargoCourier)) return new(Roles.CargoCourier, merchant, user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "");
        return null;
    }
}

public sealed record CreateCargoRequest(string SenderName, string? SenderPhone, string RecipientName, string? RecipientPhone,
    string District, string Neighbourhood, string AddressLine, decimal WeightKg, decimal Desi, string OriginHubCode,
    decimal? Lat = null, decimal? Lon = null, int? VehicleId = null);

public sealed record CargoCreated(int CargoShipmentId, string TrackingNo, string TrackingToken, string? ZoneName, string? CourierName);

public enum CargoResult { Recorded, AlreadyInStatus, OutOfOrder, NotAllowed, NotFound, UnknownStatus, Conflict }

public sealed record CargoAdvance(CargoResult Result, string Message);

public sealed class CargoFilter
{
    public string? Status { get; set; }
    public int? ZoneId { get; set; }
    public string? Query { get; set; }
}

public sealed record CargoListItem(int CargoShipmentId, string TrackingNo, string RecipientName, string District, string Neighbourhood,
    string Status, string StatusLabel, string? ZoneName, string? CourierName, decimal WeightKg, decimal Desi, DateTime CreatedAt, string? MerchantName);

public sealed record CargoEventRow(DateTime At, string Status, string Label, string? HubName, string? Note, string ActorRole);

public sealed record CargoDetail(CargoListItem Item, string SenderName, string? SenderPhone, string? RecipientPhone, string AddressLine,
    decimal Lat, decimal Lon, string OriginHub, string TrackingToken, IReadOnlyList<CargoEventRow> Events, IReadOnlyList<string> NextStatuses);

public sealed record CargoHubPin(int Id, string Code, string Name, string Kind, string KindLabel, string District, string Address,
    string? Phone, string? Hours, int? Capacity, double Lat, double Lon, int OpenShipments);

public sealed record CargoPin(int Id, string TrackingNo, string Status, string StatusLabel, double Lat, double Lon, string? ZoneName);

public sealed record CargoMap(IReadOnlyList<CargoHubPin> Hubs, IReadOnlyList<CargoPin> Shipments);

public sealed record CargoRouteStop(int Seq, int CargoShipmentId, string TrackingNo, string RecipientName, string Neighbourhood, string AddressLine,
    string Status, string StatusLabel, double Lat, double Lon, IReadOnlyList<string> NextStatuses);

public sealed record CargoTrackingStep(string Label, bool Done, bool Current, DateTime? At);

/// <summary>Müşteri takip sayfasına giden dar görünüm: telefon, tam adres, gönderici yok.</summary>
public sealed record CargoTrackingView(string TrackingNo, string Status, string StatusLabel, string Neighbourhood, string District,
    IReadOnlyList<CargoTrackingStep> Steps, string? LastNote, DateTime UpdatedAt);

public interface ICargoService
{
    Task<CargoCreated> CreateAsync(CreateCargoRequest request, int merchantId, string? actor, CancellationToken ct = default);
    Task<IReadOnlyList<CargoListItem>> ListAsync(CargoScope scope, CargoFilter filter, CancellationToken ct = default);
    Task<CargoDetail?> GetAsync(int id, CargoScope scope, CancellationToken ct = default);
    Task<CargoAdvance> AdvanceAsync(int id, string status, CargoScope scope, string? actor, string? note, CancellationToken ct = default);
    Task<CargoMap> MapAsync(CargoScope scope, CancellationToken ct = default);
    Task<IReadOnlyList<CargoRouteStop>> CourierRouteAsync(CargoScope scope, CancellationToken ct = default);
    Task<CargoTrackingView?> TrackAsync(string token, CancellationToken ct = default);
    Task<IReadOnlyList<(int Id, string Name)>> ZonesAsync(CancellationToken ct = default);
    /// <summary>Kabul şubesi seçicisi: kapsamın görebildiği şubeler (<see cref="CargoVisibility"/>).</summary>
    Task<IReadOnlyList<(string Code, string Name)>> BranchesAsync(CargoScope scope, CancellationToken ct = default);
    Task<IReadOnlyList<CargoVehicleRow>> VehiclesAsync(CargoScope scope, CancellationToken ct = default);
    /// <summary>Kapsam dışındaki araç için null (sayfada 404).</summary>
    Task<CargoVehicleRow?> VehicleAsync(int id, CargoScope scope, CancellationToken ct = default);
    Task<IReadOnlyList<(string District, string Neighbourhood)>> AreasAsync(CancellationToken ct = default);
}

public sealed class CargoValidationException(string message) : Exception(message);

public sealed class CargoService(KuryeOpsDbContext db, TimeProvider clock) : ICargoService
{
    private static readonly CultureInfo Tr = CultureInfo.GetCultureInfo("tr-TR");
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    /// <summary>Türkçe büyük/küçük harf ve boşluktan bağımsız karşılaştırma anahtarı.</summary>
    public static string Key(string? s) => string.Join(' ', (s ?? "").Trim().ToLower(Tr).Split(' ', StringSplitOptions.RemoveEmptyEntries));

    public async Task<CargoCreated> CreateAsync(CreateCargoRequest r, int merchantId, string? actor, CancellationToken ct = default)
    {
        var hub = await db.CargoHubs.FirstOrDefaultAsync(h => h.Code == r.OriginHubCode && h.IsActive, ct)
                  ?? throw new CargoValidationException("Kabul şubesi bulunamadı.");
        var staff = new CargoScope(Roles.MerchantStaff, merchantId, null);
        if (!await (await CargoVisibility.HubsAsync(db, staff, ct)).AnyAsync(h => h.CargoHubId == hub.CargoHubId, ct))
            throw new CargoValidationException("Bu şube firmanızın sözleşmesinde yok.");
        if (r.VehicleId is { } vehicleId && !await CargoVisibility.Vehicles(db.CargoVehicles, staff).AnyAsync(v => v.CargoVehicleId == vehicleId, ct))
            throw new CargoValidationException("Bu araç firmanıza ait değil.");
        if (r.WeightKg <= 0 || r.Desi <= 0) throw new CargoValidationException("Ağırlık ve desi sıfırdan büyük olmalı.");

        // Otomatik bölge: alıcının ilçe + mahallesi (Türkçe harf duyarsız).
        var district = Key(r.District);
        var hood = Key(r.Neighbourhood);
        var area = (await db.DistributionZoneAreas.Include(a => a.DistributionZone).ToListAsync(ct))
            .FirstOrDefault(a => Key(a.District) == district && Key(a.Neighbourhood) == hood && a.DistributionZone.IsActive);

        string? courierId = null, courierName = null;
        if (area is not null)
        {
            var candidates = await db.CargoCourierZones.Where(c => c.DistributionZoneId == area.DistributionZoneId && c.IsActive).ToListAsync(ct);
            if (candidates.Count > 0)
            {
                var ids = candidates.Select(c => c.UserId).ToList();
                var load = await db.CargoShipments.Where(s => s.CourierUserId != null && ids.Contains(s.CourierUserId) && s.Status != CargoStatuses.Delivered)
                    .GroupBy(s => s.CourierUserId!).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
                var pick = candidates.OrderBy(c => load.GetValueOrDefault(c.UserId)).ThenBy(c => c.CargoCourierZoneId).First();
                courierId = pick.UserId;
                courierName = pick.CourierName;
            }
        }

        var now = Now;
        var shipment = new CargoShipment
        {
            MerchantId = merchantId,
            TrackingNo = await NewTrackingNoAsync(ct),
            TrackingToken = TrackingTokens.New(),
            SenderName = r.SenderName.Trim(), SenderPhone = Blank(r.SenderPhone),
            RecipientName = r.RecipientName.Trim(), RecipientPhone = Blank(r.RecipientPhone),
            District = r.District.Trim(), Neighbourhood = r.Neighbourhood.Trim(), AddressLine = r.AddressLine.Trim(),
            Lat = r.Lat ?? area?.CenterLat ?? hub.Lat, Lon = r.Lon ?? area?.CenterLon ?? hub.Lon,
            WeightKg = r.WeightKg, Desi = r.Desi, Status = CargoStatuses.Accepted, OriginHubId = hub.CargoHubId, CargoVehicleId = r.VehicleId,
            DistributionZoneId = area?.DistributionZoneId, CourierUserId = courierId,
            CreatedAt = now, UpdatedAt = now, RowVersion = new byte[8]
        };
        shipment.CargoEvents.Add(new CargoEvent
        {
            Status = CargoStatuses.Accepted, CargoHubId = hub.CargoHubId, ActorRole = Roles.CargoOperator, CreatedBy = actor, CreatedAt = now,
            Note = area is null ? "Alıcı mahallesi bir dağıtım bölgesine bağlı değil; bölge elle seçilmeli." : null
        });
        db.CargoShipments.Add(shipment);
        await db.SaveChangesAsync(ct);
        return new CargoCreated(shipment.CargoShipmentId, shipment.TrackingNo, shipment.TrackingToken, area?.DistributionZone.ZoneName, courierName);
    }

    private async Task<string> NewTrackingNoAsync(CancellationToken ct)
    {
        for (var i = 0; i < 20; i++)
        {
            var candidate = $"KG-{RandomNumberGenerator.GetInt32(100_000, 1_000_000)}";
            if (!await db.CargoShipments.AnyAsync(s => s.TrackingNo == candidate, ct)) return candidate;
        }
        throw new InvalidOperationException("Takip numarası üretilemedi.");
    }

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>Kapsama göre görünür kargolar: firma personeli kendi firmasını, kargocu yalnızca kendi bölgelerini.</summary>
    private IQueryable<CargoShipment> Visible(CargoScope scope)
    {
        var q = db.CargoShipments.AsQueryable();
        if (scope.MerchantId is { } m) q = q.Where(s => s.MerchantId == m);
        if (scope.IsCourier)
        {
            var zones = db.CargoCourierZones.Where(z => z.UserId == scope.CourierUserId && z.IsActive).Select(z => z.DistributionZoneId);
            q = q.Where(s => s.DistributionZoneId != null && zones.Contains(s.DistributionZoneId.Value));
        }
        return q;
    }

    private async Task<Dictionary<string, string>> CourierNamesAsync(CancellationToken ct) =>
        (await db.CargoCourierZones.Select(z => new { z.UserId, z.CourierName }).ToListAsync(ct))
            .GroupBy(x => x.UserId).ToDictionary(g => g.Key, g => g.First().CourierName);

    public async Task<IReadOnlyList<CargoListItem>> ListAsync(CargoScope scope, CargoFilter filter, CancellationToken ct = default)
    {
        var q = Visible(scope);
        if (CargoStatuses.IsValid(filter.Status)) q = q.Where(s => s.Status == filter.Status);
        if (filter.ZoneId is { } z) q = q.Where(s => s.DistributionZoneId == z);
        var rows = await q.Include(s => s.DistributionZone).Include(s => s.Merchant).OrderByDescending(s => s.CreatedAt).ThenByDescending(s => s.CargoShipmentId)
            .Take(500).ToListAsync(ct);
        if (!string.IsNullOrWhiteSpace(filter.Query))
        {
            var key = Key(filter.Query);
            rows = rows.Where(s => Key(s.TrackingNo).Contains(key) || Key(s.RecipientName).Contains(key) || Key(s.Neighbourhood).Contains(key)).ToList();
        }
        var names = await CourierNamesAsync(ct);
        return rows.Select(s => Item(s, names, scope)).ToList();
    }

    private static CargoListItem Item(CargoShipment s, Dictionary<string, string> names, CargoScope scope) =>
        new(s.CargoShipmentId, s.TrackingNo, s.RecipientName, s.District, s.Neighbourhood, s.Status, CargoStatuses.Label(s.Status),
            s.DistributionZone?.ZoneName, s.CourierUserId is { } c ? names.GetValueOrDefault(c) : null, s.WeightKg, s.Desi, s.CreatedAt,
            scope.MerchantId is null ? s.Merchant?.MerchantName : null);

    public async Task<CargoDetail?> GetAsync(int id, CargoScope scope, CancellationToken ct = default)
    {
        var s = await Visible(scope).Include(x => x.DistributionZone).Include(x => x.Merchant).Include(x => x.OriginHub)
            .FirstOrDefaultAsync(x => x.CargoShipmentId == id, ct);
        if (s is null) return null;
        var events = await db.CargoEvents.Where(e => e.CargoShipmentId == id).Include(e => e.CargoHub).OrderBy(e => e.CreatedAt).ThenBy(e => e.CargoEventId).ToListAsync(ct);
        var names = await CourierNamesAsync(ct);
        return new CargoDetail(Item(s, names, scope), s.SenderName, s.SenderPhone, s.RecipientPhone, s.AddressLine, s.Lat, s.Lon, s.OriginHub.HubName, s.TrackingToken,
            events.Select(e => new CargoEventRow(e.CreatedAt, e.Status, CargoStatuses.Label(e.Status), e.CargoHub?.HubName, e.Note, e.ActorRole)).ToList(),
            CargoStatuses.Next(s.Status).Where(n => Allowed(scope, n)).ToList());
    }

    private static bool Allowed(CargoScope scope, string status) =>
        scope.CanOperate || (scope.IsCourier && CargoStatuses.CourierStatuses.Contains(status));

    public async Task<CargoAdvance> AdvanceAsync(int id, string status, CargoScope scope, string? actor, string? note, CancellationToken ct = default)
    {
        if (!CargoStatuses.IsValid(status)) return new(CargoResult.UnknownStatus, "Bilinmeyen kargo durumu.");
        var s = await Visible(scope).Include(x => x.DistributionZone).FirstOrDefaultAsync(x => x.CargoShipmentId == id, ct);
        if (s is null) return new(CargoResult.NotFound, "Kargo bulunamadı.");
        if (!Allowed(scope, status)) return new(CargoResult.NotAllowed, scope.IsCourier
            ? "Kargocu yalnızca \"Dağıtıma çıktı\", \"Teslim edildi\" ve \"Teslim edilemedi\" durumlarını işleyebilir."
            : "Kargo durumunu yalnızca şube operatörü işleyebilir.");
        if (s.Status == status) return new(CargoResult.AlreadyInStatus, $"{s.TrackingNo} zaten \"{CargoStatuses.Label(status)}\".");
        if (!CargoStatuses.Next(s.Status).Contains(status))
            return new(CargoResult.OutOfOrder, $"\"{CargoStatuses.Label(s.Status)}\" durumundan \"{CargoStatuses.Label(status)}\" durumuna geçilemez.");

        var now = Now;
        s.Status = status;
        s.UpdatedAt = now;
        if (status == CargoStatuses.Delivered) s.DeliveredAt = now;
        db.CargoEvents.Add(new CargoEvent
        {
            CargoShipmentId = s.CargoShipmentId, Status = status, CargoHubId = await HubForAsync(s, status, ct), Note = Blank(note)?.Truncate(200),
            ActorRole = scope.ActorRole, CreatedBy = actor, CreatedAt = now
        });
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { return new(CargoResult.Conflict, "Kargo aynı anda başka biri tarafından güncellendi; sayfayı yenileyin."); }
        return new(CargoResult.Recorded, $"{s.TrackingNo}: {CargoStatuses.Label(status)}.");
    }

    /// <summary>Durumun gerçekleştiği nokta: kabul/şubede = kabul şubesi; aktarma = aktarma merkezi; dağıtım = bölgenin şubesi.</summary>
    private async Task<int?> HubForAsync(CargoShipment s, string status, CancellationToken ct) => status switch
    {
        CargoStatuses.Accepted or CargoStatuses.AtBranch => s.OriginHubId,
        CargoStatuses.AtTransfer => (await db.CargoHubs.Where(h => h.Kind == "Transfer" && h.IsActive).OrderBy(h => h.CargoHubId).FirstOrDefaultAsync(ct))?.CargoHubId,
        CargoStatuses.AtDistribution or CargoStatuses.HeldAtBranch => s.DistributionZone?.CargoHubId ?? s.OriginHubId,
        _ => null
    };

    public static string KindLabel(string kind) => kind switch
    {
        "Branch" => "Şube", "Transfer" => "Aktarma merkezi", "Depot" => "Depo", _ => kind
    };

    public async Task<CargoMap> MapAsync(CargoScope scope, CancellationToken ct = default)
    {
        var hubs = await (await CargoVisibility.HubsAsync(db, scope, ct)).OrderBy(h => h.CargoHubId).ToListAsync(ct);
        var open = await Visible(scope).Include(s => s.DistributionZone).Where(s => s.Status != CargoStatuses.Delivered || s.DeliveredAt > Now.AddHours(-12))
            .OrderByDescending(s => s.CreatedAt).Take(500).ToListAsync(ct);
        // Konum hesabı tüm şubelerle yapılır (aktarmadaki kargo da doğru yerde görünsün); haritaya yalnızca görünür şubeler çizilir.
        var all = await db.CargoHubs.Where(h => h.IsActive).OrderBy(h => h.CargoHubId).ToListAsync(ct);
        var transfer = all.FirstOrDefault(h => h.Kind == "Transfer");
        var byId = all.ToDictionary(h => h.CargoHubId);

        (double, double) Pos(CargoShipment s)
        {
            CargoHub? At(int? id) => id is { } i ? byId.GetValueOrDefault(i) : null;
            var origin = At(s.OriginHubId);
            var dist = At(s.DistributionZone?.CargoHubId) ?? origin;
            static (double, double) P(CargoHub? h, CargoShipment fallback) => h is null ? ((double)fallback.Lat, (double)fallback.Lon) : ((double)h.Lat, (double)h.Lon);
            static (double, double) Mid((double, double) a, (double, double) b) => ((a.Item1 + b.Item1) / 2, (a.Item2 + b.Item2) / 2);
            return s.Status switch
            {
                CargoStatuses.Accepted or CargoStatuses.AtBranch => P(origin, s),
                CargoStatuses.ToTransfer => Mid(P(origin, s), P(transfer ?? origin, s)),
                CargoStatuses.AtTransfer => P(transfer ?? origin, s),
                CargoStatuses.AtDistribution or CargoStatuses.HeldAtBranch or CargoStatuses.DeliveryFailed => P(dist, s),
                CargoStatuses.OutForDelivery => Mid(P(dist, s), ((double)s.Lat, (double)s.Lon)),
                _ => ((double)s.Lat, (double)s.Lon)
            };
        }

        var counts = open.Where(s => s.Status != CargoStatuses.Delivered).GroupBy(s => s.Status switch
        {
            CargoStatuses.AtTransfer => transfer?.CargoHubId ?? s.OriginHubId,
            CargoStatuses.AtDistribution or CargoStatuses.HeldAtBranch => s.DistributionZone?.CargoHubId ?? s.OriginHubId,
            _ => s.OriginHubId
        }).ToDictionary(g => g.Key, g => g.Count());

        // Kargocu haritasında şube bilgisi görünür ama başka bölgenin kargo sayısı sızmaz.
        return new CargoMap(
            hubs.Select(h => new CargoHubPin(h.CargoHubId, h.Code, h.HubName, h.Kind, KindLabel(h.Kind), h.District, h.AddressLine, h.Phone, h.OpeningHours,
                h.CapacityPerDay, (double)h.Lat, (double)h.Lon, scope.IsCourier ? 0 : counts.GetValueOrDefault(h.CargoHubId))).ToList(),
            open.Select(s =>
            {
                var (lat, lon) = Pos(s);
                return new CargoPin(s.CargoShipmentId, s.TrackingNo, s.Status, CargoStatuses.Label(s.Status), lat, lon, s.DistributionZone?.ZoneName);
            }).ToList());
    }

    /// <summary>Kargocunun elindeki (dağıtım şubesinde ve sonrası) kargolar, şubeden başlayıp en yakın komşu sırasıyla.</summary>
    public async Task<IReadOnlyList<CargoRouteStop>> CourierRouteAsync(CargoScope scope, CancellationToken ct = default)
    {
        string[] inHand = [CargoStatuses.AtDistribution, CargoStatuses.OutForDelivery, CargoStatuses.DeliveryFailed, CargoStatuses.HeldAtBranch];
        var rows = await Visible(scope).Include(s => s.DistributionZone!).ThenInclude(z => z.CargoHub)
            .Where(s => inHand.Contains(s.Status)).ToListAsync(ct);
        if (rows.Count == 0) return [];
        var start = rows.Select(r => r.DistributionZone?.CargoHub).FirstOrDefault(h => h is not null);
        (double Lat, double Lon) at = start is null ? ((double)rows[0].Lat, (double)rows[0].Lon) : ((double)start.Lat, (double)start.Lon);
        var left = rows.ToList();
        var result = new List<CargoRouteStop>();
        while (left.Count > 0)
        {
            var next = left.OrderBy(s => Km(at, ((double)s.Lat, (double)s.Lon))).ThenBy(s => s.CargoShipmentId).First();
            left.Remove(next);
            at = ((double)next.Lat, (double)next.Lon);
            result.Add(new CargoRouteStop(result.Count + 1, next.CargoShipmentId, next.TrackingNo, next.RecipientName, next.Neighbourhood, next.AddressLine,
                next.Status, CargoStatuses.Label(next.Status), at.Lat, at.Lon, CargoStatuses.Next(next.Status).Where(n => Allowed(scope, n)).ToList()));
        }
        return result;
    }

    private static double Km((double Lat, double Lon) a, (double Lat, double Lon) b)
    {
        const double R = 6371;
        var dLat = (b.Lat - a.Lat) * Math.PI / 180;
        var dLon = (b.Lon - a.Lon) * Math.PI / 180;
        var h = Math.Pow(Math.Sin(dLat / 2), 2) + Math.Cos(a.Lat * Math.PI / 180) * Math.Cos(b.Lat * Math.PI / 180) * Math.Pow(Math.Sin(dLon / 2), 2);
        return 2 * R * Math.Asin(Math.Sqrt(h));
    }

    public async Task<CargoTrackingView?> TrackAsync(string token, CancellationToken ct = default)
    {
        if (!TrackingTokens.IsWellFormed(token)) return null;
        var s = await db.CargoShipments.AsNoTracking().FirstOrDefaultAsync(x => x.TrackingToken == token, ct);
        if (s is null) return null;
        var events = await db.CargoEvents.AsNoTracking().Where(e => e.CargoShipmentId == s.CargoShipmentId).OrderBy(e => e.CreatedAt).ThenBy(e => e.CargoEventId).ToListAsync(ct);
        var index = CargoStatuses.StepIndex(s.Status);
        var steps = CargoStatuses.Steps.Select((st, i) => new CargoTrackingStep(CargoStatuses.Label(st), i <= index, i == index,
            events.LastOrDefault(e => e.Status == st)?.CreatedAt)).ToList();
        var last = events.LastOrDefault();
        var note = s.Status is CargoStatuses.DeliveryFailed or CargoStatuses.HeldAtBranch ? CargoStatuses.Label(s.Status) : null;
        return new CargoTrackingView(s.TrackingNo, s.Status, CargoStatuses.Label(s.Status), s.Neighbourhood, s.District, steps, note, last?.CreatedAt ?? s.UpdatedAt);
    }

    public async Task<IReadOnlyList<(int Id, string Name)>> ZonesAsync(CancellationToken ct = default) =>
        (await db.DistributionZones.Where(z => z.IsActive).OrderBy(z => z.ZoneName).Select(z => new { z.DistributionZoneId, z.ZoneName }).ToListAsync(ct))
            .Select(z => (z.DistributionZoneId, z.ZoneName)).ToList();

    public async Task<IReadOnlyList<CargoVehicleRow>> VehiclesAsync(CargoScope scope, CancellationToken ct = default) =>
        (await VehicleRows(scope).ToListAsync(ct)).Select(Row).ToList();

    public async Task<CargoVehicleRow?> VehicleAsync(int id, CargoScope scope, CancellationToken ct = default) =>
        await VehicleRows(scope).Where(v => v.CargoVehicleId == id).FirstOrDefaultAsync(ct) is { } v ? Row(v) : null;

    private IQueryable<CargoVehicle> VehicleRows(CargoScope scope) =>
        CargoVisibility.Vehicles(db.CargoVehicles.AsNoTracking().Include(v => v.HomeHub).Include(v => v.Merchant), scope).OrderBy(v => v.PlateNo);

    private static CargoVehicleRow Row(CargoVehicle v) => new(v.CargoVehicleId, v.PlateNo, v.VehicleKind, v.CapacityKg, v.Status,
        CargoVisibility.StatusLabel(v.Status), v.HomeHub?.HubName, v.Merchant?.MerchantName);

    public async Task<IReadOnlyList<(string Code, string Name)>> BranchesAsync(CargoScope scope, CancellationToken ct = default) =>
        (await (await CargoVisibility.HubsAsync(db, scope, ct)).Where(h => h.Kind == "Branch").OrderBy(h => h.HubName).Select(h => new { h.Code, h.HubName }).ToListAsync(ct))
            .Select(h => (h.Code, h.HubName)).ToList();

    public async Task<IReadOnlyList<(string District, string Neighbourhood)>> AreasAsync(CancellationToken ct = default) =>
        (await db.DistributionZoneAreas.OrderBy(a => a.District).ThenBy(a => a.Neighbourhood).Select(a => new { a.District, a.Neighbourhood }).ToListAsync(ct))
            .Select(a => (a.District, a.Neighbourhood)).ToList();
}

internal static class CargoStringExtensions
{
    public static string Truncate(this string s, int max) => s.Length <= max ? s : s[..max];
}
