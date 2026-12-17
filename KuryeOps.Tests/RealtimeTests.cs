using System.Security.Claims;
using System.Text.Encodings.Web;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Notifications;
using KuryeOps.Web.Services.Orders;
using KuryeOps.Web.Services.Realtime;
using KuryeOps.Web.Services.Webhooks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace KuryeOps.Tests;

public class RealtimeTests
{
    private static readonly string TokenA = new('a', 64);
    private static readonly string TokenB = new('b', 64);
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(1.5);

    /// <summary>Test kimliği: "X-Test-Role" ve "X-Test-Merchant" başlıklarından. Başlık yoksa anonim.</summary>
    private sealed class HeaderAuth(IOptionsMonitor<AuthenticationSchemeOptions> o, ILoggerFactory l, UrlEncoder e)
        : AuthenticationHandler<AuthenticationSchemeOptions>(o, l, e)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var role = Request.Headers["X-Test-Role"].ToString();
            if (role.Length == 0) return Task.FromResult(AuthenticateResult.NoResult());
            var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, "u-" + role), new(ClaimTypes.Role, role) };
            var merchant = Request.Headers["X-Test-Merchant"].ToString();
            if (merchant.Length > 0) claims.Add(new Claim(AppClaims.MerchantId, merchant));
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(
                new ClaimsPrincipal(new ClaimsIdentity(claims, "Test")), "Test")));
        }
    }

    private sealed class KnownTokens : ITrackingTokenCheck
    {
        public Task<bool> ExistsAsync(string? token, CancellationToken ct = default) => Task.FromResult(token == TokenA || token == TokenB);
    }

    private sealed class Server : IAsyncDisposable
    {
        public required WebApplication App { get; init; }
        public required TestServer Test { get; init; }
        public IRealtimePublisher Publisher => App.Services.GetRequiredService<IRealtimePublisher>();

        public async Task<HubConnection> ConnectAsync(string path, string? role = null, int? merchant = null)
        {
            var connection = new HubConnectionBuilder()
                .WithUrl("http://localhost" + path, o =>
                {
                    o.Transports = HttpTransportType.LongPolling;
                    o.HttpMessageHandlerFactory = _ => Test.CreateHandler();
                    if (role is not null) o.Headers["X-Test-Role"] = role;
                    if (merchant is not null) o.Headers["X-Test-Merchant"] = merchant.ToString()!;
                })
                .Build();
            await connection.StartAsync();
            return connection;
        }

        public async ValueTask DisposeAsync() => await App.DisposeAsync();
    }

    private static async Task<Server> StartAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Services.AddAuthentication("Test").AddScheme<AuthenticationSchemeOptions, HeaderAuth>("Test", null);
        builder.Services.AddAuthorization();
        builder.Services.AddSignalR();
        builder.Services.AddSingleton<IRealtimePublisher, RealtimePublisher>();
        builder.Services.AddSingleton<ITrackingTokenCheck, KnownTokens>();
        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapHub<OpsHub>(OpsHub.Path);
        app.MapHub<TrackHub>(TrackHub.Path);
        await app.StartAsync();
        return new Server { App = app, Test = app.GetTestServer() };
    }

    private static TaskCompletionSource<string> Listen(HubConnection connection, string method)
    {
        var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<System.Text.Json.JsonElement>(method, payload => tcs.TrySetResult(payload.GetRawText()));
        return tcs;
    }

    private static async Task<bool> Arrives(Task task) => await Task.WhenAny(task, Task.Delay(Wait)) == task;

    [Fact]
    public async Task Track_Group_Is_Bound_To_Token()
    {
        await using var server = await StartAsync();
        await using var a = await server.ConnectAsync($"{TrackHub.Path}?token={TokenA}");
        await using var b = await server.ConnectAsync($"{TrackHub.Path}?token={TokenB}");
        var gotA = Listen(a, RealtimeEvents.TrackingChanged);
        var gotB = Listen(b, RealtimeEvents.TrackingChanged);

        await server.Publisher.OrderChangedAsync(1, "KO-1", "OnTheWay", TokenA);

        Assert.True(await Arrives(gotA.Task));
        Assert.Contains("OnTheWay", await gotA.Task);
        Assert.False(await Arrives(gotB.Task));   // B, A'nın olayını görmez

        // İstemci başka bir token'a abone olamaz: hub'da çağrılabilir yöntem yok.
        await Assert.ThrowsAsync<HubException>(() => b.InvokeAsync("Subscribe", TokenA));
        await Assert.ThrowsAsync<HubException>(() => b.InvokeAsync("AddToGroupAsync", TokenA));
    }

    [Theory]
    [InlineData("")]                      // token yok
    [InlineData("zzz")]                   // bozuk
    public async Task Track_Hub_Closes_Unknown_Or_Broken_Token(string token)
    {
        await using var server = await StartAsync();
        var unknown = new string('c', 64);
        var connection = await server.ConnectAsync($"{TrackHub.Path}?token={(token.Length == 0 ? unknown : token)}");
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.Closed += _ => { closed.TrySetResult(); return Task.CompletedTask; };
        if (connection.State != HubConnectionState.Disconnected) Assert.True(await Arrives(closed.Task));
        await connection.DisposeAsync();
    }

    [Fact]
    public async Task Ops_Hub_Filters_By_Merchant()
    {
        await using var server = await StartAsync();
        await using var admin = await server.ConnectAsync(OpsHub.Path, Roles.Admin);
        await using var dispatcher = await server.ConnectAsync(OpsHub.Path, Roles.Dispatcher);
        await using var own = await server.ConnectAsync(OpsHub.Path, Roles.MerchantStaff, merchant: 1);
        await using var other = await server.ConnectAsync(OpsHub.Path, Roles.MerchantStaff, merchant: 2);
        var gotAdmin = Listen(admin, RealtimeEvents.OrderChanged);
        var gotDispatcher = Listen(dispatcher, RealtimeEvents.OrderChanged);
        var gotOwn = Listen(own, RealtimeEvents.OrderChanged);
        var gotOther = Listen(other, RealtimeEvents.OrderChanged);
        var otherMoves = Listen(other, RealtimeEvents.CourierMoved);

        await server.Publisher.OrderChangedAsync(1, "KO-1", "Packed", TokenA);
        await server.Publisher.CourierMovedAsync(7, [TokenA]);

        Assert.True(await Arrives(gotAdmin.Task));
        Assert.True(await Arrives(gotDispatcher.Task));
        Assert.True(await Arrives(gotOwn.Task));
        Assert.Contains("KO-1", await gotOwn.Task);
        Assert.False(await Arrives(gotOther.Task));     // başka mağaza siparişi görmez
        Assert.False(await Arrives(otherMoves.Task));   // kurye konumu yalnızca operasyona
    }

    [Fact]
    public async Task Mode_Operators_Get_Only_Their_Modes_Shipments()
    {
        await using var server = await StartAsync();
        await using var sea = await server.ConnectAsync(OpsHub.Path, Roles.SeaOperator);
        await using var air = await server.ConnectAsync(OpsHub.Path, Roles.AirOperator);
        await using var dispatcher = await server.ConnectAsync(OpsHub.Path, Roles.Dispatcher);
        await using var admin = await server.ConnectAsync(OpsHub.Path, Roles.Admin);
        var seaGot = Listen(sea, RealtimeShipmentEvents.ShipmentChanged);
        var airGot = Listen(air, RealtimeShipmentEvents.ShipmentChanged);
        var dispatcherGot = Listen(dispatcher, RealtimeShipmentEvents.ShipmentChanged);
        var adminGot = Listen(admin, RealtimeShipmentEvents.ShipmentChanged);
        var seaOrders = Listen(sea, RealtimeEvents.OrderChanged);

        var events = new RealtimeShipmentEvents(server.App.Services.GetRequiredService<IHubContext<OpsHub>>(),
            server.App.Services.GetRequiredService<IHubContext<TrackHub>>(), NullLogger<RealtimeShipmentEvents>.Instance);
        await events.ShipmentChangedAsync(new KuryeOps.Web.Models.Entities.Shipment
        {
            Mode = "sea", ReferenceNo = "S-1", MerchantId = 1, TrackingToken = TokenA, Status = "Booked"
        });
        await server.Publisher.OrderChangedAsync(1, "KO-1", "Packed", TokenA);

        Assert.True(await Arrives(seaGot.Task));
        Assert.True(await Arrives(adminGot.Task));
        Assert.False(await Arrives(airGot.Task));          // başka mod
        Assert.False(await Arrives(dispatcherGot.Task));   // kurye operasyonu yük görmez
        Assert.False(await Arrives(seaOrders.Task));       // deniz operatörü kurye siparişi görmez
    }

    [Theory]
    [InlineData(null)]                    // anonim
    [InlineData(Roles.Courier)]
    [InlineData(Roles.MerchantStaff)]     // mağazasız personel
    public async Task Ops_Hub_Rejects_Others(string? role)
    {
        await using var server = await StartAsync();
        Exception? error = null;
        HubConnection? connection = null;
        try { connection = await server.ConnectAsync(OpsHub.Path, role); }
        catch (Exception ex) { error = ex; }
        if (connection is not null)
        {
            var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            connection.Closed += _ => { closed.TrySetResult(); return Task.CompletedTask; };
            if (connection.State != HubConnectionState.Disconnected) Assert.True(await Arrives(closed.Task));
            await connection.DisposeAsync();
        }
        else Assert.NotNull(error);
    }

    private sealed class Recording : IRealtimePublisher
    {
        public List<(int? Merchant, string OrderNo, string Status, string? Token)> Orders { get; } = [];
        public Task OrderChangedAsync(int? merchantId, string orderNo, string status, string? trackingToken, CancellationToken ct = default)
        {
            Orders.Add((merchantId, orderNo, status, trackingToken));
            return Task.CompletedTask;
        }
        public Task CourierMovedAsync(int courierId, IReadOnlyCollection<string> trackingTokens, CancellationToken ct = default) => Task.CompletedTask;
        public Task SlaChangedAsync(CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class NoAssign : ICourierAssignmentService
    {
        public Task<int?> AssignAsync(int orderId, CancellationToken ct = default) => Task.FromResult<int?>(null);
    }

    [Fact]
    public async Task Status_Change_Publishes_To_Hub()
    {
        using var db = TestDb.Create();
        TestDb.SeedOrderScenario(db, "Created");
        var recording = new Recording();
        var machine = new OrderStateMachine(db, new NoAssign(), new NullNotificationService(), new NullWebhookDispatcher(),
            TimeProvider.System, NullLogger<OrderStateMachine>.Instance, recording);

        var ok = await machine.TransitionAsync(1, "Preparing", Roles.MerchantStaff, "u1", null);
        var rejected = await machine.TransitionAsync(1, "Delivered", Roles.MerchantStaff, "u1", null);

        Assert.True(ok.Ok);
        Assert.False(rejected.Ok);
        var sent = Assert.Single(recording.Orders);   // reddedilen geçiş yayınlanmaz
        Assert.Equal((1, "KO-1", "Preparing", TokenA), sent);
    }

    [Fact]
    public async Task Publisher_Swallows_Hub_Errors()
    {
        var failing = new FailingHub<OpsHub>();
        var publisher = new RealtimePublisher(failing, new FailingHub<TrackHub>(), NullLogger<RealtimePublisher>.Instance);
        await publisher.OrderChangedAsync(1, "KO-1", "Packed", TokenA);   // fırlatmaz
        await publisher.SlaChangedAsync();
        Assert.True(failing.Called);
    }

    private sealed class FailingHub<T> : IHubContext<T> where T : Hub
    {
        public bool Called { get; private set; }
        public IHubClients Clients => new FailingClients(this);
        public IGroupManager Groups => throw new NotSupportedException();
        private sealed class FailingClients(FailingHub<T> owner) : IHubClients
        {
            private IClientProxy Fail() { owner.Called = true; throw new InvalidOperationException("bağlantı yok"); }
            public IClientProxy All => Fail();
            public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => Fail();
            public IClientProxy Client(string connectionId) => Fail();
            public IClientProxy Clients(IReadOnlyList<string> connectionIds) => Fail();
            public IClientProxy Group(string groupName) => Fail();
            public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => Fail();
            public IClientProxy Groups(IReadOnlyList<string> groupNames) => Fail();
            public IClientProxy User(string userId) => Fail();
            public IClientProxy Users(IReadOnlyList<string> userIds) => Fail();
        }
    }
}
