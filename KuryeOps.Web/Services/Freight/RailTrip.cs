namespace KuryeOps.Web.Services.Freight;

public sealed record RailStopRow(string Name, string Role, DateTime? Arrived, DateTime? Departed, TimeSpan? Dwell, bool Waiting);

/// <summary>Sınır geçişi: durum, bekleme, gümrük ve taşıma senedi rejimi (CIM → SMGS yeniden konsinye).</summary>
public sealed record BorderCrossing(string Name, string State, DateTime? ArrivedAt, DateTime? ClearedAt, TimeSpan? Waiting,
    string Regime, bool Reconsigned, bool CustomsCleared);

public sealed record WagonRow(string Number, string? DocumentNumber, string? DocumentKind);

/// <summary>
/// Demiryolu seferinin durak ve bekleme görünümü; kilometre taşlarından hesaplanır: kalkış = DEP, sınıra varış = BRD,
/// sınırdan çıkış = gümrük serbest (CUS; simülasyon treni bundan önce sınırı geçirmez), varış = ARR.
/// </summary>
public sealed record RailTrip(IReadOnlyList<RailStopRow> Stops, BorderCrossing? Border, IReadOnlyList<WagonRow> Wagons)
{
    public static RailTrip For(ShipmentView s, DateTime nowUtc)
    {
        DateTime? At(string c) => s.Milestones.FirstOrDefault(m => m.Code == c && m.Status == MilestoneStatus.Actual)?.ActualAt;
        var dep = At("DEP"); var brd = At("BRD"); var cus = At("CUS"); var arr = At("ARR");
        var smgs = s.Documents.Any(d => d.Kind == "SMGS" && !d.Superseded);
        var regime = smgs ? "SMGS" : "CIM";

        var stops = new List<RailStopRow>();
        BorderCrossing? border = null;
        for (var i = 0; i < s.Stops.Count; i++)
        {
            var st = s.Stops[i];
            if (i == 0) { stops.Add(new RailStopRow(st.Name, "Kalkış", null, dep, null, false)); continue; }
            if (i == s.Stops.Count - 1) { stops.Add(new RailStopRow(st.Name, "Varış", arr, null, null, false)); continue; }
            if (st.Kind == "Border")
            {
                var left = brd is not null ? cus : null;
                var waiting = brd is not null && left is null;
                TimeSpan? dwell = brd is { } b ? (left ?? nowUtc) - b : null;
                stops.Add(new RailStopRow(st.Name, "Sınır", brd, left, dwell, waiting));
                border = new BorderCrossing(st.Name, brd is null ? "Henüz ulaşmadı" : waiting ? "Sınırda bekliyor" : "Geçti",
                    brd, left, dwell, regime, smgs, cus is not null);
                continue;
            }
            var leg = i - 1 < s.Legs.Count ? s.Legs[i - 1] : null;
            var next = i < s.Legs.Count ? s.Legs[i] : null;
            var (a, d) = (leg?.ActualArrival, next?.ActualDeparture);
            stops.Add(new RailStopRow(st.Name, "Ara durak", a, d, a is { } x ? (d ?? nowUtc) - x : null, a is not null && d is null));
        }

        var docs = s.Documents.Where(d => !d.Superseded).ToList();
        var wagons = s.Equipment.Select(w =>
        {
            var doc = docs.FirstOrDefault(d => d.EquipmentNumber == w.Number);
            return new WagonRow(w.Number, doc?.Number, doc?.Kind);
        }).ToList();
        return new RailTrip(stops, border, wagons);
    }

    public static string Duration(TimeSpan? t) => t is not { } x ? "—"
        : x.TotalHours >= 24 ? $"{(int)x.TotalDays} g {x.Hours} sa" : x.TotalMinutes >= 60 ? $"{(int)x.TotalHours} sa {x.Minutes} dk" : $"{Math.Max(0, (int)x.TotalMinutes)} dk";
}
