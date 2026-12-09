using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Services.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Controllers;

/// <summary>Kurye belgesi indirme: yalnızca Admin/Dispatcher; dosya wwwroot dışında, ad rastgele, indirme her zaman ek (attachment).</summary>
[Authorize(Roles = Roles.Operations)]
public sealed class DocumentsController(KuryeOpsDbContext db, IDocumentStore store) : Controller
{
    [HttpGet("Yonetim/kurye-belgeleri/{id:int}/dosya")]
    public async Task<IActionResult> Download(int id, CancellationToken ct)
    {
        if (!AdminController.ScopeOf(User).IsOperations) return StatusCode(StatusCodes.Status403Forbidden);
        var doc = await db.CourierDocuments.AsNoTracking().Where(d => d.CourierDocumentId == id)
            .Select(d => new { d.StoredFileName, d.OriginalFileName, d.ContentType }).FirstOrDefaultAsync(ct);
        if (doc?.StoredFileName is null || store.PathOf(doc.StoredFileName) is not { } path) return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return PhysicalFile(path, doc.ContentType ?? "application/octet-stream", doc.OriginalFileName ?? doc.StoredFileName);
    }
}
