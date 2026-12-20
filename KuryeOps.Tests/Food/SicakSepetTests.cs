using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using KuryeOps.SicakSepet.Controllers;
using KuryeOps.SicakSepet.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace KuryeOps.Tests.Food;

/// <summary>Faz 4: Sıcak Sepet sitesi. Transvia sahte istemciyle; giriş, yaka, adres değişimi, minimum sepet, takip.</summary>
public class SicakSepetTests
{
    private const string Password = "Test-Site-Parola-9!";

    private sealed class FakeFood : ITransviaFood
    {
        public static readonly Restaurant A01 = new("YR-A01", "Közcü", "Anadolu", "Kadıköy", "Göztepe", "kebap", 20, 250,
            [new MenuItem(1, "Adana kebap", 420), new MenuItem(2, "Ayran", 55)]);
        public static readonly Restaurant E01 = new("YR-E01", "Ocakbaşı", "Avrupa", "Beşiktaş", "Levent", "kebap", 25, 200,
            [new MenuItem(3, "Urfa kebap", 400)]);
        public readonly List<(string Email, string Code, int Hood, string Line)> Placed = [];
        public string? PlaceError;
        public string OrderStatus = "PickedUp";
        public string? Token = "tok-ym-80001";
        public string CustomerLine = "Moda Cd. No: 18";
        public bool Ready => true;

        // API ham telefonu ve Transvia'nın biçimlediği PhoneDisplay'i döner (madde 19).
        public Task<ApiResult<Customer>> CustomerAsync(string email, CancellationToken ct = default) =>
            Task.FromResult(email == "elif@sicak-sepet.example"
                ? new ApiResult<Customer>(new Customer(email, "Elif Akın", "+905320000101", "Anadolu", 10, "Kadıköy", "Moda", CustomerLine,
                    KuryeOps.Web.Services.PhoneFormat.Display("+905320000101")), null)
                : new ApiResult<Customer>(null, "order.not_found", HttpStatusCode.NotFound));

        public Task<ApiResult<List<District>>> DistrictsAsync(CancellationToken ct = default) => Task.FromResult(new ApiResult<List<District>>(
        [
            new District(1, "Kadıköy", "Anadolu", [new Hood(10, "Moda"), new Hood(11, "Göztepe")]),
            new District(2, "Beşiktaş", "Avrupa", [new Hood(20, "Levent")])
        ], null));

        public Task<ApiResult<List<Restaurant>>> RestaurantsAsync(string side, CancellationToken ct = default) =>
            Task.FromResult(new ApiResult<List<Restaurant>>(new[] { A01, E01 }.Where(r => r.Side == side).Select(r => r with { Menu = null }).ToList(), null));

        public Task<ApiResult<Restaurant>> RestaurantAsync(string code, CancellationToken ct = default) =>
            Task.FromResult(new[] { A01, E01 }.FirstOrDefault(r => r.Code == code) is { } r ? new ApiResult<Restaurant>(r, null) : new ApiResult<Restaurant>(null, "order.not_found", HttpStatusCode.NotFound));

        public Task<ApiResult<string>> PlaceAsync(string email, string restaurantCode, IEnumerable<(int MenuItemId, int Quantity)> items, int neighborhoodId, string addressLine, CancellationToken ct = default)
        {
            if (PlaceError is { } e) return Task.FromResult(new ApiResult<string>(null, e, HttpStatusCode.UnprocessableEntity));
            Placed.Add((email, restaurantCode, neighborhoodId, addressLine));
            return Task.FromResult(new ApiResult<string>("YM-80001", null));
        }

        // Sipariş sayfası verilen siparişin adresini gösterir (madde 14): son verilen sipariş varsa onun mahallesi ve açık adresi.
        public Task<ApiResult<FoodOrder>> OrderAsync(string trackingNo, string email, CancellationToken ct = default) =>
            Task.FromResult(trackingNo == "YM-80001" && email == "elif@sicak-sepet.example"
                ? new ApiResult<FoodOrder>(Order(), null)
                : new ApiResult<FoodOrder>(null, "order.not_found", HttpStatusCode.NotFound));

        private FoodOrder Order()
        {
            var last = Placed.LastOrDefault();
            var hood = last.Hood == 11 ? "Göztepe" : "Moda";
            return new FoodOrder("YM-80001", OrderStatus, OrderStatus == "Delivered" ? 6 : 4, "YR-A01", "Közcü", "Göztepe, Kadıköy", "Kadıköy", hood,
                last.Line ?? "Moda Cd. No: 18", "+905320000101", "Yusuf", new DateTime(2026, 12, 19, 12, 0, 0), new DateTime(2026, 12, 19, 12, 45, 0),
                OrderStatus == "Delivered" ? new DateTime(2026, 12, 19, 12, 40, 0) : null, null, 475, [new OrderLine("Adana kebap", 1, 420)],
                null, Token, KuryeOps.Web.Services.PhoneFormat.Display("+905320000101"));
        }

        public Task<ApiResult<List<FoodOrder>>> OrdersAsync(string email, CancellationToken ct = default) =>
            Task.FromResult(new ApiResult<List<FoodOrder>>([Order()], null));
    }

    private sealed class Site(HttpClient client, FakeFood food)
    {
        public FakeFood Food { get; } = food;
        private readonly Dictionary<string, string> cookies = [];

        public async Task<(HttpStatusCode Status, string Html, HttpResponseMessage Res)> SendAsync(HttpMethod m, string path, Dictionary<string, string>? form = null)
        {
            var req = new HttpRequestMessage(m, path);
            if (form is not null) req.Content = new FormUrlEncodedContent(form);
            if (cookies.Count > 0) req.Headers.Add("Cookie", string.Join("; ", cookies.Select(c => $"{c.Key}={c.Value}")));
            var res = await client.SendAsync(req);
            if (res.Headers.TryGetValues("Set-Cookie", out var set))
                foreach (var c in set) { var kv = c.Split(';')[0].Split('=', 2); cookies[kv[0]] = kv[1]; }
            return (res.StatusCode, await res.Content.ReadAsStringAsync(), res);
        }

        public Task<(HttpStatusCode Status, string Html, HttpResponseMessage Res)> GetAsync(string path) => SendAsync(HttpMethod.Get, path);

        public async Task<(HttpStatusCode Status, string Html, HttpResponseMessage Res)> PostAsync(string page, string path, Dictionary<string, string> form)
        {
            var (_, html, _) = await GetAsync(page);
            form["__RequestVerificationToken"] = Regex.Match(html, "name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"").Groups[1].Value;
            return await SendAsync(HttpMethod.Post, path, form);
        }

        public Task<(HttpStatusCode, string, HttpResponseMessage)> LoginAsync(string password = Password) =>
            PostAsync("/giris", "/giris", new() { ["Email"] = "elif@sicak-sepet.example", ["Password"] = password });
    }

    private static async Task<Site> Start(Action<FakeFood>? setup = null, string? publicBaseUrl = "http://transvia.test")
    {
        var food = new FakeFood();
        setup?.Invoke(food);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development", ApplicationName = typeof(SiteController).Assembly.GetName().Name });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Seed:DemoPassword"] = Password, ["Transvia:PublicBaseUrl"] = publicBaseUrl });
        builder.Services.Configure<TransviaOptions>(builder.Configuration.GetSection(TransviaOptions.Section));
        builder.Services.AddControllersWithViews().AddApplicationPart(typeof(SiteController).Assembly);
        builder.Services.Configure<Microsoft.Extensions.WebEncoders.WebEncoderOptions>(o =>
            o.TextEncoderSettings = new System.Text.Encodings.Web.TextEncoderSettings(System.Text.Unicode.UnicodeRanges.All));
        builder.Services.AddDistributedMemoryCache();
        builder.Services.AddSession();
        builder.Services.AddSingleton<ITransviaFood>(food);
        builder.Services.AddSingleton<DemoLogin>();
        var app = builder.Build();
        app.UseStatusCodePagesWithReExecute("/hata/{0}");
        app.UseRouting();
        app.UseSession();
        app.MapControllers();
        await app.StartAsync();
        return new Site(app.GetTestClient(), food);
    }

    [Fact]
    public async Task Wrong_Password_Is_Refused_Without_Saying_Which_Field()
    {
        var s = await Start();
        var (status, html, _) = await s.LoginAsync("yanlis-parola");
        Assert.Equal(HttpStatusCode.Unauthorized, status);
        Assert.Contains("E-posta ya da şifre hatalı", html);
        Assert.DoesNotContain(Password, html);
        var (unknown, unknownHtml, _) = await s.PostAsync("/giris", "/giris", new() { ["Email"] = "yok@ornek.com", ["Password"] = Password });
        Assert.Equal(HttpStatusCode.Unauthorized, unknown);
        Assert.Contains("E-posta ya da şifre hatalı", unknownHtml);
        Assert.Equal(HttpStatusCode.Redirect, (await s.GetAsync("/")).Status);
    }

    [Fact]
    public async Task Customer_Sees_Only_Own_Side_And_The_Delivery_Address_Line()
    {
        var s = await Start();
        Assert.Equal(HttpStatusCode.Redirect, (await s.LoginAsync()).Item1);
        var (_, home, _) = await s.GetAsync("/");
        Assert.Contains("Teslimat adresi: Kadıköy, Moda", home);
        Assert.Contains("Adresi değiştir", home);
        Assert.Contains("Közcü", home);
        Assert.DoesNotContain("Ocakbaşı", home);
        Assert.Equal(HttpStatusCode.NotFound, (await s.GetAsync("/restoran/YR-E01")).Status);
    }

    [Fact]
    public async Task Changing_To_The_Other_Side_Empties_The_Cart_With_A_Warning()
    {
        var s = await Start();
        await s.LoginAsync();
        await s.PostAsync("/restoran/YR-A01", "/sepet/ekle", new() { ["code"] = "YR-A01", ["item"] = "1", ["qty"] = "1" });
        Assert.Contains("Adana kebap", (await s.GetAsync("/sepet")).Html);

        var (status, _, _) = await s.PostAsync("/adres", "/adres", new() { ["hood"] = "20", ["street"] = "Büyükdere Cd. 1" });
        Assert.Equal(HttpStatusCode.Redirect, status);
        var (_, home, _) = await s.GetAsync("/");
        Assert.Contains("Yaka değişti. Sepetiniz boşaltıldı", home);
        Assert.Contains("Ocakbaşı", home);
        Assert.DoesNotContain("Közcü", home);
        Assert.Contains("Sepet boş", (await s.GetAsync("/sepet")).Html);
    }

    [Fact]
    public async Task Below_Minimum_Basket_Warns_And_Does_Not_Call_Transvia()
    {
        var s = await Start();
        await s.LoginAsync();
        await s.PostAsync("/restoran/YR-A01", "/sepet/ekle", new() { ["code"] = "YR-A01", ["item"] = "2", ["qty"] = "1" });
        var (_, cart, _) = await s.GetAsync("/sepet");
        Assert.Contains("en az sepetinin", cart);
        Assert.Contains("Ödeme kapıda yapılır. Bu bir demo sitesidir.", cart);
        var (status, _, _) = await s.PostAsync("/sepet", "/sepet/siparis", new());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, status);
        Assert.Empty(s.Food.Placed);
    }

    [Fact]
    public async Task Order_Is_Placed_With_The_Chosen_Address_And_Tracked()
    {
        var s = await Start();
        await s.LoginAsync();
        await s.PostAsync("/restoran/YR-A01", "/sepet/ekle", new() { ["code"] = "YR-A01", ["item"] = "1", ["qty"] = "1" });
        var (status, _, res) = await s.PostAsync("/sepet", "/sepet/siparis", new());
        Assert.Equal(HttpStatusCode.Redirect, status);
        Assert.Equal("/siparis/YM-80001", res.Headers.Location!.ToString());
        Assert.Equal(("elif@sicak-sepet.example", "YR-A01", 10, "Moda Cd. No: 18"), s.Food.Placed.Single());

        var (_, page, _) = await s.GetAsync("/siparis/YM-80001");
        Assert.Contains("Siparişi aldı", page);
        Assert.Contains("Yusuf", page);
        Assert.Contains("yaklaşık 12:45", page);
        Assert.Contains("+90 532 000 01 01", WebUtility.HtmlDecode(page));   // madde 19: ekran biçimi ('+' HTML'de &#x2B;)
        Assert.Contains("data-refresh=\"/siparis/YM-80001?parca=true\"", page);
        var (_, part, _) = await s.GetAsync("/siparis/YM-80001?parca=true");
        Assert.DoesNotContain("<html", part);
        Assert.Equal(HttpStatusCode.NotFound, (await s.GetAsync("/siparis/YM-99999")).Status);
        Assert.Equal(HttpStatusCode.Redirect, (await s.GetAsync("/takip?no=ym-80001")).Status);
    }

    [Fact]
    public async Task Server_Side_Rejection_Is_Shown_In_Plain_Words()
    {
        var s = await Start();
        await s.LoginAsync();
        s.Food.PlaceError = "food.err.side";
        await s.PostAsync("/restoran/YR-A01", "/sepet/ekle", new() { ["code"] = "YR-A01", ["item"] = "1", ["qty"] = "1" });
        var (status, html, _) = await s.PostAsync("/sepet", "/sepet/siparis", new());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, status);
        Assert.Contains("yakasına teslimat yapmıyor", html);
    }

    [Fact]
    public async Task English_Cookie_Is_Ignored_And_Switch_Is_Gone()
    {
        var s = await Start();
        await s.GetAsync("/dil/en?donus=/giris");
        var (_, html, _) = await s.GetAsync("/giris");
        Assert.Contains("Giriş yap", html);
        Assert.Contains("lang=\"tr\"", html);
        Assert.DoesNotContain("Sign in", html);
        Assert.DoesNotContain("/dil/", html);   // düğme yok
    }

    // ------------------------------------------------------------------ istemci ve metinler

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public HttpRequestMessage? Last;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Last = request;
            return Task.FromResult(respond(request));
        }
    }

    private static TransviaFoodClient Client(Handler h, string? key = "ko_growth_test") =>
        new(new HttpClient(h), Options.Create(new TransviaOptions { BaseUrl = "http://transvia.test", ApiKey = key }), NullLogger<TransviaFoodClient>.Instance);

    [Fact]
    public async Task Client_Maps_Problem_Codes_And_Sends_The_Key()
    {
        var h = new Handler(_ => new HttpResponseMessage(HttpStatusCode.UnprocessableEntity)
        {
            Content = new StringContent(JsonSerializer.Serialize(new { title = "x", detail = "y", code = "food.err.side" }), System.Text.Encoding.UTF8, "application/problem+json")
        });
        var r = await Client(h).PlaceAsync("elif@sicak-sepet.example", "YR-E01", [(3, 1)], 10, "Moda");
        Assert.Equal("food.err.side", r.ErrorKey);
        Assert.Equal("http://transvia.test/api/v1/food/orders", h.Last!.RequestUri!.ToString());
        Assert.Equal("ko_growth_test", h.Last.Headers.GetValues("X-Api-Key").Single());

        Assert.Equal("err.key", (await Client(new Handler(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized))).DistrictsAsync()).ErrorKey);
        Assert.Equal("err.unreachable", (await Client(new Handler(_ => throw new HttpRequestException("yok"))).DistrictsAsync()).ErrorKey);
        Assert.Equal("login.not_ready", (await Client(new Handler(_ => new HttpResponseMessage(HttpStatusCode.OK)), key: null).DistrictsAsync()).ErrorKey);
    }

    [Fact]
    public void Texts_Exist_In_Both_Languages_And_Follow_The_Text_Rules()
    {
        string[] banned = ["uçtan uca", "kesintisiz", "sorunsuz", "yenilikçi", "çözüm ortağı", "dijital dönüşüm", "güçlü altyapı", "lider", "en iyi", "eşsiz", "tek tıkla",
            "end-to-end", "seamless", "innovative", "cutting-edge", "best-in-class", "one-click", "world-class"];
        foreach (var (key, (tr, en)) in Texts.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(tr), key);
            Assert.False(string.IsNullOrWhiteSpace(en), key);
            foreach (var s in new[] { tr, en })
            {
                Assert.DoesNotContain("!", s);
                Assert.DoesNotContain("—", s);
                Assert.DoesNotContain("özür", s, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("sorry", s, StringComparison.OrdinalIgnoreCase);
                foreach (var b in banned) Assert.DoesNotContain(b, s, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    [Fact]
    public void Demo_Login_Compares_With_The_Configured_Password_Only()
    {
        var env = new FakeEnv(Path.Combine(Path.GetTempPath(), "ss-" + Guid.NewGuid().ToString("N"), "KuryeOps.SicakSepet"));
        var on = new DemoLogin(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Seed:DemoPassword"] = Password }).Build(), env);
        Assert.True(on.Matches(Password));
        Assert.False(on.Matches(Password + "x"));
        Assert.False(on.Matches(null));
        var off = new DemoLogin(new ConfigurationBuilder().Build(), env);
        Assert.Null(off.Password());
        Assert.False(off.Matches(""));
    }

    private sealed class FakeEnv(string root) : IWebHostEnvironment
    {
        public string WebRootPath { get; set; } = root;
        public Microsoft.Extensions.FileProviders.IFileProvider WebRootFileProvider { get; set; } = new Microsoft.Extensions.FileProviders.NullFileProvider();
        public string ApplicationName { get; set; } = "KuryeOps.SicakSepet";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = new Microsoft.Extensions.FileProviders.NullFileProvider();
        public string ContentRootPath { get; set; } = root;
        public string EnvironmentName { get; set; } = "Development";
    }

    // ------------------------------------------------------------------ yemek düzeltme faz 4

    [Fact]
    public async Task Changing_The_Neighbourhood_Needs_A_New_Street_And_The_Order_Shows_It()
    {
        var s = await Start();
        await s.LoginAsync();
        var (_, page, _) = await s.GetAsync("/adres");
        Assert.Contains("data-saved=\"10\"", page);                       // istemci: kayıtlı mahalle
        Assert.Contains("street.value = changed ? '' :", page);          // mahalle değişince açık adres boşalır
        Assert.Contains("Mahalle değişti. Bu mahalledeki açık adresi yazın.", page);

        // Sunucu: mahalle değişti, açık adres eskisi → kaydedilmez.
        var (stale, staleHtml, _) = await s.PostAsync("/adres", "/adres", new() { ["hood"] = "11", ["street"] = "Moda Cd. No: 18" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, stale);
        Assert.Contains("Mahalle değişti ama açık adres eskisiyle aynı", staleHtml);
        var (empty, _, _) = await s.PostAsync("/adres", "/adres", new() { ["hood"] = "11", ["street"] = "" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, empty);

        Assert.Equal(HttpStatusCode.Redirect, (await s.PostAsync("/adres", "/adres", new() { ["hood"] = "11", ["street"] = "Fahrettin Kerim Gökay Cd. 5" })).Status);
        await s.PostAsync("/restoran/YR-A01", "/sepet/ekle", new() { ["code"] = "YR-A01", ["item"] = "1", ["qty"] = "1" });
        Assert.Equal(HttpStatusCode.Redirect, (await s.PostAsync("/sepet", "/sepet/siparis", new())).Status);
        Assert.Equal((11, "Fahrettin Kerim Gökay Cd. 5"), (s.Food.Placed.Single().Hood, s.Food.Placed.Single().Line));
        var (_, order, _) = await s.GetAsync("/siparis/YM-80001");
        Assert.Contains("Fahrettin Kerim Gökay Cd. 5", order);
        Assert.Contains("Göztepe, Kadıköy", order);
        Assert.DoesNotContain("Moda Cd. No: 18", order);
    }

    [Fact]
    public async Task Empty_Street_Blocks_The_Order_On_The_Server()
    {
        var s = await Start(f => f.CustomerLine = "");
        await s.LoginAsync();
        await s.PostAsync("/restoran/YR-A01", "/sepet/ekle", new() { ["code"] = "YR-A01", ["item"] = "1", ["qty"] = "1" });
        var (status, _, res) = await s.PostAsync("/sepet", "/sepet/siparis", new());
        Assert.Equal(HttpStatusCode.Redirect, status);
        Assert.Equal("/adres", res.Headers.Location!.ToString());
        Assert.Empty(s.Food.Placed);
        Assert.Contains("Açık adres boş. Adresi yazıp kaydedin, sonra siparişi verin.", (await s.GetAsync("/adres")).Html);
    }

    [Fact]
    public async Task Phone_Is_Shown_As_Plus_90_On_The_Order_Page_And_The_List()
    {
        var s = await Start();
        await s.LoginAsync();
        var (_, order, _) = await s.GetAsync("/siparis/YM-80001");
        Assert.Contains("Telefon: +90 532 000 01 01", WebUtility.HtmlDecode(order));
        var (_, list, _) = await s.GetAsync("/siparislerim");
        Assert.Contains("+90 532 000 01 01", WebUtility.HtmlDecode(list));
    }

    [Fact]
    public async Task Tracking_Box_Placeholder_Is_A_Showcase_Number()
    {
        var s = await Start();
        await s.LoginAsync();
        Assert.Contains("placeholder=\"YM-70004\"", (await s.GetAsync("/")).Html);
    }

    [Theory]
    [InlineData("CourierAssigned", true)]
    [InlineData("PickedUp", true)]
    [InlineData("OnTheWay", true)]
    [InlineData("Received", false)]
    [InlineData("Preparing", false)]
    [InlineData("Delivered", false)]
    [InlineData("Cancelled", false)]
    public async Task Live_Map_Link_Only_While_The_Courier_Is_On_It(string status, bool shown)
    {
        var s = await Start(f => f.OrderStatus = status);
        await s.LoginAsync();
        var (_, part, _) = await s.GetAsync("/siparis/YM-80001?parca=true");
        const string link = "<a class=\"btn\" href=\"http://transvia.test/t/YM-80001\" target=\"_blank\" rel=\"noopener\" data-live-track>Haritada canlı takip et</a>";
        if (shown) Assert.Contains(link, part); else Assert.DoesNotContain("data-live-track", part);
    }

    [Fact]
    public async Task Live_Map_Link_Needs_The_Public_Address_Setting()
    {
        var s = await Start(publicBaseUrl: "");
        await s.LoginAsync();
        Assert.DoesNotContain("data-live-track", (await s.GetAsync("/siparis/YM-80001")).Html);
        Assert.Null(new TransviaOptions { PublicBaseUrl = "http://x" }.TrackingUrl(null));
        Assert.Equal("http://x/t/a%2Fb", new TransviaOptions { PublicBaseUrl = "http://x/" }.TrackingUrl("a/b"));

        // Yerel varsayılan appsettings.json'da, kodda adres yok.
        var root = Path.GetDirectoryName(Site_Root())!;
        var settings = File.ReadAllText(Path.Combine(root, "KuryeOps.SicakSepet", "appsettings.json"));
        Assert.Contains("\"PublicBaseUrl\": \"http://localhost:5005\"", settings);
        var code = File.ReadAllText(Path.Combine(root, "KuryeOps.SicakSepet", "Services", "TransviaFoodClient.cs"));
        Assert.DoesNotContain("localhost", code);
    }

    [Fact]
    public async Task Live_Link_Text_Stays_Turkish_Even_After_English_Request()
    {
        var s = await Start();
        await s.LoginAsync();
        await s.GetAsync("/dil/en");
        var html = (await s.GetAsync("/siparis/YM-80001")).Html;
        Assert.Contains(">Haritada canlı takip et</a>", html);
        Assert.DoesNotContain("Track live on map", html);
    }

    private static string Site_Root() => KuryeOps.Tests.Site.SiteFiles.Root;
}
