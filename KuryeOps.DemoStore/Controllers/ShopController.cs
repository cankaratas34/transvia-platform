using KuryeOps.DemoStore.Models;
using KuryeOps.DemoStore.Services;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.DemoStore.Controllers;

public sealed class ShopController : Controller
{
    [HttpGet("/")]
    public IActionResult Index() => View(Catalog.Products);

    [HttpPost("/sepete-ekle"), ValidateAntiForgeryToken]
    public IActionResult Add(string sku)
    {
        if (Catalog.Find(sku) is not { } product) return NotFound();
        var cart = CartSession.Read(HttpContext.Session);
        cart[sku] = Math.Min(20, cart.GetValueOrDefault(sku) + 1);
        CartSession.Write(HttpContext.Session, cart);
        TempData["Flash"] = $"“{product.Title}” sepete eklendi.";
        return RedirectToAction(nameof(Index));
    }
}
