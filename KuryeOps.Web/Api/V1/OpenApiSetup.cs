using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace KuryeOps.Web.Api.V1;

/// <summary>
/// /openapi/v1.json: yalnızca mağaza API'si (/api/v1). Panelin iç uç noktaları belgelenmez.
/// Türkçe açıklamalar, X-Api-Key güvenlik şeması, hata kodları için Türkçe ProblemDetails örnekleri.
/// </summary>
public static class OpenApiSetup
{
    public const string DocumentName = "v1";
    public const string SchemeName = "ApiKey";

    public static IServiceCollection AddKuryeOpsOpenApi(this IServiceCollection services) =>
        services.AddOpenApi(DocumentName, options =>
        {
            options.ShouldInclude = d => d.RelativePath?.StartsWith("api/v1/", StringComparison.OrdinalIgnoreCase) == true;
            options.AddDocumentTransformer((doc, _, _) =>
            {
                doc.Info = new OpenApiInfo
                {
                    Title = "KuryeOps Mağaza API'si",
                    Version = "v1",
                    Description = "Mağazanızdan sipariş gönderin, durumunu sorgulayın, iptal edin. Kimlik: `X-Api-Key` başlığı. "
                        + "Her anahtar yalnızca kendi mağazasının siparişlerini görür; başka mağazanın siparişi 404 döner. "
                        + "Hatalar Türkçe `application/problem+json` (RFC 9457). Webhook sözleşmesi ve paketler: /docs/api."
                };
                doc.Components ??= new OpenApiComponents();
                doc.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
                doc.Components.SecuritySchemes[SchemeName] = new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.ApiKey,
                    In = ParameterLocation.Header,
                    Name = ApiKeyAuthenticationHandler.HeaderName,
                    Description = "Yönetim panelinden üretilen anahtar (ör. `ko_growth_...`). Ham değer yalnızca üretimde bir kez gösterilir."
                };
                doc.Security = [new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(SchemeName, doc)] = [] }];
                return Task.CompletedTask;
            });
            options.AddOperationTransformer((op, ctx, _) =>
            {
                var path = ctx.Description.RelativePath ?? "";
                var method = ctx.Description.HttpMethod ?? "";
                if (method == "POST" && path == "api/v1/orders")
                {
                    op.Parameters ??= [];
                    op.Parameters.Add(new OpenApiParameter
                    {
                        Name = OrdersController.IdempotencyHeader,
                        In = ParameterLocation.Header,
                        Required = false,
                        Description = "Aynı siparişi iki kez oluşturmamak için mağazanın ürettiği benzersiz değer (ör. sepet kimliği). "
                            + "Aynı anahtarla tekrar gelen istek yeni sipariş açmaz, ilk siparişi 200 ve `duplicate: true` ile döner.",
                        Schema = new OpenApiSchema { Type = JsonSchemaType.String, MaxLength = 100 }
                    });
                    if (op.RequestBody?.Content?.TryGetValue("application/json", out var body) == true && body is OpenApiMediaType media)
                        media.Example = JsonNode.Parse(Examples.CreateOrder);
                }
                if (op.Responses is null) return Task.CompletedTask;
                foreach (var (code, response) in op.Responses)
                {
                    if (response is not OpenApiResponse r) continue;
                    r.Description = Describe(code, path);
                    if (r.Content is null) continue;
                    foreach (var (type, content) in r.Content)
                    {
                        var example = ExampleFor(code, path, type);
                        if (example is not null && content is OpenApiMediaType m) m.Example = JsonNode.Parse(example);
                    }
                }
                return Task.CompletedTask;
            });
        });

    private static string Describe(string code, string path) => code switch
    {
        "200" when path.EndsWith("cancel") => "İptal edildi; siparişin son durumu.",
        "200" when path == "api/v1/orders" => "Aynı Idempotency-Key ile daha önce oluşturulmuş sipariş (yeni sipariş açılmadı).",
        "200" => "Sipariş bulundu.",
        "201" => "Sipariş oluşturuldu. `Location` başlığı siparişin adresi; `X-KuryeOps-Quota` bu ayki kullanım.",
        "400" => "İstek doğrulanamadı: bozuk JSON, eksik ya da hatalı alan. `errors` alan başına Türkçe mesajlar içerir.",
        "401" => "`X-Api-Key` yok, geçersiz ya da iptal edilmiş.",
        "404" => "Bu numarayla size ait bir sipariş yok (başka mağazanın siparişi de 404).",
        "409" => "Sipariş bu aşamada iptal edilemez (kuryeye atandıktan sonra iptal yok).",
        "413" => "İstek gövdesi 1 MB'tan büyük.",
        "429" => "Paketinizin dakikalık istek sınırı aşıldı. `Retry-After` saniye cinsinden bekleme süresi.",
        _ => "Yanıt."
    };

    private static string? ExampleFor(string code, string path, string contentType) => (code, contentType) switch
    {
        ("201" or "200", "application/json") when path == "api/v1/orders" => Examples.Created,
        ("200", "application/json") => Examples.Status,
        ("400", _) => Examples.Problem400,
        ("401", _) => Problem(401, "Kimlik doğrulanamadı", "X-Api-Key başlığı geçersiz ya da eksik."),
        ("404", _) => Problem(404, "Sipariş bulunamadı", "Bu numarayla size ait bir sipariş yok."),
        ("409", _) => Problem(409, "Sipariş iptal edilemedi", "Kuryeye atanmış sipariş iptal edilemez."),
        ("413", _) => Problem(413, "İstek gövdesi çok büyük", "İstek gövdesi en fazla 1 MB olabilir."),
        ("429", _) => Problem(429, "Çok fazla istek", "Starter paketinin dakikalık istek sınırı (30) aşıldı. Bir dakika sonra tekrar deneyin ya da paketi yükseltin."),
        _ => null
    };

    private static string Problem(int status, string title, string detail) =>
        new JsonObject { ["title"] = title, ["status"] = status, ["detail"] = detail }.ToJsonString();

    /// <summary>Belgedeki örnek gövdeler (docs sayfası da kullanır).</summary>
    public static class Examples
    {
        public const string CreateOrder = """
            {
              "externalRef": "SEPET-10482",
              "customer": { "name": "Ayşe Yılmaz", "phone": "+90 532 111 22 33", "email": "ayse@ornek.com" },
              "dropoff": { "address": "Caferağa Mah. Moda Cad. No:12 Kadıköy/İstanbul", "lat": 40.9876, "lng": 29.0261 },
              "items": [ { "sku": "KTP-001", "name": "Kürk Mantolu Madonna", "quantity": 1 } ],
              "weightKg": 0.5,
              "serviceLevel": "express"
            }
            """;

        public const string Created = """
            { "orderNo": "KO-20431", "trackingUrl": "http://localhost:5005/t/3f9c…", "status": "Created", "promisedAt": "2026-12-10T14:45:00", "duplicate": false }
            """;

        public const string Status = """
            {
              "orderNo": "KO-20431", "externalRef": "SEPET-10482", "status": "OnTheWay", "statusLabel": "Yolda",
              "createdAt": "2026-12-10T14:05:00", "promisedAt": "2026-12-10T14:45:00",
              "trackingUrl": "http://localhost:5005/t/3f9c…", "courierName": "Emre K.",
              "events": [
                { "at": "2026-12-10T14:05:00", "status": "Created", "statusLabel": "Alındı", "note": null },
                { "at": "2026-12-10T14:21:00", "status": "OnTheWay", "statusLabel": "Yolda", "note": null }
              ]
            }
            """;

        public const string Problem400 = """
            { "title": "İstek doğrulanamadı", "status": 400, "errors": { "Customer.Phone": [ "Telefon numarası geçersiz." ], "Items": [ "En az bir ürün gönderilmelidir." ] } }
            """;
    }
}
