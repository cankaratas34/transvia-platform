using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace KuryeOps.Web.Services.Ai;

/// <summary>
/// Azure AI Foundry (Azure OpenAI) Chat Completions istemcisi: araç çağırma (function calling) dahil. Ham HTTP.
/// <c>Ai:Endpoint</c> tam chat completions adresidir (v1 yolunda api-version yok; eski dağıtım adresinde query ile gelebilir), <c>Ai:Model</c> dağıtım adıdır ve gövdedeki "model" alanına her zaman yazılır (v1 yolunda zorunlu), anahtar
/// <c>api-key</c> başlığıyla gider ve yalnızca user-secrets ya da ortam değişkeninde durur.
/// Konuşma sözleşmesi AnthropicLlmClient ile aynıdır (içerik blokları: text, tool_use, tool_result); bu sınıf onları
/// Chat Completions biçimine çevirir ve yanıtı aynı bloklara geri çevirir, böylece asistan sağlayıcıdan habersizdir.
/// Anahtar ya da adres yoksa ağa çıkmaz; zaman aşımı, ağ ve API hataları istisna değil "kullanılamıyor" yanıtıdır.
/// </summary>
public sealed class AzureOpenAiLlmClient(HttpClient http, IOptions<AiOptions> options, ILogger<AzureOpenAiLlmClient>? log = null) : ILlmClient
{
    private readonly AiOptions opt = options.Value;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(opt.ApiKey)
        && Uri.TryCreate(opt.Endpoint, UriKind.Absolute, out var uri)
        && uri.AbsolutePath.Contains("/chat/completions", StringComparison.OrdinalIgnoreCase);

    public async Task<LlmReply> CompleteAsync(LlmRequest request, CancellationToken ct = default)
    {
        if (!IsConfigured) return LlmReply.NotConfigured;

        var body = new JsonObject
        {
            // v1 yolunda "model" zorunludur (dağıtım adı); eski dağıtım adreslerinde yoksayılır.
            ["model"] = opt.Model,
            ["max_tokens"] = opt.MaxTokens,
            ["messages"] = ToMessages(request)
        };
        if (request.Tools.Count > 0)
            body["tools"] = new JsonArray(request.Tools.Select(t => (JsonNode)new JsonObject
            {
                ["type"] = "function",
                ["function"] = new JsonObject
                {
                    ["name"] = t.Name,
                    ["description"] = t.Description,
                    ["parameters"] = t.InputSchema.DeepClone()
                }
            }).ToArray());

        using var message = new HttpRequestMessage(HttpMethod.Post, opt.Endpoint) { Content = JsonContent.Create(body) };
        message.Headers.Add("api-key", opt.ApiKey);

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

    /// <summary>Sistem istemi + konuşma: içerik blokları Chat Completions mesajlarına çevrilir.</summary>
    private static JsonArray ToMessages(LlmRequest request)
    {
        var list = new JsonArray { new JsonObject { ["role"] = "system", ["content"] = request.System } };
        foreach (var m in request.Messages)
        {
            if (m.Content is not JsonArray blocks)
            {
                list.Add(new JsonObject { ["role"] = m.Role, ["content"] = (string?)m.Content?.AsValue() ?? "" });
                continue;
            }

            if (m.Role == "assistant")
            {
                var text = string.Join("\n", blocks.Where(b => (string?)b?["type"] == "text").Select(b => (string?)b!["text"]));
                var calls = new JsonArray(blocks.Where(b => (string?)b?["type"] == "tool_use").Select(b => (JsonNode)new JsonObject
                {
                    ["id"] = (string?)b!["id"],
                    ["type"] = "function",
                    ["function"] = new JsonObject { ["name"] = (string?)b["name"], ["arguments"] = b["input"]?.ToJsonString() ?? "{}" }
                }).ToArray());
                var assistant = new JsonObject { ["role"] = "assistant", ["content"] = string.IsNullOrEmpty(text) ? null : text };
                if (calls.Count > 0) assistant["tool_calls"] = calls;
                list.Add(assistant);
                continue;
            }

            // Kullanıcı blokları: araç sonuçları ayrı "tool" mesajları olur, metin bloğu kullanıcı mesajı.
            foreach (var b in blocks)
            {
                if ((string?)b?["type"] == "tool_result")
                    list.Add(new JsonObject { ["role"] = "tool", ["tool_call_id"] = (string?)b["tool_use_id"], ["content"] = (string?)b["content"] ?? "" });
                else if ((string?)b?["type"] == "text")
                    list.Add(new JsonObject { ["role"] = "user", ["content"] = (string?)b["text"] ?? "" });
            }
        }
        return list;
    }

    private static LlmReply Parse(JsonNode? json)
    {
        if (json?["choices"] is not JsonArray { Count: > 0 } choices || choices[0]?["message"] is not JsonObject msg)
            return LlmReply.Unavailable("bad_response");
        var finish = (string?)choices[0]!["finish_reason"];
        // İçerik filtresi yanıtı kestiyse içerik kullanılmaz.
        if (finish == "content_filter") return LlmReply.Unavailable("refusal");

        var text = ((string?)msg["content"] ?? "").Trim();
        var calls = new List<LlmToolCall>();
        var blocks = new JsonArray();
        if (text.Length > 0) blocks.Add(new JsonObject { ["type"] = "text", ["text"] = text });
        if (msg["tool_calls"] is JsonArray toolCalls)
            foreach (var c in toolCalls)
            {
                var args = (string?)c?["function"]?["arguments"];
                if (string.IsNullOrWhiteSpace(args)) args = "{}";
                JsonNode input;
                try { input = JsonNode.Parse(args) ?? new JsonObject(); }
                catch (JsonException) { return LlmReply.Unavailable("bad_response"); }
                var id = (string?)c?["id"] ?? "";
                var name = (string?)c?["function"]?["name"] ?? "";
                calls.Add(new LlmToolCall(id, name, args));
                blocks.Add(new JsonObject { ["type"] = "tool_use", ["id"] = id, ["name"] = name, ["input"] = input });
            }

        var stop = finish switch { "tool_calls" => "tool_use", "length" => "max_tokens", _ => "end_turn" };
        return new LlmReply(true, true, text, calls, blocks, stop, null);
    }
}
