using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace KuryeOps.Web.Services.Ai;

/// <summary>
/// Claude Messages API istemcisi (ham HTTP, plan gereği). Anahtar yoksa ağa çıkmaz. Zaman aşımı, ağ ve API hataları
/// istisna değil "kullanılamıyor" yanıtıdır; asistan bu durumda kural tabanlı açıklamaya düşer.
/// </summary>
public sealed class AnthropicLlmClient(HttpClient http, IOptions<AiOptions> options, ILogger<AnthropicLlmClient>? log = null) : ILlmClient
{
    private const string ApiVersion = "2023-06-01";
    private readonly AiOptions opt = options.Value;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(opt.ApiKey);

    public async Task<LlmReply> CompleteAsync(LlmRequest request, CancellationToken ct = default)
    {
        if (!IsConfigured) return LlmReply.NotConfigured;

        var body = new JsonObject
        {
            ["model"] = opt.Model,
            ["max_tokens"] = opt.MaxTokens,
            ["system"] = request.System,
            // Kısa operasyon yanıtları: düşük çaba, düşük gecikme ve maliyet.
            ["output_config"] = new JsonObject { ["effort"] = "low" },
            ["messages"] = new JsonArray(request.Messages.Select(m => (JsonNode)new JsonObject
            {
                ["role"] = m.Role,
                ["content"] = m.Content.DeepClone()
            }).ToArray())
        };
        if (request.Tools.Count > 0)
            body["tools"] = new JsonArray(request.Tools.Select(t => (JsonNode)new JsonObject
            {
                ["name"] = t.Name,
                ["description"] = t.Description,
                ["input_schema"] = t.InputSchema.DeepClone()
            }).ToArray());

        using var message = new HttpRequestMessage(HttpMethod.Post, opt.Endpoint) { Content = JsonContent.Create(body) };
        message.Headers.Add("x-api-key", opt.ApiKey);
        message.Headers.Add("anthropic-version", ApiVersion);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(opt.TimeoutSeconds));
        try
        {
            using var response = await http.SendAsync(message, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                log?.LogWarning("Yapay zeka API'si {Status} döndü.", (int)response.StatusCode);
                return LlmReply.Unavailable($"http_{(int)response.StatusCode}");
            }
            var json = await JsonNode.ParseAsync(await response.Content.ReadAsStreamAsync(timeout.Token), cancellationToken: timeout.Token);
            return Parse(json);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            log?.LogWarning("Yapay zeka API'si {Seconds} sn içinde yanıt vermedi.", opt.TimeoutSeconds);
            return LlmReply.Unavailable("timeout");
        }
        catch (HttpRequestException ex)
        {
            log?.LogWarning(ex, "Yapay zeka API'sine ulaşılamadı.");
            return LlmReply.Unavailable("network");
        }
        catch (JsonException)
        {
            return LlmReply.Unavailable("bad_response");
        }
    }

    private static LlmReply Parse(JsonNode? json)
    {
        if (json?["content"] is not JsonArray content) return LlmReply.Unavailable("bad_response");
        var stop = (string?)json["stop_reason"];
        // Güvenlik sınıflandırıcısı reddettiyse içerik kullanılmaz.
        if (stop == "refusal") return LlmReply.Unavailable("refusal");

        var text = string.Join("\n", content
            .Where(b => (string?)b?["type"] == "text")
            .Select(b => (string?)b!["text"])
            .Where(t => !string.IsNullOrWhiteSpace(t))).Trim();
        var calls = content
            .Where(b => (string?)b?["type"] == "tool_use")
            .Select(b => new LlmToolCall((string?)b!["id"] ?? "", (string?)b["name"] ?? "", b["input"]?.ToJsonString() ?? "{}"))
            .ToList();
        return new LlmReply(true, true, text, calls, content.DeepClone(), stop, null);
    }
}
