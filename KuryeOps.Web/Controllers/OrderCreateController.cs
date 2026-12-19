using KuryeOps.Web.Api.V1;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Services.Modes;
using KuryeOps.Web.Services.Orders;
using KuryeOps.Web.Services.Site;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Controllers;

/// <summary>Panelden elle kurye siparişi formu (madde 5). Alanlar: alıcı, bölge, adres, yük, servis. Gerisi varsayılan.</summary>
public sealed class OrderCreateInput
{
    public int? MerchantId { get; set; }
    public string? RecipientName { get; set; }
    public string? RecipientPhone { get; set; }
    public string? RecipientEmail { get; set; }
    public int? ZoneId { get; set; }
    public string? Address { get; set; }
    public string? ItemName { get; set; }
    public int Quantity { get; set; } = 1;
    public decimal WeightKg { get; set; } = 1;
    public string ServiceLevel { get; set; } = "standard";
}

public sealed record OrderCreateViewModel(OrderCreateInput Input, IReadOnlyList<(int Id, string Name)> Zones, IReadOnlyList<(int Id, string Name)> Merchants,
    IReadOnlyDictionary<string, string> Errors, PanelStrings Tx);

/// <summary>
/// Kurye siparişini API ile aynı servisten (<see cref="IOrderIntakeService"/>) oluşturur: aynı doğrulama, fiyat, atama, bildirim ve webhook.
/// Firma kullanıcısı yalnızca kendi firması adına (claim); Admin firmayı seçer. Başarıda sipariş detayına gider.
/// </summary>
[Authorize(Roles = Roles.Admin + "," + Roles.MerchantStaff)]
[Authorize(Policy = ModePolicy.Courier)]
public sealed class OrderCreateController(IOrderIntakeService intake, KuryeOpsDbContext db, IPanelText text) : Controller
{
    private PanelScope Scope => PanelScope.For(User)!;

    [HttpGet("/Orders/Yeni")]
    public async Task<IActionResult> New(CancellationToken ct) => await FormAsync(new OrderCreateInput(), new Dictionary<string, string>(), ct);

    [HttpPost("/Orders/Yeni"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(OrderCreateInput input, CancellationToken ct)
    {
        var tx = text.For(HttpContext);
        var errors = new Dictionary<string, string>();
        var merchantId = Scope.MerchantId ?? input.MerchantId;
        if (merchantId is null or 0) errors["MerchantId"] = tx["oc.err.merchant"];
        var zone = input.ZoneId is { } z ? await db.Zones.AsNoTracking().FirstOrDefaultAsync(x => x.ZoneId == z && x.IsActive, ct) : null;
        if (zone is null) errors["ZoneId"] = tx["oc.err.zone"];
        if (errors.Count > 0) return await FormAsync(input, errors, ct);

        var request = new CreateOrderRequest
        {
            Customer = new CustomerInput { Name = input.RecipientName?.Trim(), Phone = input.RecipientPhone?.Trim(), Email = string.IsNullOrWhiteSpace(input.RecipientEmail) ? null : input.RecipientEmail.Trim() },
            Dropoff = new DropoffInput { Address = input.Address?.Trim(), Lat = zone!.CenterLat, Lng = zone.CenterLng, ZoneId = zone.ZoneId },
            Items = [new ItemInput { Name = string.IsNullOrWhiteSpace(input.ItemName) ? tx["oc.default_item"] : input.ItemName.Trim(), Quantity = Math.Max(1, input.Quantity) }],
            WeightKg = input.WeightKg,
            ServiceLevel = input.ServiceLevel
        };
        try
        {
            var created = await intake.CreateAsync(merchantId!.Value, request, idempotencyKey: null, ct);
            var id = await db.Orders.Where(o => o.OrderNo == created.OrderNo).Select(o => o.OrderId).FirstAsync(ct);
            TempData["Flash"] = tx.F("oc.created", created.OrderNo);
            return Redirect($"/Orders/Details/{id}");
        }
        catch (OrderValidationException ex)
        {
            foreach (var (k, v) in ex.Errors) errors[k] = string.Join(" ", v);
            return await FormAsync(input, errors, ct);
        }
    }

    private async Task<IActionResult> FormAsync(OrderCreateInput input, IReadOnlyDictionary<string, string> errors, CancellationToken ct)
    {
        if (errors.Count > 0) Response.StatusCode = StatusCodes.Status400BadRequest;
        var zones = (await db.Zones.AsNoTracking().Where(z => z.IsActive).OrderBy(z => z.ZoneName).Select(z => new { z.ZoneId, z.ZoneName }).ToListAsync(ct))
            .Select(z => (z.ZoneId, z.ZoneName)).ToList();
        var merchants = Scope.MerchantId is null
            ? (await db.Merchants.AsNoTracking().Where(m => m.IsActive).OrderBy(m => m.MerchantName).Select(m => new { m.MerchantId, m.MerchantName }).ToListAsync(ct))
                .Select(m => (m.MerchantId, m.MerchantName)).ToList()
            : [];
        return View("~/Views/Orders/New.cshtml", new OrderCreateViewModel(input, zones, merchants, errors, text.For(HttpContext)));
    }
}
