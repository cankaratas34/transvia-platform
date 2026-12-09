using KuryeOps.DemoStore.Models;
using KuryeOps.DemoStore.Services;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.DemoStore.Controllers;

/// <summary>Ödeme (kapıda ödeme): sipariş KuryeOps API'sine gönderilir; hata olursa sepet korunur.</summary>
public sealed class CheckoutController(IKuryeOpsClient kuryeOps, StoreOrderBook book, TimeProvider clock) : Controller
{
    [HttpGet("/odeme")]
    public IActionResult Index()
    {
        var cart = CartSession.View(HttpContext.Session);
        if (cart.Count == 0) return RedirectToAction("Index", "Cart");
        return View(new CheckoutViewModel(cart, new CheckoutInput(), null));
    }

    [HttpPost("/odeme"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Index([Bind(Prefix = nameof(CheckoutViewModel.Input))] CheckoutInput input, CancellationToken ct)
    {
        var session = HttpContext.Session;
        var cart = CartSession.View(session);
        if (cart.Count == 0) return RedirectToAction("Index", "Cart");
        var district = Catalog.District(input.District);
        if (input.District is not null && district is null) ModelState.AddModelError($"{nameof(CheckoutViewModel.Input)}.{nameof(input.District)}", "Semt listeden seçilmeli.");
        if (!ModelState.IsValid) return View(new CheckoutViewModel(cart, input, null));

        var now = clock.GetLocalNow();
        var order = new StoreOrder(
            ExternalRef: $"MK-{now:yyMMdd}-{Random.Shared.Next(1000, 9999)}",
            CustomerName: input.Name!.Trim(),
            Phone: input.Phone!.Trim(),
            Email: string.IsNullOrWhiteSpace(input.Email) ? null : input.Email.Trim(),
            Address: $"{input.Address!.Trim()}, {district!.Name}",
            Lat: district.Lat,
            Lng: district.Lng,
            Lines: cart.Lines.Select(l => new StoreOrderLine(l.Product.Sku, l.Product.Title, l.Quantity, l.Product.Price)).ToList(),
            ServiceLevel: input.ServiceLevel);

        var result = await kuryeOps.CreateOrderAsync(order, CartSession.CheckoutKeyFor(session), ct);
        if (!result.Ok)
            return View(new CheckoutViewModel(cart, input, result.Error)); // sepet ve form olduğu gibi kalır

        book.Add(new StoreOrderRecord
        {
            OrderNo = result.OrderNo!,
            ExternalRef = order.ExternalRef,
            SessionId = CartSession.VisitorId(session),
            CustomerName = order.CustomerName,
            Lines = order.Lines,
            CreatedAt = now,
            TrackingUrl = result.TrackingUrl
        });
        CartSession.Clear(session);
        return RedirectToAction("Done", "Orders", new { orderNo = result.OrderNo });
    }
}
