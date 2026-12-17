using KuryeOps.Web.Data;
using KuryeOps.Web.Services.Feeds;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Freight;

public sealed record PortOption(string Code, string Name);

public sealed record BerthRow(string Name, bool Occupied, string? Vessel, bool Ours);

public sealed record PortCallRow(string Reference, string Vessel, DateTime? At, string Status);

public sealed record AnchoredRow(string Name, string Kind, double SpeedKn);

public sealed record YardSummary(int ExportContainers, int ImportContainers, int Capacity)
{
    public int Total => ExportContainers + ImportContainers;
}

public sealed record CustomsRow(string Reference, string Container, string Status, DateTime? Since);

public sealed record CraneRow(string Name, string Status, int MovesPerHour);

public sealed record DemurrageRiskRow(string Reference, string Container, int? FreeDaysLeft, decimal AccruedUsd, bool Risk);

/// <summary>
/// Liman paneli. Gelen/giden gemiler, saha, gate, gümrük ve demuraj bizim sevkiyatlarımızdan (veritabanı) hesaplanır; demirdeki gemiler
/// konum akışından (hızı 2 km/sa altı, limana yakın). Rıhtım ve vinç durumu terminal sisteminden gelmediği için simülasyondur ve
/// ekranda öyle yazılır (<see cref="SimulatedOps"/>).
/// </summary>
public sealed record PortPanel(string Code, string Name, IReadOnlyList<BerthRow> Berths, IReadOnlyList<PortCallRow> Arrivals,
    IReadOnlyList<PortCallRow> Departures, IReadOnlyList<AnchoredRow> Anchored, YardSummary Yard, int GateInToday, int GateOutToday,
    IReadOnlyList<CustomsRow> Customs, IReadOnlyList<CraneRow> Cranes, IReadOnlyList<DemurrageRiskRow> Demurrage, bool SimulatedOps)
{
    public int BerthOccupancyPercent => Berths.Count == 0 ? 0 : (int)Math.Round(100.0 * Berths.Count(b => b.Occupied) / Berths.Count);
}

public sealed class PortOpsService(KuryeOpsDbContext db, IShipmentQueries queries, IPositionCache positions, TimeProvider clock)
{
    private static readonly Dictionary<string, (int Berths, int YardTeu)> Size = new()
    {
        ["TRAMB"] = (9, 1200), ["GRPIR"] = (12, 1800), ["ESVLC"] = (10, 1500), ["NLRTM"] = (20, 4000), ["TRMER"] = (8, 1000)
    };

    private static readonly string[] SimVessels = ["MSC Aurora", "Maersk Kalmar", "CMA CGM Tage", "Arkas Ece", "Hapag Ulm", "Evergreen Lyra",
        "Cosco Pisces", "ONE Harmony", "Yang Ming Unity", "Zim Antwerp", "Borchard Lena", "Turkon Istanbul"];

    public async Task<IReadOnlyList<PortOption>> PortsAsync(CancellationToken ct = default) =>
        await db.Locations.Where(l => l.Kind == "Port").OrderBy(l => l.LocationName).Select(l => new PortOption(l.Code, l.LocationName)).ToListAsync(ct);

    public static string KindLabel(string? kind) => kind switch
    {
        "container" => "Konteyner", "tanker" => "Tanker", "bulk" => "Dökme yük", _ => "Bilinmiyor"
    };

    public async Task<PortPanel?> GetAsync(string code, int? merchantId, CancellationToken ct = default)
    {
        var port = await db.Locations.AsNoTracking().FirstOrDefaultAsync(l => l.Code == code && l.Kind == "Port", ct);
        if (port is null) return null;
        var now = clock.GetUtcNow().UtcDateTime;
        var today = TrTime.Local(now).Date;

        var list = await queries.ListAsync(TransportModes.Sea, merchantId, null, null, ct);
        var views = new List<ShipmentView>();
        foreach (var r in list.Where(r => r.Status != ShipmentStatuses.Cancelled).Take(200))
            if (await queries.GetByIdAsync(r.ShipmentId, merchantId, ct) is { } v && v.Stops.Any(s => s.Code == code)) views.Add(v);

        static bool Done(ShipmentView s, string c) => s.Milestones.Any(m => m.Code == c && m.Status == MilestoneStatus.Actual);
        static DateTime? At(ShipmentView s, string c) => s.Milestones.FirstOrDefault(m => m.Code == c && m.Status == MilestoneStatus.Actual)?.ActualAt;
        static int Containers(ShipmentView s) => Math.Max(1, s.Equipment.Count(e => e.Kind.StartsWith("Container", StringComparison.Ordinal)));
        string Vessel(ShipmentView s) => s.Unit?.Name ?? "Gemi atanmadı";

        // Bu limana varış: varış limanıysa ARR, ara limansa o limanın çağrı taşı.
        string? ArrivalCode(ShipmentView s) =>
            s.Destination.Code == code ? "ARR"
            : MilestoneCatalog.For(TransportModes.Sea).FirstOrDefault(t => t.AutoLocationCode == code)?.Code;

        var arrivals = new List<PortCallRow>();
        var departures = new List<PortCallRow>();
        var atBerth = new List<ShipmentView>();
        foreach (var s in views)
        {
            var idx = s.Stops.ToList().FindIndex(x => x.Code == code);
            if (idx == 0)
            {
                if (!Done(s, "DEP"))
                {
                    departures.Add(new PortCallRow(s.Reference, Vessel(s), s.Legs.FirstOrDefault()?.PlannedDeparture, Done(s, "LOD") ? "Yüklendi, kalkışa hazır" : Done(s, "GTI") ? "Sahada" : "Booking"));
                    if (Done(s, "LOD")) atBerth.Add(s);
                }
                continue;
            }
            if (ArrivalCode(s) is { } arr && !Done(s, arr))
            {
                var eta = idx - 1 < s.Legs.Count ? s.Legs[idx - 1].PlannedArrival : null;
                arrivals.Add(new PortCallRow(s.Reference, Vessel(s), eta, Done(s, "DEP") ? "Seyirde" : "Kalkış bekliyor"));
            }
            else if (s.Destination.Code == code && !Done(s, "DIS")) atBerth.Add(s);
        }

        var exportYard = views.Where(s => s.Origin.Code == code && Done(s, "GTI") && !Done(s, "LOD")).Sum(Containers);
        var imported = views.Where(s => s.Destination.Code == code && Done(s, "DIS") && !Done(s, "DLV")).ToList();
        var importYard = imported.Sum(Containers);
        var gateIn = views.Count(s => s.Origin.Code == code && At(s, "GTI") is { } t && TrTime.Local(t).Date == today);
        var gateOut = views.Count(s => s.Destination.Code == code && At(s, "DLV") is { } t && TrTime.Local(t).Date == today);

        var customs = views.Where(s => s.Destination.Code == code && Done(s, "DIS"))
            .Select(s => Done(s, "CUS")
                ? (At(s, "CUS") is { } c && now - c < TimeSpan.FromDays(3) ? new CustomsRow(s.Reference, s.Equipment.FirstOrDefault()?.Number ?? "—", "Serbest", c) : null)
                : new CustomsRow(s.Reference, s.Equipment.FirstOrDefault()?.Number ?? "—", "Gümrükte bekliyor", At(s, "DIS")))
            .Where(r => r is not null).Select(r => r!).ToList();

        var demurrage = imported.SelectMany(s => s.Equipment.Where(e => e.Kind.StartsWith("Container", StringComparison.Ordinal))
                .Select(e => new DemurrageRiskRow(s.Reference, e.Number, s.FreeDaysLeft, s.DemurrageUsd, s.DemurrageUsd > 0 || s.FreeDaysLeft is <= 2)))
            .OrderBy(r => r.FreeDaysLeft ?? int.MaxValue).ToList();

        // Demirdeki gemiler: limanın ~25 km çevresinde, neredeyse duran (bizim taşıtlarımız hariç).
        var box = new BoundingBox((double)port.Lat - 0.25, (double)port.Lon - 0.35, (double)port.Lat + 0.25, (double)port.Lon + 0.35);
        var anchored = positions.Latest(TransportModes.Sea, box).Where(p => p.UnitId is null && p.SpeedKmh < 2)
            .Select(p => new AnchoredRow(p.Label ?? p.TrackId, KindLabel(p.Kind), Math.Round(p.SpeedKmh / 1.852, 1))).Take(20).ToList();

        // Rıhtım ve vinç: simülasyon (saat başına sabit, limana özgü); bizim rıhtımdaki gemimiz ilk rıhtımda.
        var (berthCount, yardTeu) = Size.GetValueOrDefault(code, (6, 800));
        var seed = HashCode.Combine(code.GetHashCode(StringComparison.Ordinal) & 0x7fffffff, today.DayOfYear, TrTime.Local(now).Hour);
        var rnd = new Random(seed);
        var berths = new List<BerthRow>();
        for (var i = 0; i < berthCount; i++)
        {
            if (i < atBerth.Count) { berths.Add(new BerthRow($"Rıhtım {i + 1}", true, Vessel(atBerth[i]), true)); continue; }
            var busy = rnd.NextDouble() < 0.68;
            berths.Add(new BerthRow($"Rıhtım {i + 1}", busy, busy ? SimVessels[rnd.Next(SimVessels.Length)] : null, false));
        }
        string[] craneStates = ["Çalışıyor", "Çalışıyor", "Çalışıyor", "Boşta", "Bakımda"];
        var cranes = Enumerable.Range(1, Math.Max(2, berthCount / 2)).Select(i =>
        {
            var st = craneStates[rnd.Next(craneStates.Length)];
            return new CraneRow($"STS-{i:00}", st, st == "Çalışıyor" ? 22 + rnd.Next(14) : 0);
        }).ToList();

        return new PortPanel(port.Code, port.LocationName, berths,
            arrivals.OrderBy(a => a.At ?? DateTime.MaxValue).ToList(), departures.OrderBy(d => d.At ?? DateTime.MaxValue).ToList(), anchored,
            new YardSummary(exportYard, importYard, yardTeu), gateIn, gateOut, customs, cranes, demurrage, SimulatedOps: true);
    }
}
