using KuryeOps.SicakSepet.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace KuryeOps.SicakSepet.Controllers;

public sealed record AddressPage(Shopper Shopper, List<District> Districts, string? ErrorKey);
public sealed record ListPage(Shopper Shopper, List<Restaurant> Restaurants, string? ErrorKey);
public sealed record MenuPage(Shopper Shopper, Restaurant Restaurant, Cart Cart);
public sealed record CartPage(Shopper Shopper, Cart Cart, string? ErrorKey);
public sealed record OrderPage(Shopper Shopper, FoodOrder Order);
public sealed record OrdersPage(Shopper Shopper, List<FoodOrder> Orders, string? ErrorKey);

/// <summary>
/// Sıcak Sepet müşteri sitesi. Veri Transvia yemek API'sinden; sunucu yakayı, minimum sepeti ve müşteri kapsamını kendisi de denetler,
/// site yalnızca önden uyarır. Giriş zorunlu (yeni üyelik yok); ödeme yok.
/// </summary>
[AutoValidateAntiforgeryToken]
public sealed class SiteController(ITransviaFood api, DemoLogin login) : Controller
{
    private Shopper? Me => HttpContext.Session.Shopper();
    private T Tx => new(HttpContext);

    public override void OnActionExecuting(ActionExecutingContext context)
    {
        var open = context.ActionDescriptor.EndpointMetadata.OfType<AllowGuestAttribute>().Any();
        if (!open && Me is null)
            context.Result = Redirect("/giris?donus=" + Uri.EscapeDataString(Request.Path + Request.QueryString));
        ViewData["CartCount"] = HttpContext.Session.Cart().Count;
        ViewData["Shopper"] = Me;
    }

    private void Flash(string key, string kind = "ok", params object?[] args)
    {
        TempData["Flash"] = args.Length == 0 ? Tx[key] : Tx.F(key, args);
        TempData["FlashKind"] = kind;
    }

    // ---------- giriş ----------

    [HttpGet("/giris"), AllowGuest]
    public IActionResult Login(string? donus) => View("Login", new LoginInput { Return = donus });

    [HttpPost("/giris"), AllowGuest]
    public async Task<IActionResult> LoginPost(LoginInput input, CancellationToken ct)
    {
        if (!api.Ready || login.Password() is null) { input.ErrorKey = "login.not_ready"; return View("Login", input); }
        var email = input.Email?.Trim() ?? "";
        var customer = email.Length is > 3 and < 200 ? await api.CustomerAsync(email, ct) : new ApiResult<Customer>(null, "login.bad");
        // Müşteri yoksa ya da şifre yanlışsa aynı ileti: hangi e-postanın kayıtlı olduğu sızdırılmaz.
        if (!login.Matches(input.Password) || !customer.Ok)
        {
            input.ErrorKey = customer.ErrorKey is "err.unreachable" or "err.key" ? customer.ErrorKey : "login.bad";
            input.Password = null;
            Response.StatusCode = StatusCodes.Status401Unauthorized;
            return View("Login", input);
        }
        var c = customer.Value!;
        HttpContext.Session.Clear();
        HttpContext.Session.SetShopper(new Shopper(c.Email, c.FullName, c.Phone, c.Side, c.NeighborhoodId, c.District, c.Neighborhood, c.AddressLine, c.PhoneDisplay));
        return LocalRedirect(input.Return is { Length: > 0 } r && Url.IsLocalUrl(r) ? r : "/");
    }

    [HttpPost("/cikis")]
    public IActionResult Logout()
    {
        HttpContext.Session.Clear();
        return Redirect("/giris");
    }

    [HttpGet("/dil/{lang}"), AllowGuest, IgnoreAntiforgeryToken]
    public IActionResult Language(string lang, string? donus)
    {
        // Dil değiştirme kaldırıldı (yalnızca Türkçe): uç nokta eski bağlantılar için durur, hiçbir şeyi değiştirmez ve eski dil çerezini siler.
        if (Request.Cookies.ContainsKey(Texts.Cookie)) Response.Cookies.Delete(Texts.Cookie);
        return LocalRedirect(donus is { Length: > 0 } d && Url.IsLocalUrl(d) ? d : "/");
    }

    // ---------- restoranlar ----------

    [HttpGet("/")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var me = Me!;
        var list = await api.RestaurantsAsync(me.Side, ct);
        return View("Index", new ListPage(me, list.Value ?? [], list.ErrorKey));
    }

    [HttpGet("/restoran/{code}")]
    public async Task<IActionResult> Menu(string code, CancellationToken ct)
    {
        var r = await api.RestaurantAsync(code, ct);
        // Karşı yakanın restoranı bu müşteriye gösterilmez (sunucu siparişi de reddeder).
        if (!r.Ok || r.Value!.Side != Me!.Side) return NotFound();
        return View("Menu", new MenuPage(Me!, r.Value, HttpContext.Session.Cart()));
    }

    [HttpPost("/sepet/ekle")]
    public async Task<IActionResult> Add(string code, int item, int qty, CancellationToken ct)
    {
        var r = await api.RestaurantAsync(code, ct);
        if (!r.Ok || r.Value!.Side != Me!.Side) return NotFound();
        var menuItem = r.Value.Menu?.FirstOrDefault(m => m.Id == item);
        if (menuItem is null || qty is < 1 or > 20) return BadRequest();
        var cart = HttpContext.Session.Cart();
        if (cart.RestaurantCode is not null && cart.RestaurantCode != code)
        {
            cart = Cart.Empty;
            Flash("menu.switched", "warn");
        }
        else Flash("menu.added", "ok", menuItem.Name);
        var lines = cart.Lines.ToList();
        var i = lines.FindIndex(l => l.MenuItemId == item);
        if (i >= 0) lines[i] = lines[i] with { Quantity = Math.Min(20, lines[i].Quantity + qty) };
        else lines.Add(new CartLine(menuItem.Id, menuItem.Name, menuItem.Price, qty));
        HttpContext.Session.SetCart(new Cart(code, r.Value.Name, r.Value.MinBasket, lines));
        return Redirect($"/restoran/{Uri.EscapeDataString(code)}#menu");
    }

    // ---------- adres ----------

    [HttpGet("/adres")]
    public async Task<IActionResult> Address(CancellationToken ct)
    {
        var d = await api.DistrictsAsync(ct);
        return View("Address", new AddressPage(Me!, d.Value ?? [], d.ErrorKey));
    }

    [HttpPost("/adres")]
    public async Task<IActionResult> AddressPost(int hood, string? street, CancellationToken ct)
    {
        var d = await api.DistrictsAsync(ct);
        var district = d.Value?.FirstOrDefault(x => x.Neighborhoods.Any(n => n.Id == hood));
        street = street?.Trim();
        if (district is null || string.IsNullOrEmpty(street) || street.Length > 200)
        {
            Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
            return View("Address", new AddressPage(Me!, d.Value ?? [], d.ErrorKey ?? "address.bad"));
        }
        // Madde 14: mahalle değişti ama açık adres eskisiyle aynı kaldıysa kaydedilmez (istemcide alan zaten boşalır).
        if (hood != Me!.NeighborhoodId && string.Equals(street, Me.AddressLine?.Trim(), StringComparison.Ordinal))
        {
            Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
            return View("Address", new AddressPage(Me with { NeighborhoodId = hood, AddressLine = "" }, d.Value ?? [], "address.street_stale"));
        }
        var me = Me!;
        var name = district.Neighborhoods.First(n => n.Id == hood).Name;
        if (district.Side != me.Side)
        {
            HttpContext.Session.SetCart(Cart.Empty);
            Flash("address.side_changed", "warn");
        }
        else Flash("address.saved");
        HttpContext.Session.SetShopper(me with { Side = district.Side, NeighborhoodId = hood, District = district.Name, Neighborhood = name, AddressLine = street });
        return Redirect("/");
    }

    // ---------- sepet ve sipariş ----------

    [HttpGet("/sepet")]
    public IActionResult Basket() => View("Cart", new CartPage(Me!, HttpContext.Session.Cart(), null));

    [HttpPost("/sepet/guncelle")]
    public IActionResult Update(int item, int qty)
    {
        var cart = HttpContext.Session.Cart();
        var lines = cart.Lines.Select(l => l.MenuItemId == item ? l with { Quantity = Math.Clamp(qty, 0, 20) } : l).Where(l => l.Quantity > 0).ToList();
        HttpContext.Session.SetCart(lines.Count == 0 ? Cart.Empty : cart with { Lines = lines });
        return Redirect("/sepet");
    }

    [HttpPost("/sepet/siparis")]
    public async Task<IActionResult> Place(CancellationToken ct)
    {
        var me = Me!;
        var cart = HttpContext.Session.Cart();
        if (cart.RestaurantCode is null || cart.Lines.Count == 0) return Redirect("/sepet");
        // Açık adres boşsa sipariş verilmez; adres sayfasına gidilir (API de reddeder).
        if (string.IsNullOrWhiteSpace(me.AddressLine))
        {
            Flash("address.street_required", "warn");
            return Redirect("/adres");
        }
        if (cart.Missing > 0)
        {
            Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
            return View("Cart", new CartPage(me, cart, "food.err.min_basket"));
        }
        var r = await api.PlaceAsync(me.Email, cart.RestaurantCode, cart.Lines.Select(l => (l.MenuItemId, l.Quantity)), me.NeighborhoodId, me.AddressLine, ct);
        if (!r.Ok)
        {
            Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
            return View("Cart", new CartPage(me, cart, r.ErrorKey));
        }
        HttpContext.Session.SetCart(Cart.Empty);
        Flash("order.placed");
        return Redirect("/siparis/" + Uri.EscapeDataString(r.Value!));
    }

    [HttpGet("/siparis/{no}")]
    public async Task<IActionResult> Order(string no, bool parca, CancellationToken ct)
    {
        var o = await api.OrderAsync(no.Trim().ToUpperInvariant(), Me!.Email, ct);
        if (!o.Ok)
        {
            Response.StatusCode = o.Status == System.Net.HttpStatusCode.NotFound ? StatusCodes.Status404NotFound : StatusCodes.Status502BadGateway;
            return View("NotFound", o.ErrorKey);
        }
        var page = new OrderPage(Me!, o.Value!);
        // Otomatik yenileme yalnızca durum bölümünü ister.
        return parca ? PartialView("_OrderStatus", page) : View("Order", page);
    }

    [HttpGet("/takip")]
    public IActionResult Track(string? no) =>
        string.IsNullOrWhiteSpace(no) ? Redirect("/siparislerim") : Redirect("/siparis/" + Uri.EscapeDataString(no.Trim().ToUpperInvariant()));

    [HttpGet("/siparislerim")]
    public async Task<IActionResult> Orders(CancellationToken ct)
    {
        var list = await api.OrdersAsync(Me!.Email, ct);
        return View("Orders", new OrdersPage(Me!, list.Value ?? [], list.ErrorKey));
    }

    [HttpGet("/hata/{code:int?}"), AllowGuest, IgnoreAntiforgeryToken]
    public IActionResult Error(int? code) => View("NotFound", code == 404 ? "err.not_found" : "err.unreachable");
}

public sealed class LoginInput
{
    public string? Email { get; set; }
    public string? Password { get; set; }
    public string? Return { get; set; }
    public string? ErrorKey { get; set; }
}

[AttributeUsage(AttributeTargets.Method)]
public sealed class AllowGuestAttribute : Attribute;
