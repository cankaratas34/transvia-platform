using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services.Feeds;

/// <summary>
/// Simülasyona verilen bizim taşıtımız: hangi sevkiyatı taşıyor, durakları ve işaretlenmiş kilometre taşı kodları.
/// Suppress: taşıt gerçek bir gemiye/uçağa bağlı ve canlı konumu geliyor, simüle konum yayınlanmaz.
/// </summary>
public sealed record CargoSpec(int UnitId, int ShipmentId, string Mode, string Label, IReadOnlyList<StopSpec> Stops,
    IReadOnlyCollection<string> Done, bool Suppress = false);

/// <summary>
/// Prototipteki simülasyonun sunucu karşılığı (docs/prototip/index.html, tick() ve moving()):
/// - Arka plan trafiği: hatlarda gidip gelen gemiler, havalimanları arası uçuşlar, hatlarda trenler.
/// - Kargo taşıtı yalnızca "hareket" kilometre taşı (DEP) işaretlenince kalkar; demiryolunda sınırda
///   "Gümrük serbest" (CUS) işaretlenene kadar bekler; varınca durur.
/// - Bir adımda ara durağı atlamaz: durağa varan adım orada biter (coğrafi çit konumu bir kez görür).
/// Zaman çarpanları prototipteki gibi: deniz 1800×, hava 120×, demiryolu 900×; Scale ile ölçeklenir (Demo:SpeedFactor / 8).
/// İş parçacığı güvenli değildir; FeedHost tek döngüden kullanır (Sync/Step/Snapshot kilit altında).
/// </summary>
public sealed class SimulatedWorld
{
    public static readonly IReadOnlyDictionary<string, double> TimeFactor = new Dictionary<string, double>
    {
        [TransportModes.Sea] = 1800, [TransportModes.Air] = 120, [TransportModes.Rail] = 900
    };

    /// <summary>Kargo taşıtı gerçek hızı (km/sa): deniz 27 (≈14,6 kn), uçak 850, blok tren 62.</summary>
    public static readonly IReadOnlyDictionary<string, double> CargoSpeed = new Dictionary<string, double>
    {
        [TransportModes.Sea] = 27, [TransportModes.Air] = 850, [TransportModes.Rail] = 62
    };

    public static string TrackIdFor(int unitId) => $"unit:{unitId}";

    private static readonly string[] ShipNames = ["Aegean Spirit", "Bosphorus Trader", "Anadolu Star", "Ege Pioneer", "Marmara Express", "Levant Carrier",
        "Atlas Voyager", "Kızılırmak", "Adriatic Pearl", "Karadeniz", "Tuzla Bay", "Mersin Queen", "Piri Reis", "Cyprus Wave", "Sirocco", "Galata Bridge", "Euxine", "Meltem"];
    private static readonly string[] Airlines = ["TK", "PC", "LH", "BA", "AF", "KL", "EK", "QR", "AZ", "IB", "OS", "A3"];
    /// <summary>Kargo uçuşu yapan havayolları (uçuş no 6000-8999: <see cref="AircraftTypes.IsCargoCallsign"/>).</summary>
    private static readonly string[] CargoAirlines = ["TK", "LH", "QR", "EK", "CV", "5X", "FX", "PO"];

    private sealed class Mover
    {
        public required string Id;
        public required string Mode;
        public required SimPath Path;
        public double D;
        public int Dir = 1;
        public double Speed;
        public string? Label;
        public string? From, To;
        public string? Kind;
    }

    private sealed class Cargo
    {
        public required CargoSpec Spec;
        public required SimPath Path;
        public required double[] StopKm;
        public double D;
        public double Speed;
    }

    private readonly Random rnd;
    private readonly List<Mover> background = [];
    private readonly Dictionary<int, Cargo> cargo = [];
    private readonly HashSet<string> backgroundOff = [];
    private readonly object gate = new();

    public double Scale { get; set; } = 1;

    public SimulatedWorld(int seed = 42, bool background = true)
    {
        rnd = new Random(seed);
        if (background) SeedBackground();
    }

    /// <summary>Canlı akış o modda çalışırken arka plan simülasyonu kapatılır (gerçek trafik zaten geliyor).</summary>
    public void SetBackground(string mode, bool enabled)
    {
        lock (gate) { if (enabled) backgroundOff.Remove(mode); else backgroundOff.Add(mode); }
    }

    public bool BackgroundEnabled(string mode)
    {
        lock (gate) return !backgroundOff.Contains(mode);
    }

    public void Sync(IEnumerable<CargoSpec> specs)
    {
        lock (gate)
        {
            var seen = new HashSet<int>();
            foreach (var s in specs)
            {
                if (s.Stops.Count < 2) continue;
                seen.Add(s.UnitId);
                if (cargo.TryGetValue(s.UnitId, out var c) && c.Spec.ShipmentId == s.ShipmentId && SameStops(c.Spec, s))
                {
                    c.Spec = s;
                    c.D = Math.Max(c.D, ReachedKm(s, c.StopKm, c.Path));
                    continue;
                }
                var (path, stopKm) = FreightRoutes.Build(s.Mode, s.Stops);
                cargo[s.UnitId] = new Cargo { Spec = s, Path = path, StopKm = stopKm, D = ReachedKm(s, stopKm, path) };
            }
            foreach (var id in cargo.Keys.Where(k => !seen.Contains(k)).ToList()) cargo.Remove(id);
        }
    }

    public void Step(string mode, double dtSeconds)
    {
        if (dtSeconds <= 0) return;
        var factor = TimeFactor[mode] * Scale;
        lock (gate)
        {
            foreach (var m in background.Where(b => b.Mode == mode))
            {
                m.D += m.Dir * m.Speed * dtSeconds * factor / 3600;
                if (mode == TransportModes.Air)
                {
                    if (m.D >= m.Path.LengthKm) NewFlight(m, m.To!);
                    continue;
                }
                if (m.D > m.Path.LengthKm) { m.D = m.Path.LengthKm; m.Dir = -1; }
                if (m.D < 0) { m.D = 0; m.Dir = 1; }
            }
            foreach (var c in cargo.Values.Where(c => c.Spec.Mode == mode)) Advance(c, dtSeconds * factor);
        }
    }

    public IEnumerable<PositionUpdate> Snapshot(IEnumerable<string> modes, DateTime atUtc)
    {
        var wanted = modes.ToHashSet();
        var list = new List<PositionUpdate>();
        lock (gate)
        {
            foreach (var m in background.Where(b => wanted.Contains(b.Mode) && !backgroundOff.Contains(b.Mode)))
            {
                var (lat, lon) = m.Path.At(m.D);
                int? alt = m.Mode == TransportModes.Air ? Altitude(m.D / m.Path.LengthKm, true) : null;
                list.Add(new PositionUpdate(m.Id, m.Mode, lat, lon, m.Speed, m.Path.HeadingAt(m.D, m.Dir), alt, m.Label, atUtc, FeedKind.Sim, null, m.Kind));
            }
            foreach (var c in cargo.Values.Where(c => wanted.Contains(c.Spec.Mode) && !c.Spec.Suppress))
            {
                var (lat, lon) = c.Path.At(c.D);
                int? alt = c.Spec.Mode == TransportModes.Air ? Altitude(c.D / Math.Max(1, c.Path.LengthKm), c.Speed > 0) : null;
                list.Add(new PositionUpdate(TrackIdFor(c.Spec.UnitId), c.Spec.Mode, lat, lon, c.Speed, c.Path.HeadingAt(c.D), alt,
                    c.Spec.Label, atUtc, FeedKind.Sim, c.Spec.UnitId,
                    c.Spec.Mode switch { TransportModes.Sea => "container", TransportModes.Air => "cargo", _ => null }));
            }
        }
        return list;
    }

    /// <summary>Kalkış ve inişte rampa, seyirde 36.000 ft (prototipteki live()).</summary>
    public static int Altitude(double progress, bool airborne)
    {
        if (!airborne) return 0;
        var f = Math.Min(Math.Min(progress / 0.08, (1 - progress) / 0.08), 1);
        return (int)Math.Round(Math.Max(0, f) * 36000);
    }

    private void Advance(Cargo c, double scaledSeconds)
    {
        var s = c.Spec;
        var departed = s.Done.Contains("DEP");
        if (!departed || c.D >= c.Path.LengthKm - 1e-6)
        {
            c.Speed = 0;
            return;
        }

        var cap = c.Path.LengthKm;
        // Demiryolu: ara durak (sınır) gümrük serbest işaretlenene kadar geçilmez.
        if (s.Mode == TransportModes.Rail && !s.Done.Contains("CUS"))
            foreach (var km in c.StopKm.Skip(1).Take(c.StopKm.Length - 2))
                if (km >= c.D - 1e-6) { cap = Math.Min(cap, km); break; }

        if (c.D >= cap - 1e-6)
        {
            c.Speed = 0;
            return;
        }

        var next = c.D + CargoSpeed[s.Mode] * scaledSeconds / 3600;
        // Ara durağı tek adımda atlama: adım durakta biter.
        foreach (var km in c.StopKm.Skip(1))
            if (km > c.D + 1e-6) { next = Math.Min(next, km); break; }

        c.D = Math.Min(next, cap);
        c.Speed = CargoSpeed[s.Mode];
    }

    /// <summary>İşaretlenmiş kilometre taşlarına göre taşıtın en az nerede olduğu (yeniden başlatmada kaldığı yer).</summary>
    private static double ReachedKm(CargoSpec s, double[] stopKm, SimPath path)
    {
        if (s.Done.Contains("ARR") || s.Done.Contains("DLV")) return path.LengthKm;
        var km = 0.0;
        foreach (var t in MilestoneCatalog.For(s.Mode).Where(t => t.AutoLocationCode is not null && s.Done.Contains(t.Code)))
        {
            var idx = s.Stops.ToList().FindIndex(x => x.Code == t.AutoLocationCode);
            if (idx > 0) km = Math.Max(km, stopKm[idx]);
        }
        return km;
    }

    private static bool SameStops(CargoSpec a, CargoSpec b) => a.Stops.Select(x => x.Code).SequenceEqual(b.Stops.Select(x => x.Code));

    private void SeedBackground()
    {
        var lane = 0;
        foreach (var pts in FreightRoutes.SeaLanes)
        {
            var path = new SimPath(pts);
            var n = lane == 0 ? 9 : 7;
            for (var j = 0; j < n; j++)
                background.Add(new Mover
                {
                    Id = $"sim:sea:{lane}:{j}", Mode = TransportModes.Sea, Path = path, D = rnd.NextDouble() * path.LengthKm,
                    Dir = rnd.Next(2) == 0 ? 1 : -1, Speed = 15 + rnd.NextDouble() * 19, Label = ShipNames[(lane * 7 + j * 3) % ShipNames.Length]
                });
            lane++;
        }
        for (var i = 0; i < 80; i++)
        {
            var m = new Mover { Id = $"sim:air:{i}", Mode = TransportModes.Air, Path = null!, Speed = 0 };
            NewFlight(m, FreightRoutes.Airports[rnd.Next(FreightRoutes.Airports.Length)].Code);
            m.D = rnd.NextDouble() * m.Path.LengthKm;
            background.Add(m);
        }
        var line = 0;
        foreach (var pts in FreightRoutes.RailLines)
        {
            var path = new SimPath(pts);
            for (var j = 0; j < 4; j++)
                background.Add(new Mover
                {
                    Id = $"sim:rail:{line}:{j}", Mode = TransportModes.Rail, Path = path, D = rnd.NextDouble() * path.LengthKm,
                    Dir = rnd.Next(2) == 0 ? 1 : -1, Speed = 50 + rnd.NextDouble() * 60,
                    Label = FreightRoutes.RailLineNames[line] == "Marmaray" ? $"Marmaray {j + 1}" : $"BT-{rnd.Next(1000, 9999)}"
                });
            line++;
        }
        SeedDenseSea();   // en sonda: hava ve demiryolu dizisi aynı tohumla değişmesin
    }

    /// <summary>Gemi türleri (harita rengi): konteyner, tanker, dökme yük.</summary>
    public static readonly string[] VesselKinds = ["container", "tanker", "bulk"];

    /// <summary>
    /// Ana koridorlarda (Boğazlar, Süveyş, Cebelitarık, Akdeniz) yoğun trafik. Ayrı rastgele üreteç: eski hatlardaki gemiler ve
    /// hava/demiryolu simülasyonu aynı tohumla aynı kalır.
    /// </summary>
    private void SeedDenseSea()
    {
        var r = new Random(rnd.Next());
        var i = 0;
        foreach (var m in background.Where(b => b.Mode == TransportModes.Sea)) m.Kind = VesselKinds[i++ % VesselKinds.Length];
        var lane = 100;
        foreach (var corridor in FreightCorridors.Sea)
        {
            var path = new SimPath(corridor.Points);
            for (var j = 0; j < corridor.Ships; j++)
                background.Add(new Mover
                {
                    Id = $"sim:sea:{lane}:{j}", Mode = TransportModes.Sea, Path = path, D = r.NextDouble() * path.LengthKm,
                    Dir = r.Next(2) == 0 ? 1 : -1, Speed = 18 + r.NextDouble() * 20, Kind = VesselKinds[(j + lane) % VesselKinds.Length],
                    Label = ShipNames[(lane + j * 5) % ShipNames.Length] + " " + (j + 1)
                });
            lane++;
        }
    }

    private void NewFlight(Mover m, string from)
    {
        var a = FreightRoutes.Airports.First(x => x.Code == from);
        var b = a;
        while (b.Code == a.Code) b = FreightRoutes.Airports[rnd.Next(FreightRoutes.Airports.Length)];
        m.Path = SimPath.GreatCircle(a.Lat, a.Lon, b.Lat, b.Lon);
        m.From = a.Code;
        m.To = b.Code;
        m.D = 0;
        m.Speed = 780 + rnd.NextDouble() * 100;
        // Yaklaşık üçte biri kargo uçuşu (kargo filtresi ve uçak tipi için).
        var cargo = rnd.NextDouble() < 0.35;
        m.Kind = cargo ? "cargo" : "pax";
        m.Label = cargo
            ? $"{CargoAirlines[rnd.Next(CargoAirlines.Length)]}{rnd.Next(6000, 9000)} {a.Code}→{b.Code}"
            : $"{Airlines[rnd.Next(Airlines.Length)]}{rnd.Next(100, 6000)} {a.Code}→{b.Code}";
    }
}
