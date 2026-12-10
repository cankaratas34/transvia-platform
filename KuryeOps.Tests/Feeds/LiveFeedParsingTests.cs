using System.Net;
using KuryeOps.Tests.Freight;
using KuryeOps.Web.Services.Feeds;
using KuryeOps.Web.Services.Freight;
using Microsoft.Extensions.Logging.Abstractions;

namespace KuryeOps.Tests.Feeds;

/// <summary>Canlı akışların ayrıştırması ve geri düşüşü. Hiçbir test gerçek ağa çıkmaz (sahte HttpMessageHandler).</summary>
public class LiveFeedParsingTests
{
    private static readonly DateTime Now = FreightTestDb.Now;

    private static string Sample(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Feeds", "Samples", name));

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request);
            return Task.FromResult(respond(request));
        }
    }

    [Fact]
    public void Parses_aisstream_position_report_sample()
    {
        Assert.True(AisStreamFeed.TryParse(Sample("aisstream-position.json"), Now, out var p));
        Assert.Equal("271043210", p.TrackId);
        Assert.Equal(TransportModes.Sea, p.Mode);
        Assert.Equal(40.97521, p.Lat, 5);
        Assert.Equal(28.68234, p.Lon, 5);
        Assert.Equal(12.3 * 1.852, p.SpeedKmh, 2);       // knot → km/sa
        Assert.Equal(312.4, p.Heading, 1);                // TrueHeading 511 = yok → rota (COG)
        Assert.Equal("MARMARA STAR", p.Label);
        Assert.Equal(FeedKind.Live, p.Source);

        // Geçersiz konum (AIS'te 91/181 = bilinmiyor) ve başka ileti türleri düşer.
        Assert.False(AisStreamFeed.TryParse(Sample("aisstream-position.json").Replace("\"Latitude\":40.97521", "\"Latitude\":91"), Now, out _));
        Assert.False(AisStreamFeed.TryParse("{\"MessageType\":\"ShipStaticData\",\"Message\":{}}", Now, out _));
        Assert.False(AisStreamFeed.TryParse("{bozuk", Now, out _));

        var sub = AisStreamFeed.SubscriptionMessage("anahtar", [new BoundingBox(34, 22, 42, 37)]);
        Assert.Contains("\"APIKey\":\"anahtar\"", sub);
        Assert.Contains("\"BoundingBoxes\":[[[34,22],[42,37]]]", sub);
        Assert.Contains("\"FilterMessageTypes\":[\"PositionReport\"]", sub);
    }

    [Fact]
    public void Parses_opensky_state_vector_sample()
    {
        var list = OpenSkyFeed.Parse(Sample("opensky-states.json"), Now);
        Assert.Equal(3, list.Count);                      // konumsuz durum vektörü düşer
        var thy = list.Single(p => p.TrackId == "4bb1c5");
        Assert.Equal("THY6RT", thy.Label);
        Assert.Equal(41.2603, thy.Lat, 4);
        Assert.Equal(28.8146, thy.Lon, 4);
        Assert.Equal(13000, thy.AltitudeFt);              // 3962,4 m → 13.000 ft
        Assert.Equal(231.5 * 3.6, thy.SpeedKmh, 1);
        Assert.Equal(315.2, thy.Heading, 1);
        Assert.Equal(TransportModes.Air, thy.Mode);
        Assert.Equal(0, list.Single(p => p.TrackId == "3c6444").AltitudeFt);   // yerde
        Assert.Equal(179.9, list.Single(p => p.TrackId == "e80451").Lon, 1);    // 180° yakını korunur

        var url = OpenSkyFeed.StatesUrl(new BoundingBox(34, -10, 60, 45));
        Assert.Equal("https://opensky-network.org/api/states/all?lamin=34&lomin=-10&lamax=60&lomax=45", url);
    }

    [Fact]
    public void Parses_digitraffic_train_locations_sample()
    {
        var list = DigitrafficTrainFeed.Parse(Sample("digitraffic-trains.json"), Now, previous: null);
        Assert.Equal(2, list.Count);
        var t = list.Single(p => p.TrackId == "fi:8504");
        Assert.Equal(60.171, t.Lat, 3);
        Assert.Equal(24.94, t.Lon, 2);                    // GeoJSON [lon, lat]
        Assert.Equal(42, t.SpeedKmh);
        Assert.Equal(TransportModes.Rail, t.Mode);
        Assert.Equal("Tren 8504", t.Label);
    }

    [Fact]
    public async Task OpenSky_429_backs_off_and_marks_feed_degraded()
    {
        var handler = new StubHandler(_ =>
        {
            var r = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            r.Headers.Add("X-Rate-Limit-Retry-After-Seconds", "300");
            return r;
        });
        var options = new LiveFeedOptions();
        var feed = new OpenSkyFeed(new HttpClient(handler), options.OpenSky, TimeProvider.System);
        var status = new FeedStatus();
        var world = new SimulatedWorld();
        var supervisor = Supervisor(new FeedOptions { Air = "Live" }, new FixedFactory(feed), status, world);

        var wait = await supervisor.RunOnceAsync(TransportModes.Air, PumpNowhere, CancellationToken.None);

        Assert.Single(handler.Requests);                  // aynı turda tekrar denemez
        Assert.Equal(TimeSpan.FromSeconds(300), wait);    // sunucunun istediği kadar bekler
        var state = status.Get(TransportModes.Air);
        Assert.Equal(FeedKind.Sim, state.Kind);
        Assert.Contains("429", state.Degraded);
        Assert.Equal(FreightBadges.Simulated, status.Badge(TransportModes.Air));
        Assert.True(world.BackgroundEnabled(TransportModes.Air));   // ekran boş kalmaz: simüle trafik geri gelir
    }

    [Fact]
    public async Task Missing_api_key_falls_back_to_simulated_and_badge_says_SIMULASYON()
    {
        var factory = new LiveFeedFactory(new LiveFeedOptions(), new StubHttpFactory(), TimeProvider.System, NullLoggerFactory.Instance);
        Assert.Null(factory.Create(TransportModes.Sea));  // AISStream anahtarı yok
        var status = new FeedStatus();
        var world = new SimulatedWorld();
        var supervisor = Supervisor(new FeedOptions { Sea = "Live" }, factory, status, world);

        var wait = await supervisor.RunOnceAsync(TransportModes.Sea, PumpNowhere, CancellationToken.None);

        Assert.Equal(FeedSupervisor.RetryLive, wait);
        Assert.Equal(FreightBadges.Simulated, status.Badge(TransportModes.Sea));
        Assert.Contains("anahtar", status.Get(TransportModes.Sea).Degraded);
        Assert.True(world.BackgroundEnabled(TransportModes.Sea));
    }

    [Fact]
    public async Task Network_drop_falls_back_to_simulated()
    {
        var handler = new StubHandler(_ => throw new HttpRequestException("ağ yok"));
        var feed = new DigitrafficTrainFeed(new HttpClient(handler), TimeProvider.System);
        var status = new FeedStatus();
        var supervisor = Supervisor(new FeedOptions { Rail = "Live" }, new FixedFactory(feed), status, new SimulatedWorld());

        var wait = await supervisor.RunOnceAsync(TransportModes.Rail, PumpNowhere, CancellationToken.None);

        Assert.Equal(FeedSupervisor.RetryLive, wait);
        Assert.Equal(FreightBadges.Simulated, status.Badge(TransportModes.Rail));
        Assert.Contains("kesildi", status.Get(TransportModes.Rail).Degraded);
        Assert.Equal("KuryeOps-Okul-Projesi", handler.Requests.Single().Headers.GetValues("Digitraffic-User").Single());
    }

    [Fact]
    public async Task Recorder_writes_frames_that_replay_feed_can_load()
    {
        var path = Path.Combine(Path.GetTempPath(), $"ko-replay-{Guid.NewGuid():N}.json");
        var fake = new ListFeed([
            new PositionUpdate("4bb1c5", TransportModes.Air, 41.26, 28.81, 800, 315, 13000, "THY6RT", Now, FeedKind.Live),
            new PositionUpdate("4bb1c5", TransportModes.Air, 41.30, 28.70, 800, 315, 13100, "THY6RT", Now.AddSeconds(5), FeedKind.Live)]);
        var count = await FeedRecorder.RecordAsync(fake, TimeSpan.FromMinutes(10), path, CancellationToken.None);
        Assert.Equal(2, count);
        var frames = ReplayFeed.Load(path);
        Assert.NotNull(frames);
        Assert.Equal(2, frames!.Count);
        Assert.Equal(5, frames[1].T, 1);
        File.Delete(path);
    }

    [Fact]
    public void Live_source_attribution_is_shown_only_while_live()
    {
        var status = new FeedStatus();
        Assert.Null(status.Attribution(TransportModes.Rail));
        status.Set(TransportModes.Rail, "Live", "Digitraffic", FeedKind.Live, null, Now);
        Assert.Contains("CC BY 4.0", status.Attribution(TransportModes.Rail));
        status.Set(TransportModes.Air, "Live", "OpenSky", FeedKind.Live, null, Now);
        Assert.Contains("OpenSky", status.Attribution(TransportModes.Air));
        status.Set(TransportModes.Air, "Live", "Simülasyon", FeedKind.Sim, "429", Now);
        Assert.Null(status.Attribution(TransportModes.Air));
    }

    private static Task PumpNowhere(IPositionFeed feed, CancellationToken ct) => Drain(feed, ct);

    private static async Task Drain(IPositionFeed feed, CancellationToken ct)
    {
        await foreach (var _ in feed.StreamAsync(new FeedFilter(), ct)) { }
    }

    private static FeedSupervisor Supervisor(FeedOptions options, ILiveFeedFactory factory, FeedStatus status, SimulatedWorld world) =>
        new(world, status, options, factory, Path.GetTempPath(), TimeProvider.System, NullLogger.Instance);

    private sealed class FixedFactory(IPositionFeed feed) : ILiveFeedFactory
    {
        public IPositionFeed? Create(string mode) => feed;
    }

    private sealed class StubHttpFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new StubHandler(_ => throw new InvalidOperationException("ağa çıkılmamalı")));
    }

    private sealed class ListFeed(IReadOnlyList<PositionUpdate> items) : IPositionFeed
    {
        public string Name => "liste";
        public FeedKind Kind => FeedKind.Live;
        public string Mode => TransportModes.Air;
        public async IAsyncEnumerable<PositionUpdate> StreamAsync(FeedFilter filter, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            foreach (var i in items) { await Task.Yield(); yield return i; }
        }
    }
}
