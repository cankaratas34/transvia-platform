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
                    Title = KuryeOps.Web.Constants.Brand.ApiTitle,
                    Version = "v1",
                    Description = "Mağazanızdan sipariş gönderin, durumunu sorgulayın, iptal edin; deniz, hava ve demiryolu sevkiyatı açıp kilometre taşı işaretleyin. Kimlik: `X-Api-Key` başlığı. "
                        + "Anahtar kapsamları: `orders:read`, `orders:write`, `shipments:read`, `shipments:write`, `milestones:write` (eksikse 403 `scope_missing`). "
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
                if (method == "POST" && path.StartsWith("api/v1/shipments", StringComparison.Ordinal)
                    && op.RequestBody?.Content?.TryGetValue("application/json", out var sbody) == true && sbody is OpenApiMediaType smedia)
                    smedia.Example = JsonNode.Parse(path.EndsWith("milestones") ? Examples.RecordMilestone : Examples.CreateSeaShipment);
                if (op.Responses is null) return Task.CompletedTask;
                var shipment = path.StartsWith("api/v1/shipments", StringComparison.Ordinal);
                foreach (var (code, response) in op.Responses)
                {
                    if (response is not OpenApiResponse r) continue;
                    if (shipment)
                    {
                        r.Description = DescribeShipment(code, path);
                        if (r.Content is null) continue;
                        foreach (var (type, content) in r.Content)
                            if (ShipmentExample(code, path, type) is { } ex && content is OpenApiMediaType sm) sm.Example = JsonNode.Parse(ex);
                        continue;
                    }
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

    private static string DescribeShipment(string code, string path) => code switch
    {
        "200" when path.EndsWith("position") => "Taşıtın son konumu; `badge` canlı mı simülasyon mu olduğunu söyler.",
        "200" when path.EndsWith("milestones") => "Kilometre taşı işaretlendi; sevkiyatın güncel hali.",
        "200" => "Sevkiyat bulundu.",
        "201" => "Sevkiyat oluşturuldu. `trackingUrl` alıcıya gönderilebilir; kilometre taşları 'Planned'.",
        "401" => "`X-Api-Key` yok, geçersiz ya da iptal edilmiş.",
        "403" => "`mode_not_in_plan`: mod paketinizde yok (Starter yalnızca kurye; Growth + deniz + hava; Scale tümü) ya da `scope_missing`: anahtarın kapsamı yok.",
        "404" => "Bu referansla size ait bir sevkiyat yok (başka firmanınki de 404) ya da konum henüz yok.",
        "409" => path.EndsWith("milestones")
            ? "`milestone_conflict`: taş zaten işaretli, sıra atlandı ya da aynı anda başka istek güncelledi. Kayıt çoğaltılmaz."
            : "Bu referansla sevkiyat zaten var.",
        "422" => "Doğrulama hatası (bilinmeyen konum kodu, eksik alan, geçersiz kilometre taşı kodu). `detail` Türkçe.",
        "429" => "Paketinizin dakikalık istek sınırı aşıldı. `Retry-After` saniye cinsinden bekleme süresi.",
        _ => "Yanıt."
    };

    private static string? ShipmentExample(string code, string path, string contentType) => (code, contentType) switch
    {
        ("201" or "200", "application/json") when !path.EndsWith("position") => Examples.Shipment,
        ("200", "application/json") => Examples.Position,
        ("403", _) => CodedProblem(403, "Mod paketinizde yok", "Demiryolu taşımacılığı Scale paketinde kullanılabilir.", "mode_not_in_plan"),
        ("404", _) => CodedProblem(404, "Sevkiyat bulunamadı", "Bu referansla size ait bir sevkiyat yok.", "not_found"),
        ("409", _) => CodedProblem(409, "Kilometre taşı çakışması", "Bu kilometre taşı zaten işaretlenmiş.", "milestone_conflict"),
        ("422", _) => CodedProblem(422, "İstek doğrulanamadı", "Bilinmeyen konum kodu: XXXXX.", "validation"),
        ("401", _) => Problem(401, "Kimlik doğrulanamadı", "X-Api-Key başlığı geçersiz ya da eksik."),
        ("429", _) => Problem(429, "Çok fazla istek", "Growth paketinin dakikalık istek sınırı (120) aşıldı."),
        _ => null
    };

    private static string CodedProblem(int status, string title, string detail, string code) =>
        new JsonObject { ["title"] = title, ["status"] = status, ["detail"] = detail, ["code"] = code }.ToJsonString();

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

        public const string CreateSeaShipment = """
            {
              "mode": "sea", "origin": "TRAMB", "destination": "NLRTM", "via": ["GRPIR", "ESVLC"],
              "shipper": "Moda Kitabevi A.Ş.", "consignee": "Rotterdam Boekhandel B.V.", "cargo": "Kitap, paletli",
              "pieces": 22, "weightKg": 14200, "freeDays": 7,
              "equipment": { "kind": "Container40HC", "number": "TCNU 4826157" }, "documentNumber": "KO-2641-0093",
              "transportRef": "IMO9811000"
            }
            """;

        public const string CreateAirShipment = """
            {
              "mode": "air", "origin": "IST", "destination": "FRA",
              "shipper": "Moda Kitabevi A.Ş.", "consignee": "Frankfurt Lager GmbH", "cargo": "Fuar kitapları",
              "pieces": 12, "weightKg": 184, "equipment": { "kind": "ULD", "number": "AKE 12345 AK" }, "transportRef": "TK6652"
            }
            """;

        public const string CreateRailShipment = """
            {
              "mode": "rail", "origin": "TRMRS", "destination": "AZBAK", "via": ["GEAHK"],
              "shipper": "Moda Kitabevi A.Ş.", "consignee": "Bakü Kitap Dağıtım", "cargo": "Kitap ve kırtasiye",
              "pieces": 3, "weightKg": 72000, "freeDays": 2,
              "wagons": ["33 80 4572 118-4", "33 80 4572 119-2", "33 80 4572 120-0"], "transportRef": "BT-5521"
            }
            """;

        public const string RecordMilestone = """
            { "code": "DEP", "occurredAt": "2026-12-10T09:30:00+03:00", "note": "Gemi limandan ayrıldı" }
            """;

        public const string Shipment = """
            {
              "reference": "BKG-26-41873", "mode": "sea", "status": "InTransit", "statusLabel": "Yolda",
              "trackingUrl": "http://localhost:5005/t/9b2e…",
              "origin": { "code": "TRAMB", "name": "İstanbul / Ambarlı", "lat": 41.0, "lon": 28.98 },
              "destination": { "code": "NLRTM", "name": "Rotterdam", "lat": 51.97, "lon": 3.95 },
              "currentMilestoneSeq": 5, "nextMilestone": { "code": "PC1", "name": "Pire limanı çağrısı", "automatic": true },
              "milestones": [ { "seq": 5, "code": "DEP", "name": "Gemi kalkışı", "status": "Actual", "automatic": false, "actualAt": "2026-12-10T06:30:00Z", "source": "Api" } ]
            }
            """;

        public const string Position = """
            { "reference": "BKG-26-41873", "transportRef": "IMO9811000", "lat": 38.42, "lon": 25.91, "speedKmh": 31.5, "heading": 228, "altitudeFt": null, "recordedAt": "2026-12-10T07:02:11Z", "source": "Sim", "badge": "SİMÜLASYON" }
            """;

        public const string Problem400 = """
            { "title": "İstek doğrulanamadı", "status": 400, "errors": { "Customer.Phone": [ "Telefon numarası geçersiz." ], "Items": [ "En az bir ürün gönderilmelidir." ] } }
            """;
    }
}
