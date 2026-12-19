using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Feeds;
using KuryeOps.Web.Services.Orders;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Freight;

/// <summary>Çekmecedeki birincil eylem: sıradaki taş. Otomatik taşta düğme yerine "AIS / ADS-B ile işaretlenecek" notu.</summary>
public sealed record PrimaryAction(string Code, string Label, bool IsAuto);

/// <summary>Panel ekranındaki seçili sevkiyat: sevkiyat + konum + rota ilerlemesi + yetki.</summary>
public sealed record FreightPanel(
    ShipmentView Shipment, PositionFix? Position, string Badge, bool CanMark, PrimaryAction? Primary,
    double RouteKm, double ProgressKm, IReadOnlyList<double[]> RoutePath, IReadOnlyList<StopProgress> Stops,
    IReadOnlyList<LineNode>? Line = null)
{
    /// <summary>Demiryolu: sınır düğümünün km'si (CIM bandı burada biter, SMGS başlar); sınır yoksa null.</summary>
    public double? BorderKm => Line?.FirstOrDefault(n => n.IsBorder)?.Km;
    public double RemainingKm => Math.Max(0, RouteKm - ProgressKm);
    public double Progress => RouteKm <= 0 ? 0 : Math.Clamp(ProgressKm / RouteKm, 0, 1);
}

public sealed record StopProgress(string Code, string Name, double Km, bool Reached);

/// <summary>Hat şeması düğümü: sevkiyatın durakları + güzergâhtaki ara istasyonlar.</summary>
public sealed record LineNode(string Name, double Km, bool IsStop, bool IsBorder, bool Reached);

/// <summary>Bağlanabilecek gerçek/simüle taşıt (canlı akıştan ya da simülasyondan).</summary>
public sealed record TrackCandidate(string TrackId, string Label, double Lat, double Lon, bool Live);

/// <summary>
/// Deniz / hava / demiryolu ekranlarının ortak sunucu tarafı: liste, çekmece verisi, kilometre taşı işaretleme, gerçek taşıta bağlama.
/// Kapsam OrderPanelService ile aynı: mağaza personeli yalnızca kendi sevkiyatlarını görür (başkasınınki yok sayılır, 404).
/// </summary>
public sealed class FreightPanelService(
    KuryeOpsDbContext db, IShipmentQueries queries, IShipmentService shipments, IPositionLookup positions, IPositionCache cache, FeedStatus feeds)
{
    public static readonly string[] AutoTags = ["AIS", "ADS-B", "GPS"];

    public static string AutoTag(string mode) => mode switch { TransportModes.Sea => "AIS", TransportModes.Air => "ADS-B", _ => "GPS" };

    public Task<IReadOnlyList<ShipmentListItem>> ListAsync(string mode, PanelScope scope, string? search, CancellationToken ct) =>
        queries.ListAsync(mode, scope.MerchantId, null, search, ct);

    public async Task<FreightPanel?> GetAsync(string mode, string reference, PanelScope scope, CancellationToken ct)
    {
        var s = await queries.GetAsync(reference, scope.MerchantId, ct);
        if (s is null || s.Mode != mode) return null;
        return await BuildAsync(s, MilestoneEngine.CanMarkInPanel(scope.ActorRole), ct);
    }

    /// <summary>Müşteri takip bağlantısı (/t/{token}); iptal edilmiş ya da bilinmeyen token null. Hiçbir zaman işaretleme yetkisi vermez.</summary>
    public async Task<FreightPanel?> GetByTokenAsync(string token, CancellationToken ct)
    {
        var s = await queries.GetByTokenAsync(token, ct);
        return s is null ? null : await BuildAsync(s, canMark: false, ct);
    }

    private async Task<FreightPanel> BuildAsync(ShipmentView s, bool canMark, CancellationToken ct)
    {
        var mode = s.Mode;
        var pos = s.Unit is { } u ? await positions.LatestAsync(u.Id, mode, ct) : null;

        var (path, stopKm) = FreightRoutes.Build(mode, s.Stops.Select(x => new StopSpec(x.Code, x.Lat, x.Lon)).ToList());
        var reachedIdx = ReachedStopIndex(s);
        double progress;
        if (s.Status is ShipmentStatuses.Arrived or ShipmentStatuses.Delivered) progress = path.LengthKm;
        else if (pos is not null && s.Departed) progress = Math.Max(stopKm[reachedIdx], path.DistanceOf(pos.Lat, pos.Lon));
        else progress = stopKm[reachedIdx];

        var next = s.Next;
        var primary = next is null ? null : new PrimaryAction(next.Code, next.IsAuto ? next.Name : next.Button ?? next.Name, next.IsAuto);
        var stops = s.Stops.Select((x, i) => new StopProgress(x.Code, x.Name, Math.Round(stopKm[i]), i <= reachedIdx || progress >= stopKm[i] - 1)).ToList();
        IReadOnlyList<LineNode>? line = null;
        if (mode == TransportModes.Rail)
        {
            var nodes = s.Stops.Select((x, i) => new LineNode(x.Name, Math.Round(stopKm[i]), true, x.Kind == "Border", stops[i].Reached)).ToList();
            foreach (var st in FreightRoutes.RailStations)
            {
                if (s.Stops.Any(x => Geo.DistanceKm(x.Lat, x.Lon, st.Lat, st.Lon) < 25)) continue;
                var km = path.DistanceOf(st.Lat, st.Lon);
                var (lat, lon) = path.At(km);
                if (Geo.DistanceKm(lat, lon, st.Lat, st.Lon) > 25) continue;
                nodes.Add(new LineNode(st.Name, Math.Round(km), false, false, progress >= km));
            }
            line = nodes.OrderBy(n => n.Km).ToList();
        }
        return new FreightPanel(s, pos, feeds.Badge(mode), canMark, primary, Math.Round(path.LengthKm), Math.Round(progress),
            path.Points.Select(p => new[] { Math.Round(p.Lat, 4), Math.Round(p.Lon, 4) }).ToList(), stops, line);
    }

    /// <summary>İşaretlenmiş taşlara göre ulaşılan son durak (kalkış = 0).</summary>
    private static int ReachedStopIndex(ShipmentView s)
    {
        var done = s.Milestones.Where(m => m.Status == MilestoneStatus.Actual).Select(m => m.Code).ToHashSet();
        if (done.Contains("ARR") || done.Contains("DLV")) return s.Stops.Count - 1;
        var idx = 0;
        foreach (var t in MilestoneCatalog.For(s.Mode).Where(t => t.AutoLocationCode is not null && done.Contains(t.Code)))
        {
            var i = s.Stops.ToList().FindIndex(x => x.Code == t.AutoLocationCode);
            if (i > idx) idx = i;
        }
        return idx;
    }

    public async Task<(MilestoneResult Result, string Message)> MarkAsync(string mode, string reference, string code, PanelScope scope,
        string userId, string? note, CancellationToken ct)
    {
        if (!MilestoneEngine.CanMarkInPanel(scope.ActorRole)) return (MilestoneResult.NotAllowed, "Kilometre taşını yalnızca operasyon işaretleyebilir.");
        var s = await queries.GetAsync(reference, scope.MerchantId, ct);
        if (s is null || s.Mode != mode) return (MilestoneResult.NotFound, "Sevkiyat bulunamadı.");
        var result = await shipments.RecordMilestoneAsync(s.ShipmentId, code, MilestoneSource.Manual, scope.ActorRole, userId,
            string.IsNullOrWhiteSpace(note) ? null : note.Trim(), null, ct);
        return (result, Message(result, s.Milestones.FirstOrDefault(m => m.Code == code)?.Name ?? code));
    }

    /// <summary>TUR3 madde 8: son elle işaretlenen adımı geri alır (bir adım). Kapsam dışı sevkiyat bulunmaz.</summary>
    public async Task<(MilestoneResult Result, string Message)> UndoAsync(string mode, string reference, PanelScope scope, CancellationToken ct)
    {
        var s = await queries.GetAsync(reference, scope.MerchantId, ct);
        if (s is null || s.Mode != mode) return (MilestoneResult.NotFound, "Sevkiyat bulunamadı.");
        var (result, code) = await shipments.UndoLastAsync(s.ShipmentId, scope.ActorRole, ct);
        var name = s.Milestones.FirstOrDefault(m => m.Code == code)?.Name ?? code ?? "";
        return (result, result switch
        {
            MilestoneResult.Recorded => $"\"{name}\" geri alındı.",
            MilestoneResult.NotAllowed => "Bu adım geri alınamaz. Teslim edilen, otomatik gelen ve yeniden konsinye adımları geri alınmaz.",
            MilestoneResult.UnknownCode => "Geri alınacak adım yok.",
            MilestoneResult.Conflict => "Bu sevkiyat aynı anda başka biri tarafından güncellendi. Ekranı yenileyip tekrar deneyin.",
            _ => "Sevkiyat bulunamadı."
        });
    }

    /// <summary>TUR3 madde 8: demiryolu ara durak varış/çıkış (İstanbul saati girilir, UTC saklanır). null = bulunamadı.</summary>
    public async Task<bool?> SetStopTimesAsync(string reference, PanelScope scope, int seq, DateTime? arrivalLocal, DateTime? departureLocal, CancellationToken ct)
    {
        if (!MilestoneEngine.CanMarkInPanel(scope.ActorRole)) return false;
        var s = await queries.GetAsync(reference, scope.MerchantId, ct);
        if (s is null || s.Mode != TransportModes.Rail) return null;
        return await shipments.SetLegTimesAsync(s.ShipmentId, seq, arrivalLocal is { } a ? TrTime.ToUtc(a) : null,
            departureLocal is { } d ? TrTime.ToUtc(d) : null, ct);
    }

    public static string Message(MilestoneResult r, string name) => r switch
    {
        MilestoneResult.Recorded => $"\"{name}\" işaretlendi.",
        MilestoneResult.AlreadyRecorded => $"\"{name}\" zaten işaretlenmiş. Ekran yenilendi.",
        MilestoneResult.OutOfOrder => $"\"{name}\" şimdi işaretlenemez: önce sıradaki kilometre taşı tamamlanmalı.",
        MilestoneResult.Conflict => "Bu sevkiyat aynı anda başka biri tarafından güncellendi. Ekran yenilendi; tekrar deneyin.",
        MilestoneResult.NotAllowed => "Bu kilometre taşını işaretleme yetkiniz yok.",
        MilestoneResult.UnknownCode => "Bilinmeyen kilometre taşı.",
        _ => "Sevkiyat bulunamadı."
    };

    /// <summary>Bağlanabilecek taşıtlar: o moddaki canlı ya da simüle (arka plan) konumlar; bizim simüle taşıtlarımız hariç.</summary>
    public IReadOnlyList<TrackCandidate> Candidates(string mode, string? search, int max = 40)
    {
        var term = search?.Trim();
        return cache.Latest(mode, BoundingBox.World)
            .Where(p => p.UnitId is null)
            .Where(p => string.IsNullOrEmpty(term) || p.TrackId.Contains(term, StringComparison.OrdinalIgnoreCase)
                        || (p.Label ?? "").Contains(term, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(p => p.Source == FeedKind.Live).ThenBy(p => p.Label)
            .Take(max)
            .Select(p => new TrackCandidate(p.TrackId, p.Label ?? p.TrackId, Math.Round(p.Lat, 4), Math.Round(p.Lon, 4), p.Source == FeedKind.Live))
            .ToList();
    }

    /// <summary>Sevkiyatın taşıtını gerçek gemi/uçak/trene bağlar (ExternalTrackId). Boş değer bağlantıyı kaldırır.</summary>
    public async Task<bool> LinkAsync(string mode, string reference, string? trackId, PanelScope scope, CancellationToken ct)
    {
        if (!MilestoneEngine.CanMarkInPanel(scope.ActorRole)) return false;
        var unitId = await db.Shipments.Where(s => s.ReferenceNo == reference && s.Mode == mode && (scope.MerchantId == null || s.MerchantId == scope.MerchantId)).Select(s => s.TransportUnitId).FirstOrDefaultAsync(ct);
        if (unitId is null) return false;
        var unit = await db.TransportUnits.FirstAsync(u => u.TransportUnitId == unitId, ct);
        var value = string.IsNullOrWhiteSpace(trackId) ? null : trackId.Trim();
        if (value is { Length: > 64 }) return false;
        unit.ExternalTrackId = value;
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>
    /// Haritada tıklanan uçağın kartı: uçuş no, kalkış/varış (etiketten "TK123 IST→FRA"), irtifa, hız, yön ve büyük daire ilerlemesi.
    /// Canlı ADS-B uçağında kalkış/varış bilinmez; ilerleme boş döner.
    /// </summary>
    public PlaneCard? Plane(string trackId)
    {
        var p = cache.Get(trackId);
        if (p is null || p.Mode != TransportModes.Air) return null;
        var label = p.Label ?? p.TrackId;
        var parts = label.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        string? from = null, to = null;
        double? progress = null;
        if (parts.Length == 2 && parts[1].Split('→') is [var a, var b])
        {
            from = a.Trim(); to = b.Trim();
            var A = FreightRoutes.Airports.FirstOrDefault(x => x.Code == from);
            var B = FreightRoutes.Airports.FirstOrDefault(x => x.Code == to);
            if (A.Code is not null && B.Code is not null)
            {
                var total = Geo.DistanceKm(A.Lat, A.Lon, B.Lat, B.Lon);
                var done = Geo.DistanceKm(A.Lat, A.Lon, p.Lat, p.Lon);
                progress = total > 0 ? Math.Round(Math.Clamp(done / total, 0, 1), 3) : null;
            }
        }
        var cargo = p.Kind == "cargo" || p.UnitId is not null || AircraftTypes.IsCargoCallsign(parts[0]);
        return new PlaneCard(p.TrackId, parts[0], from, to, p.AltitudeFt ?? 0, Math.Round(p.SpeedKmh), Math.Round(p.Heading), progress,
            Math.Round(p.Lat, 4), Math.Round(p.Lon, 4), p.UnitId,
            FreightBadges.For(p.Source == FeedKind.Live ? "Live" : "Sim", TransportModes.Air),
            cargo, AircraftTypes.For(parts[0], cargo), Eta(p, to));
    }

    /// <summary>Varışa kalan büyük daire mesafesi / anlık hız. Hız ya da varış bilinmiyorsa null.</summary>
    public static DateTime? Eta(PositionUpdate p, string? to)
    {
        if (to is null || p.SpeedKmh < 50) return null;
        var b = FreightRoutes.Airports.FirstOrDefault(x => x.Code == to);
        if (b.Code is null) return null;
        return p.AtUtc.AddHours(Geo.DistanceKm(p.Lat, p.Lon, b.Lat, b.Lon) / p.SpeedKmh);
    }

    public Task<List<LocationOption>> LocationsAsync(string mode, CancellationToken ct)
    {
        string[] kinds = mode switch
        {
            TransportModes.Sea => ["Port"], TransportModes.Air => ["Airport"], _ => ["Station", "Border"]
        };
        return db.Locations.AsNoTracking().Where(l => kinds.Contains(l.Kind)).OrderBy(l => l.LocationName)
            .Select(l => new LocationOption(l.Code, l.LocationName, l.Kind)).ToListAsync(ct);
    }

    /// <summary>Formdaki taşıt listesi. Firma kullanıcısı ortak taşıtları ve yalnızca kendi eklediklerini görür (TUR3 madde 11).</summary>
    public Task<List<UnitOption>> UnitsAsync(string mode, CancellationToken ct, int? merchantId = null) =>
        db.TransportUnits.AsNoTracking().Where(u => u.Mode == mode && (merchantId == null || u.MerchantId == null || u.MerchantId == merchantId))
            .OrderBy(u => u.UnitName).Select(u => new UnitOption(u.Ref, u.UnitName, u.IsHired == true)).ToListAsync(ct);

    /// <summary>
    /// TUR3 madde 11: formdan satır içi taşıt ekleme. Firma kullanıcısının eklediği taşıt o firmaya aittir;
    /// Admin ya da operatör eklerken formda seçili firma varsa ona, yoksa ortak listeye yazılır. Hata dönüşü panel metni anahtarıdır.
    /// </summary>
    public async Task<(UnitOption? Unit, string? ErrorKey)> AddUnitAsync(string mode, string? name, string? reference, bool hired,
        PanelScope scope, int? requestedMerchantId, CancellationToken ct)
    {
        if (!MilestoneEngine.CanMarkInPanel(scope.ActorRole)) return (null, "unit.err.role");
        var kind = mode switch { TransportModes.Sea => "Vessel", TransportModes.Air => "Flight", TransportModes.Rail => "Train", _ => null };
        if (kind is null) return (null, "unit.err.mode");
        name = name?.Trim();
        reference = reference?.Trim().ToUpperInvariant();
        if (name is null || name.Length is < 2 or > 80) return (null, "unit.err.name");
        if (reference is null || reference.Length is < 2 or > 30 || !reference.All(c => char.IsAsciiLetterOrDigit(c) || c is ' ' or '-' or '/'))
            return (null, "unit.err.ref");
        if (await db.TransportUnits.AnyAsync(u => u.Ref == reference, ct)) return (null, "unit.err.taken");
        var owner = scope.MerchantId ?? (requestedMerchantId is > 0 && await db.Merchants.AnyAsync(m => m.MerchantId == requestedMerchantId, ct) ? requestedMerchantId : null);
        db.TransportUnits.Add(new TransportUnit
        {
            Mode = mode, Kind = kind, Ref = reference, UnitName = name, MerchantId = owner, IsHired = hired, IsSimulated = false
        });
        await db.SaveChangesAsync(ct);
        return (new UnitOption(reference, name, hired), null);
    }

    public Task<List<UnitOption>> MerchantsAsync(CancellationToken ct) =>
        db.Merchants.AsNoTracking().OrderBy(m => m.MerchantName).Select(m => new UnitOption(m.MerchantId.ToString(), m.MerchantName)).ToListAsync(ct);
}

public sealed record PlaneCard(string TrackId, string Flight, string? From, string? To, int AltitudeFt, double SpeedKmh, double Heading,
    double? Progress, double Lat, double Lon, int? UnitId, string Badge, bool Cargo = false, string AircraftType = "", DateTime? EtaUtc = null);

public sealed record LocationOption(string Code, string Name, string Kind);
public sealed record UnitOption(string Value, string Text, bool Hired = false);
