using KuryeOps.Web.Services;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Configuration;

namespace KuryeOps.Tests;

public class TrackingLinksTests
{
    private sealed class FakeServer(params string[] addresses) : IServer
    {
        public IFeatureCollection Features { get; } = Build(addresses);
        private static FeatureCollection Build(string[] addresses)
        {
            var f = new FeatureCollection();
            var feature = new ServerAddressesFeature();
            foreach (var a in addresses) feature.Addresses.Add(a);
            f.Set<IServerAddressesFeature>(feature);
            return f;
        }
        public Task StartAsync<TContext>(IHttpApplication<TContext> application, CancellationToken cancellationToken) where TContext : notnull => Task.CompletedTask;
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public void Dispose() { }
    }

    private static IConfiguration Config(string? publicBase = null) =>
        new ConfigurationBuilder().AddInMemoryCollection(publicBase is null ? [] : [new("App:PublicBaseUrl", publicBase)]).Build();

    [Fact]
    public void Without_Request_Uses_Server_Address_With_Port()
    {
        var links = new TrackingLinks(Config(), new HttpContextAccessor(), new FakeServer("https://localhost:7005", "http://localhost:5005"));

        Assert.Equal("http://localhost:5005/t/abc", links.For("abc"));
    }

    [Fact]
    public void Configured_Public_Base_Wins()
    {
        var links = new TrackingLinks(Config("https://takip.kuryeops.test/"), new HttpContextAccessor(), new FakeServer("http://localhost:5005"));

        Assert.Equal("https://takip.kuryeops.test/t/abc", links.For("abc"));
    }

    [Fact]
    public void With_Request_Uses_Request_Host()
    {
        var http = new DefaultHttpContext();
        http.Request.Scheme = "http";
        http.Request.Host = new HostString("192.168.1.20", 5005);
        var links = new TrackingLinks(Config(), new HttpContextAccessor { HttpContext = http }, new FakeServer("http://localhost:5005"));

        Assert.Equal("http://192.168.1.20:5005/t/abc", links.For("abc"));
    }
}
