using KuryeOps.Web.Services.Freight;
namespace KuryeOps.Web.Services.Demo.Seed;

/// <summary>Üretilen geçmiş kurye siparişi. Zamanlar sipariş alanındaki gibi yerel (İstanbul) saat.</summary>
public sealed record GeneratedOrder(string OrderNo, DateTime CreatedAt, string District, string Outcome, decimal Value, int Minutes,
    string Courier, int? Rating, int SlaMinutes)
{
    public bool Delivered => Outcome is "deliveredOnTime" or "deliveredLate";
    public DateTime PromisedAt => CreatedAt.AddMinutes(SlaMinutes);
    public DateTime? DeliveredAt => Delivered ? CreatedAt.AddMinutes(Minutes) : null;
}

/// <summary>
/// orderProfiles'tan deterministik geçmiş: tek kaynak <c>new Random(rngSeed)</c>. Bugün hariç <c>historyDays</c> gün geriye,
/// hafta içi/sonu adedi, saat ve ilçe ağırlıkları, sonuç dağılımı, tutar ve süre aralıkları, kurye havuzu, puan.
/// Numara <c>KO-{startSeq + i}</c>; <c>prefix</c> yalnızca doğrulama içindir. Gelecekte zaman üretmez.
/// </summary>
public static class OrderGenerator
{
    public static IReadOnlyList<GeneratedOrder> Generate(OrderProfile p, DateOnly todayIstanbul, TimeProvider clock)
    {
        var rnd = new Random(p.RngSeed);
        var now = TrTime.Now(clock);
        // Sözlük sırası JSON'daki sıradır; yine de sıralı anahtar listesiyle seçim yapılır (deterministik).
        var districts = p.DistrictWeights.OrderBy(k => k.Key, StringComparer.Ordinal).ToList();
        var outcomes = p.Outcome.OrderBy(k => k.Key, StringComparer.Ordinal).ToList();
        var ratings = p.Ratings.OrderBy(k => k.Key, StringComparer.Ordinal).ToList();
        var hours = p.HourWeights.Select((w, h) => new KeyValuePair<string, double>(h.ToString(), w)).ToList();
        var list = new List<GeneratedOrder>();
        var seq = p.StartSeq;
        for (var d = p.HistoryDays; d >= 1; d--)
        {
            var day = todayIstanbul.AddDays(-d);
            var count = day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday ? p.PerWeekend : p.PerWeekday;
            for (var i = 0; i < count; i++)
            {
                var hour = int.Parse(Pick(rnd, hours));
                var created = day.ToDateTime(new TimeOnly(hour, rnd.Next(60), rnd.Next(60)));
                var district = Pick(rnd, districts);
                var outcome = Pick(rnd, outcomes);
                var value = Math.Round(p.OrderValueTry[0] + (decimal)rnd.NextDouble() * (p.OrderValueTry[1] - p.OrderValueTry[0]), 2);
                var minutes = outcome switch
                {
                    "deliveredOnTime" => rnd.Next(Math.Min(p.AvgMinutes[0], p.SlaMinutes), Math.Min(p.AvgMinutes[1], p.SlaMinutes) + 1),
                    "deliveredLate" => p.SlaMinutes + rnd.Next(5, 46),
                    _ => rnd.Next(p.AvgMinutes[0], p.AvgMinutes[1] + 1)
                };
                var courier = p.CourierPool[rnd.Next(p.CourierPool.Count)];
                int? rating = outcome.StartsWith("delivered", StringComparison.Ordinal) ? int.Parse(Pick(rnd, ratings)) : null;
                var order = new GeneratedOrder($"KO-{seq++}", created, district, outcome, value, minutes, courier, rating, p.SlaMinutes);
                if (!order.OrderNo.StartsWith(p.Prefix, StringComparison.Ordinal))
                    throw new InvalidDataException($"{order.OrderNo} '{p.Prefix}' önekiyle başlamıyor ({p.Company}).");
                // Dün akşamki bir siparişin teslimi "şimdi"den sonraya düşmesin.
                if ((order.DeliveredAt ?? order.CreatedAt) > now) order = order with { Minutes = Math.Max(1, (int)(now - created).TotalMinutes) };
                list.Add(order);
            }
        }
        return list;
    }

    private static string Pick(Random rnd, IReadOnlyList<KeyValuePair<string, double>> weights)
    {
        var total = weights.Sum(w => w.Value);
        var x = rnd.NextDouble() * total;
        foreach (var w in weights)
        {
            if (w.Value <= 0) continue;
            if ((x -= w.Value) < 0) return w.Key;
        }
        return weights.Last(w => w.Value > 0).Key;
    }
}
