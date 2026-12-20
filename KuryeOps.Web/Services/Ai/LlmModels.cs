using System.Text.Json.Nodes;

namespace KuryeOps.Web.Services.Ai;

/// <summary>Yapay zeka ayarları ("Ai" bölümü). Anahtar yalnızca user-secrets'ta tutulur; repoda yoktur.</summary>
public sealed class AiOptions
{
    public const string Section = "Ai";
    /// <summary>"Anthropic" (varsayılan) ya da "AzureOpenAI" (Azure AI Foundry, Chat Completions).</summary>
    public string Provider { get; set; } = Anthropic;
    public const string Anthropic = "Anthropic";
    public const string AzureOpenAi = "AzureOpenAI";

    /// <summary>Anahtar: user-secrets ya da ortam değişkeni (Ai__ApiKey). Repodaki json'a yazılmaz.</summary>
    public string? ApiKey { get; set; }
    /// <summary>Anthropic'te model adı, Azure OpenAI'da dağıtım adı (ör. gpt-4.1-mini).</summary>
    public string Model { get; set; } = "claude-haiku-5-5";
    /// <summary>Azure OpenAI'da tam chat completions adresi, örn. https://foundry-can-ai-lab.services.ai.azure.com/openai/v1/chat/completions (user-secrets / ortam değişkeni).</summary>
    public string Endpoint { get; set; } = "https://api.anthropic.com/v1/messages";
    public int TimeoutSeconds { get; set; } = 20;
    public int MaxTokens { get; set; } = 800;
    public int DailyLimitPerMerchant { get; set; } = 100;
}

/// <summary>Modelin çağırabileceği araç: ad, açıklama, JSON şeması.</summary>
public sealed record LlmTool(string Name, string Description, JsonObject InputSchema);

public sealed record LlmToolCall(string Id, string Name, string ArgumentsJson);

/// <summary>Bir konuşma mesajı. İçerik düz metin ya da içerik blokları dizisidir (araç sonuçları, modelin önceki yanıtı).</summary>
public sealed record LlmMessage(string Role, JsonNode Content)
{
    public static LlmMessage UserText(string text) => new("user", JsonValue.Create(text));

    /// <summary>Modelin yanıtı (düşünme blokları dahil) değiştirilmeden geri gönderilir; API bunu bekler.</summary>
    public static LlmMessage Assistant(JsonNode content) => new("assistant", content.DeepClone());

    public static LlmMessage ToolResults(IEnumerable<(string ToolUseId, string Content, bool IsError)> results) =>
        new("user", new JsonArray(results.Select(r => (JsonNode)new JsonObject
        {
            ["type"] = "tool_result",
            ["tool_use_id"] = r.ToolUseId,
            ["content"] = r.Content,
            ["is_error"] = r.IsError
        }).ToArray()));
}

public sealed record LlmRequest(string System, IReadOnlyList<LlmMessage> Messages, IReadOnlyList<LlmTool> Tools);

/// <summary>
/// Model yanıtı. <see cref="IsConfigured"/> false: anahtar yok (ağa çıkılmadı). <see cref="IsAvailable"/> false: zaman aşımı,
/// ağ ya da API hatası; çağıran kural tabanlı açıklamaya düşer. İstemci hiçbir durumda istisna fırlatmaz (iptal hariç).
/// </summary>
public sealed record LlmReply(bool IsConfigured, bool IsAvailable, string Text, IReadOnlyList<LlmToolCall> ToolCalls,
    JsonNode? AssistantContent, string? StopReason, string? Error)
{
    public static LlmReply NotConfigured { get; } = new(false, false, "", [], null, null, "not_configured");
    public static LlmReply Unavailable(string error) => new(true, false, "", [], null, null, error);
}

public interface ILlmClient
{
    bool IsConfigured { get; }
    Task<LlmReply> CompleteAsync(LlmRequest request, CancellationToken ct = default);
}
