using System.Text.Json;

namespace KuryeOps.Web.Services.Feeds;

/// <summary>
/// Canlı akıştan kayıt: verilen süre boyunca gelen konumları saniyelik karelere toplar ve ReplayFeed'in okuduğu
/// <c>data/replay/&lt;mod&gt;.json</c> biçiminde yazar (Feeds:{Mod}=Replay ile anahtarsız, internetsiz gösterim).
/// </summary>
public static class FeedRecorder
{
    public static async Task<int> RecordAsync(IPositionFeed feed, TimeSpan duration, string path, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(duration);
        var frames = new SortedDictionary<double, List<PositionUpdate>>();
        DateTime? start = null;
        var count = 0;
        try
        {
            await foreach (var p in feed.StreamAsync(new FeedFilter(), cts.Token))
            {
                start ??= p.AtUtc;
                var t = Math.Max(0, Math.Round((p.AtUtc - start.Value).TotalSeconds));
                if (!frames.TryGetValue(t, out var list)) frames[t] = list = [];
                list.RemoveAll(x => x.TrackId == p.TrackId);
                list.Add(p with { UnitId = null });
                count++;
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }   // süre doldu
        catch (FeedBackoffException) when (count > 0) { }                             // eldekini yine yaz

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var data = frames.Select(f => new ReplayFeed.Frame(f.Key, f.Value)).ToList();
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(data, new JsonSerializerOptions(JsonSerializerDefaults.Web)), ct);
        return count;
    }
}
