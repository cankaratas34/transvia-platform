using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Services.Ai;
using KuryeOps.Web.Services.Orders;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Web.Controllers;

public sealed class AssistantQuestionInput
{
    [Required(ErrorMessage = "Bir soru yazın.")]
    [StringLength(OperationsAssistant.MaxQuestionLength, ErrorMessage = "Soru en fazla 500 karakter olabilir.")]
    public string? Question { get; set; }
}

/// <summary>Operasyon asistanı uç noktaları (çekmece ve "Neden riskli?" düğmesi). Yanıt JSON; asistan hiçbir kaydı değiştirmez.</summary>
[Authorize(Roles = Roles.Admin + "," + Roles.Dispatcher + "," + Roles.MerchantStaff)]
[Route("asistan")]
public sealed class AssistantController(IOperationsAssistant assistant) : Controller
{
    public static AssistantContext? ContextFor(ClaimsPrincipal user) =>
        PanelScope.For(user) is { } scope
            ? new AssistantContext(user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "", scope.ActorRole, scope.MerchantId)
            : null;

    [HttpPost("sor"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Ask([FromForm] AssistantQuestionInput input, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return BadRequest(new { text = ModelState.Values.SelectMany(v => v.Errors).First().ErrorMessage });
        return Respond(await assistant.AskAsync(ContextFor(User)!, input.Question!, ct));
    }

    [HttpPost("risk/{orderNo}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Risk(string orderNo, CancellationToken ct) =>
        Respond(await assistant.ExplainOrderRiskAsync(ContextFor(User)!, orderNo, ct));

    private IActionResult Respond(AssistantAnswer a)
    {
        Response.Headers.CacheControl = "no-store";
        var body = new
        {
            text = a.Text,
            usedAi = a.UsedAi,
            actions = a.SuggestedActions.Select(s => new { s.OrderId, s.OrderNo, s.CourierId, s.CourierName, s.MinutesSaved })
        };
        return a.Status switch
        {
            AssistantStatus.Forbidden => StatusCode(StatusCodes.Status403Forbidden, body),
            AssistantStatus.NotFound => NotFound(body),
            _ => Ok(body)
        };
    }
}
