using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Site;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Web.Controllers;

/// <summary>Açılış sitesinden gelen kurumsal teklif talepleri (yalnızca Admin).</summary>
[Authorize(Roles = Roles.Admin)]
public sealed class QuotesController(IQuoteService quotes) : Controller
{
    [HttpGet("/Teklifler")]
    public async Task<IActionResult> Index(CancellationToken ct) => View(await quotes.ListAsync(ct));

    [HttpPost("/Teklifler/{id:int}/durum"), ValidateAntiForgeryToken]
    public async Task<IActionResult> SetStatus(int id, [FromForm] string status, CancellationToken ct)
    {
        if (!await quotes.SetStatusAsync(id, status, ct)) return NotFound();
        TempData["Flash"] = "Teklif talebinin durumu güncellendi.";
        return Redirect("/Teklifler");
    }
}
