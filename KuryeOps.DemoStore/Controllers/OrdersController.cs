using KuryeOps.DemoStore.Services;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.DemoStore.Controllers;

public sealed class OrdersController(StoreOrderBook book) : Controller
{
    [HttpGet("/siparislerim")]
    public IActionResult Index()
    {
        Response.Headers.CacheControl = "no-store";
        return View(book.ForSession(CartSession.VisitorId(HttpContext.Session)));
    }

    [HttpGet("/siparis/{orderNo}/alindi")]
    public IActionResult Done(string orderNo)
    {
        var order = book.Find(orderNo);
        // Yalnızca siparişi veren ziyaretçi görür.
        if (order is null || order.SessionId != CartSession.VisitorId(HttpContext.Session)) return NotFound();
        return View(order);
    }
}
