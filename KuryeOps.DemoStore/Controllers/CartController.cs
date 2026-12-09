using KuryeOps.DemoStore.Services;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.DemoStore.Controllers;

public sealed class CartController : Controller
{
    [HttpGet("/sepet")]
    public IActionResult Index() => View(CartSession.View(HttpContext.Session));

    [HttpPost("/sepet/guncelle"), ValidateAntiForgeryToken]
    public IActionResult Update(string sku, int quantity)
    {
        var cart = CartSession.Read(HttpContext.Session);
        if (quantity <= 0) cart.Remove(sku);
        else if (Models.Catalog.Find(sku) is not null) cart[sku] = Math.Min(20, quantity);
        CartSession.Write(HttpContext.Session, cart);
        return RedirectToAction(nameof(Index));
    }
}
