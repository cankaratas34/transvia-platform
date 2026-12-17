using KuryeOps.Web.Services.Billing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Web.Controllers;

public sealed record ApiDocsViewModel(IReadOnlyList<PlanInfo> Plans, string BaseUrl);

/// <summary>Herkese açık geliştirici belgesi: OpenAPI başvurusu, webhook sözleşmesi, paketler. Kişisel ya da mağazaya özel veri yok.</summary>
[AllowAnonymous]
[Route("docs")]
public sealed class DocsController(IPlanService plans, IConfiguration config) : Controller
{
    [HttpGet("api")]
    public async Task<IActionResult> Api(CancellationToken ct)
    {
        var baseUrl = (config["App:PublicBaseUrl"] ?? $"{Request.Scheme}://{Request.Host}").TrimEnd('/');
        return View(new ApiDocsViewModel(await plans.AllAsync(ct), baseUrl));
    }
}

/// <summary>Webhook imza doğrulama örnekleri (belgede gösterilir). Algoritma WebhookDispatcher.Sign ile aynı.</summary>
public static class WebhookSamples
{
    public const string Payload = """
        {
          "eventId": "7b1f0d8e-3c2a-4e57-9a51-0c6f2d9e8b14",
          "event": "order.status_changed",
          "orderNo": "KO-20431",
          "externalRef": "SEPET-10482",
          "status": "OnTheWay",
          "statusLabel": "Yolda",
          "occurredAt": "2026-12-10T14:21:00+03:00",
          "trackingUrl": "https://kuryeops.example/t/3f9c…"
        }
        """;

    public const string CSharp = """
        // ASP.NET Core (minimal API). Sır: Entegrasyon ekranında webhook eklerken verilen "whsec_..." değeri.
        using System.Security.Cryptography;
        using System.Text;

        app.MapPost("/webhooks/kuryeops", async (HttpRequest request) =>
        {
            using var reader = new StreamReader(request.Body, Encoding.UTF8);
            var body = await reader.ReadToEndAsync();            // imza ham gövde üzerinden hesaplanır
            var expected = "sha256=" + Convert.ToHexStringLower(
                HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(body)));
            var given = request.Headers["X-KuryeOps-Signature"].ToString();

            if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(given)))
                return Results.Unauthorized();

            using var json = JsonDocument.Parse(body);
            var eventId = json.RootElement.GetProperty("eventId").GetGuid();
            // Aynı eventId daha önce işlendiyse yalnızca 200 dönün (yeniden deneme olabilir).
            return Results.Ok();
        });
        """;

    public const string Node = """
        // Node.js + Express. Gövdeyi ham (Buffer) alın; JSON'a çevirmeden imzalayın.
        const crypto = require('crypto');
        const express = require('express');
        const app = express();

        app.post('/webhooks/kuryeops', express.raw({ type: 'application/json' }), (req, res) => {
          const expected = 'sha256=' + crypto
            .createHmac('sha256', process.env.KURYEOPS_WEBHOOK_SECRET)
            .update(req.body)
            .digest('hex');
          const given = req.get('X-KuryeOps-Signature') || '';
          const ok = given.length === expected.length &&
            crypto.timingSafeEqual(Buffer.from(given), Buffer.from(expected));
          if (!ok) return res.status(401).end();

          const event = JSON.parse(req.body.toString('utf8'));
          // event.eventId daha önce işlendiyse yok sayın.
          res.status(200).end();
        });
        """;

    public const string PowerShell = """
        # PowerShell: $body ham gövde (string), $signature X-KuryeOps-Signature başlığı.
        $secret = $env:KURYEOPS_WEBHOOK_SECRET
        $hmac = [System.Security.Cryptography.HMACSHA256]::new([Text.Encoding]::UTF8.GetBytes($secret))
        $hash = $hmac.ComputeHash([Text.Encoding]::UTF8.GetBytes($body))
        $expected = 'sha256=' + ([BitConverter]::ToString($hash) -replace '-', '').ToLowerInvariant()
        if ($expected -ne $signature) { throw 'İmza geçersiz: istek Transvia kaynaklı değil.' }
        $event = $body | ConvertFrom-Json
        """;

    public static string CurlCreate(string baseUrl) => $$"""
        curl -X POST {{baseUrl}}/api/v1/orders \
          -H "X-Api-Key: $KURYEOPS_API_KEY" \
          -H "Idempotency-Key: SEPET-10482" \
          -H "Content-Type: application/json" \
          -d @siparis.json
        """;

    /// <summary>Sevkiyat örnekleri: mod başına booking + kilometre taşı (deniz, hava, demiryolu).</summary>
    public static string CurlShipment(string baseUrl, string mode, string body, string reference, string milestone) => $$"""
        # 1) {{mode}} sevkiyatı oluştur (gövde: aşağıdaki JSON)
        curl -X POST {{baseUrl}}/api/v1/shipments \
          -H "X-Api-Key: $KURYEOPS_API_KEY" -H "Content-Type: application/json" \
          -d '{{body.Trim().Replace("\n", " ").Replace("\r", "")}}'

        # 2) Sıradaki kilometre taşını işaretle (yanıttaki "reference" ile)
        curl -X POST "{{baseUrl}}/api/v1/shipments/{{Uri.EscapeDataString(reference)}}/milestones" \
          -H "X-Api-Key: $KURYEOPS_API_KEY" -H "Content-Type: application/json" \
          -d '{ "code": "{{milestone}}" }'

        # 3) Taşıtın son konumu
        curl "{{baseUrl}}/api/v1/shipments/{{Uri.EscapeDataString(reference)}}/position" -H "X-Api-Key: $KURYEOPS_API_KEY"
        """;

    public static string PowerShellCreate(string baseUrl) => $$"""
        $headers = @{ "X-Api-Key" = $env:KURYEOPS_API_KEY; "Idempotency-Key" = "SEPET-10482" }
        Invoke-RestMethod -Method Post -Uri "{{baseUrl}}/api/v1/orders" -Headers $headers `
          -ContentType "application/json; charset=utf-8" -InFile .\siparis.json
        """;
}
