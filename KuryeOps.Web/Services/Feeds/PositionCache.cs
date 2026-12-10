using System.Collections.Concurrent;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Web.Services.Feeds;

public interface IPositionCache
{
    void Upsert(PositionUpdate update);
    PositionUpdate? Get(string trackId);
    /// <summary>Bizim taşıtımızın (TransportUnits) son simüle konumu.</summary>
    PositionUpdate? ForUnit(int unitId);
    /// <summary>Moddaki, kutunun içindeki, son 10 dakikada güncellenmiş taşıtlar.</summary>
    IReadOnlyList<PositionUpdate> Latest(string mode, BoundingBox box);
    /// <summary>Taşıtın verilen andan sonraki konumları (coğrafi çit denetimi; adım arası atlanmasın).</summary>
    IReadOnlyList<PositionUpdate> Trail(string trackId, DateTime sinceUtc);
}

/// <summary>
/// Bellekteki konum tablosu (tekil). Geçersiz koordinat (|lat| &gt; 90, |lon| &gt; 180, NaN) yazılmaz.
/// Her taşıt için son 32 konum tutulur; 10 dakikadır sesi çıkmayan taşıt listelerde görünmez.
/// </summary>
public sealed class PositionCache(TimeProvider clock) : IPositionCache
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(10);
    private const int TrailLength = 32;

    private sealed class Entry
    {
        public PositionUpdate Latest = null!;
        public readonly Queue<PositionUpdate> Trail = new();
    }

    private readonly ConcurrentDictionary<string, Entry> entries = new();
    private readonly ConcurrentDictionary<int, string> units = new();

    public void Upsert(PositionUpdate u)
    {
        if (!Geo.IsValid(u.Lat, u.Lon) || string.IsNullOrEmpty(u.TrackId)) return;
        var e = entries.GetOrAdd(u.TrackId, _ => new Entry());
        lock (e)
        {
            e.Latest = u;
            e.Trail.Enqueue(u);
            while (e.Trail.Count > TrailLength) e.Trail.Dequeue();
        }
        if (u.UnitId is { } id) units[id] = u.TrackId;
    }

    public PositionUpdate? Get(string trackId) =>
        entries.TryGetValue(trackId, out var e) && Fresh(e.Latest) ? e.Latest : null;

    public PositionUpdate? ForUnit(int unitId) => units.TryGetValue(unitId, out var t) ? Get(t) : null;

    public IReadOnlyList<PositionUpdate> Latest(string mode, BoundingBox box)
    {
        var list = new List<PositionUpdate>();
        foreach (var e in entries.Values)
        {
            var p = e.Latest;
            if (p is not null && p.Mode == mode && Fresh(p) && box.Contains(p.Lat, p.Lon)) list.Add(p);
        }
        return list;
    }

    public IReadOnlyList<PositionUpdate> Trail(string trackId, DateTime sinceUtc)
    {
        if (!entries.TryGetValue(trackId, out var e)) return [];
        lock (e) return e.Trail.Where(p => p.AtUtc >= sinceUtc).ToList();
    }

    private bool Fresh(PositionUpdate p) => clock.GetUtcNow().UtcDateTime - p.AtUtc <= MaxAge;
}
