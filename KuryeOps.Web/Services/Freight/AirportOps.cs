using KuryeOps.Web.Data;
using KuryeOps.Web.Services.Feeds;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Freight;

/// <summary>Uçuş tahtası satırı. At: kalkışta ETD, varışta ETA (bilinmiyorsa null).</summary>
public sealed record FlightBoardRow(string Flight, string From, string To, DateTime? Eta, string Status, bool Cargo, bool Ours, string AircraftType);

public sealed record HandlingStep(string Name, bool Done, DateTime? At);

public sealed record AwbRow(string Reference, string Awb, string Origin, string Destination, string Flight, int Pieces, decimal WeightKg,
    IReadOnlyList<HandlingStep> Steps)
{
    public HandlingStep? Current => Steps.FirstOrDefault(s => !s.Done);
}

public sealed record ManifestLine(string Awb, string Uld, int Pieces, decimal WeightKg, string Description);

public sealed record ManifestRow(string Flight, string To, int Pieces, decimal WeightKg, IReadOnlyList<ManifestLine> Lines);

/// <summary>
/// Havalimanı paneli. Tahtadaki diğer uçuşlar konum akışından (canlı ya da simüle), AWB, yer hizmetleri adımları ve manifesto bizim
/// hava sevkiyatlarımızdan gelir.
/// </summary>
public sealed record AirportPanel(string Code, string Name, IReadOnlyList<FlightBoardRow> Departures, IReadOnlyList<FlightBoardRow> Arrivals,
    IReadOnlyList<AwbRow> Awbs, IReadOnlyList<ManifestRow> Manifests);

public sealed class AirportOpsService(KuryeOpsDbContext db, IShipmentQueries queries, IPositionCache positions, TimeProvider clock)
{
    /// <summary>
    /// Yer hizmetleri adımları ve onları tamamlayan kilometre taşları. Tartı kabul anında yapılır (RCS); gümrük bilgisi ayrı taş olmadığından
    /// alıcıya bildirim (NFD) gümrük serbest sayılır.
    /// </summary>
    public static readonly (string Name, string Code)[] HandlingSteps =
    [
        ("Kabul", "RCS"), ("Tartı", "RCS"), ("ULD yükleme", "MAN"), ("Uçağa yükleme", "DEP"),
        ("İniş", "ARR"), ("Boşaltma", "RCF"), ("Gümrük", "NFD"), ("Teslim", "DLV")
    ];

    private const int BoardSize = 15;

    public async Task<IReadOnlyList<PortOption>> AirportsAsync(CancellationToken ct = default) =>
        await db.Locations.Where(l => l.Kind == "Airport").OrderBy(l => l.LocationName).Select(l => new PortOption(l.Code, l.LocationName)).ToListAsync(ct);

    public async Task<AirportPanel?> GetAsync(string code, int? merchantId, CancellationToken ct = default)
    {
        var airport = await db.Locations.AsNoTracking().FirstOrDefaultAsync(l => l.Code == code && l.Kind == "Airport", ct);
        if (airport is null) return null;
        var now = clock.GetUtcNow().UtcDateTime;

        var views = new List<ShipmentView>();
        foreach (var r in (await queries.ListAsync(TransportModes.Air, merchantId, null, null, ct)).Where(r => r.Status != ShipmentStatuses.Cancelled).Take(200))
            if (await queries.GetByIdAsync(r.ShipmentId, merchantId, ct) is { } v && (v.Origin.Code == code || v.Destination.Code == code)) views.Add(v);

        static DateTime? At(ShipmentView s, string c) => s.Milestones.FirstOrDefault(m => m.Code == c && m.Status == MilestoneStatus.Actual)?.ActualAt;
        static bool Done(ShipmentView s, string c) => At(s, c) is not null;
        static string Flight(ShipmentView s) => s.Unit?.Ref ?? "—";
        static string Awb(ShipmentView s) => s.Documents.FirstOrDefault(d => !d.Superseded)?.Number ?? s.Reference;

        var departures = new List<FlightBoardRow>();
        var arrivals = new List<FlightBoardRow>();
        foreach (var s in views)
        {
            var type = AircraftTypes.For(Flight(s), true);
            if (s.Origin.Code == code)
            {
                var status = Done(s, "DEP") ? "Kalktı" : Done(s, "MAN") ? "Yükleme tamam" : Done(s, "RCS") ? "Kargo kabulde" : "Planlandı";
                if (!Done(s, "ARR"))
                    departures.Add(new FlightBoardRow(Flight(s), s.Origin.Code, s.Destination.Code, s.Legs.FirstOrDefault()?.PlannedDeparture, status, true, true, type));
            }
            else
            {
                var status = Done(s, "ARR") ? "İndi" : Done(s, "DEP") ? "Havada" : "Planlandı";
                arrivals.Add(new FlightBoardRow(Flight(s), s.Origin.Code, s.Destination.Code, At(s, "ARR") ?? s.Legs.LastOrDefault()?.PlannedArrival, status, true, true, type));
            }
        }

        // Diğer uçuşlar: etiket "UÇUŞ KKK→KKK" (simülasyon ve kayıt); canlı ADS-B'de varış bilinmediğinden tahtaya girmez.
        foreach (var p in positions.Latest(TransportModes.Air, BoundingBox.World).Where(p => p.UnitId is null))
        {
            var parts = (p.Label ?? "").Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2 || parts[1].Split('→') is not [var a, var b]) continue;
            var (from, to) = (a.Trim(), b.Trim());
            if (from != code && to != code) continue;
            var cargo = p.Kind == "cargo" || AircraftTypes.IsCargoCallsign(parts[0]);
            var type = AircraftTypes.For(parts[0], cargo);
            if (from == code) departures.Add(new FlightBoardRow(parts[0], from, to, null, "Kalktı", cargo, false, type));
            else arrivals.Add(new FlightBoardRow(parts[0], from, to, FreightPanelService.Eta(p, to), "Havada", cargo, false, type));
        }

        var awbs = views.Select(s => new AwbRow(s.Reference, Awb(s), s.Origin.Code, s.Destination.Code, Flight(s), s.Pieces, s.WeightKg,
            HandlingSteps.Select(h => new HandlingStep(h.Name, Done(s, h.Code), At(s, h.Code))).ToList())).ToList();

        var manifests = views.Where(s => s.Origin.Code == code && !Done(s, "DEP"))
            .GroupBy(Flight)
            .Select(g => new ManifestRow(g.Key, g.First().Destination.Code, g.Sum(s => s.Pieces), g.Sum(s => s.WeightKg),
                g.Select(s => new ManifestLine(Awb(s), string.Join(", ", s.Equipment.Where(e => e.Kind == "ULD").Select(e => e.Number).DefaultIfEmpty("—")),
                    s.Pieces, s.WeightKg, s.Cargo)).ToList()))
            .ToList();

        return new AirportPanel(airport.Code, airport.LocationName,
            departures.OrderByDescending(d => d.Ours).ThenBy(d => d.Eta ?? now).Take(BoardSize).ToList(),
            arrivals.OrderByDescending(a => a.Ours).ThenBy(a => a.Eta ?? DateTime.MaxValue).Take(BoardSize).ToList(),
            awbs, manifests);
    }
}
