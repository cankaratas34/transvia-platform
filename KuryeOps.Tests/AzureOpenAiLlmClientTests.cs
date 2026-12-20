using System.Net;
using System.Text.Json.Nodes;
using KuryeOps.Web.Services.Ai;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace KuryeOps.Tests;

/// <summary>Sahte HTTP işleyicisiyle: gerçek ağ çağrısı yok. Anahtar ve adres sahtedir.</summary>
public class AzureOpenAiLlmClientTests
{
    private const string Endpoint = "https://foundry-can-ai-lab.services.ai.azure.com/openai/v1/chat/completions";

    private static AzureOpenAiLlmClient Client(FakeHttpHandler handler, string? key = "sahte-anahtar", string? endpoint = Endpoint, int timeoutSeconds = 20) =>
        new(new HttpClient(handler), Options.Create(new AiOptions { Provider = AiOptions.AzureOpenAi, ApiKey = key, Endpoint = endpoint!, Model = "gpt-4.1-mini", TimeoutSeconds = timeoutSeconds }));

    private static LlmRequest Request(params LlmMessage[] extra) => new("Sistem", [LlmMessage.UserText("Geciken siparişler?"), .. extra],
        [new LlmTool("get_late_orders", "Geciken siparişler", JsonNode.Parse("""{"type":"object","properties":{},"additionalProperties":false}""")!.AsObject())]);

    [Fact]
    public async Task Plain_Text_Reply_And_Request_Shape()
    {
        var handler = FakeHttpHandler.Json("""{"choices":[{"message":{"role":"assistant","content":"Üç sipariş geç."},"finish_reason":"stop"}]}""");

        var reply = await Client(handler).CompleteAsync(Request());

        var (req, body) = Assert.Single(handler.Calls);
        Assert.Equal(HttpMethod.Post, req.Method);
        Assert.Equal(Endpoint, req.RequestUri!.ToString());
        Assert.Equal("sahte-anahtar", req.Headers.GetValues("api-key").Single());
        Assert.False(req.Headers.Contains("x-api-key"));
        Assert.False(req.Headers.Contains("Authorization"));
        var json = JsonNode.Parse(body)!;
        Assert.Equal("gpt-4.1-mini", (string?)json["model"]);   // v1 yolunda "model" zorunlu, her zaman Ai:Model
        Assert.DoesNotContain("api-version", req.RequestUri!.Query);
        Assert.Equal("system", (string?)json["messages"]![0]!["role"]);
        Assert.Equal("Sistem", (string?)json["messages"]![0]!["content"]);
        Assert.Equal("user", (string?)json["messages"]![1]!["role"]);
        Assert.Equal("function", (string?)json["tools"]![0]!["type"]);
        Assert.Equal("get_late_orders", (string?)json["tools"]![0]!["function"]!["name"]);
        Assert.NotNull(json["tools"]![0]!["function"]!["parameters"]);
        Assert.True(reply.IsConfigured);
        Assert.True(reply.IsAvailable);
        Assert.Equal("Üç sipariş geç.", reply.Text);
        Assert.Empty(reply.ToolCalls);
        Assert.Equal("end_turn", reply.StopReason);
    }

    [Fact]
    public async Task Model_Field_Always_Follows_The_Configured_Model()
    {
        var handler = FakeHttpHandler.Json("""{"choices":[{"message":{"content":"x"},"finish_reason":"stop"}]}""");
        var client = new AzureOpenAiLlmClient(new HttpClient(handler),
            Options.Create(new AiOptions { ApiKey = "sahte-anahtar", Endpoint = Endpoint, Model = "baska-dagitim" }));

        await client.CompleteAsync(Request());

        Assert.Equal("baska-dagitim", (string?)JsonNode.Parse(handler.Calls.Single().Body)!["model"]);
    }

    [Fact]
    public async Task Tool_Call_Is_Parsed_And_Mapped_To_Blocks()
    {
        var handler = FakeHttpHandler.Json("""
            {"choices":[{"message":{"role":"assistant","content":null,"tool_calls":[
              {"id":"call_1","type":"function","function":{"name":"get_late_orders","arguments":"{\"limit\":5}"}}]},
              "finish_reason":"tool_calls"}]}
            """);

        var reply = await Client(handler).CompleteAsync(Request());

        Assert.True(reply.IsAvailable);
        var call = Assert.Single(reply.ToolCalls);
        Assert.Equal("call_1", call.Id);
        Assert.Equal("get_late_orders", call.Name);
        Assert.Equal(5, (int)JsonNode.Parse(call.ArgumentsJson)!["limit"]!);
        Assert.Equal("tool_use", reply.StopReason);
        // Asistan bu içeriği olduğu gibi geri gönderir: Anthropic ile aynı blok biçimi.
        var block = Assert.IsType<JsonArray>(reply.AssistantContent)[0]!;
        Assert.Equal("tool_use", (string?)block["type"]);
        Assert.Equal("call_1", (string?)block["id"]);
        Assert.Equal(5, (int)block["input"]!["limit"]!);
    }

    [Fact]
    public async Task Tool_Results_Round_Trip_As_Chat_Completions_Messages()
    {
        var handler = FakeHttpHandler.Json("""{"choices":[{"message":{"content":"Tamam"},"finish_reason":"stop"}]}""");
        var assistantBlocks = JsonNode.Parse("""[{"type":"text","text":"Bakıyorum."},{"type":"tool_use","id":"call_1","name":"get_late_orders","input":{"limit":5}}]""")!;

        await Client(handler).CompleteAsync(Request(LlmMessage.Assistant(assistantBlocks), LlmMessage.ToolResults([("call_1", "[]", false)])));

        var messages = JsonNode.Parse(handler.Calls.Single().Body)!["messages"]!.AsArray();
        var assistant = messages[2]!;
        Assert.Equal("assistant", (string?)assistant["role"]);
        Assert.Equal("Bakıyorum.", (string?)assistant["content"]);
        Assert.Equal("call_1", (string?)assistant["tool_calls"]![0]!["id"]);
        Assert.Equal("""{"limit":5}""", (string?)assistant["tool_calls"]![0]!["function"]!["arguments"]);
        var tool = messages[3]!;
        Assert.Equal("tool", (string?)tool["role"]);
        Assert.Equal("call_1", (string?)tool["tool_call_id"]);
        Assert.Equal("[]", (string?)tool["content"]);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, "http_429")]
    [InlineData(HttpStatusCode.Unauthorized, "http_401")]
    [InlineData(HttpStatusCode.InternalServerError, "http_500")]
    public async Task Http_Error_Is_Unavailable_Not_An_Exception(HttpStatusCode status, string error)
    {
        var reply = await Client(FakeHttpHandler.Json("""{"error":{"message":"gizli ayrıntı"}}""", status)).CompleteAsync(Request());

        Assert.True(reply.IsConfigured);
        Assert.False(reply.IsAvailable);
        Assert.Equal(error, reply.Error);
        Assert.DoesNotContain("gizli", reply.Error);
    }

    [Fact]
    public async Task Timeout_Is_Unavailable()
    {
        var handler = new FakeHttpHandler(async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return new HttpResponseMessage(); });

        var reply = await Client(handler, timeoutSeconds: 1).CompleteAsync(Request());

        Assert.False(reply.IsAvailable);
        Assert.Equal("timeout", reply.Error);
    }

    [Fact]
    public async Task Network_Error_Is_Unavailable()
    {
        var handler = new FakeHttpHandler((_, _) => throw new HttpRequestException("bağlantı yok"));

        var reply = await Client(handler).CompleteAsync(Request());

        Assert.False(reply.IsAvailable);
        Assert.Equal("network", reply.Error);
    }

    [Theory]
    [InlineData("""{"choices":[]}""")]
    [InlineData("""{"degisik":1}""")]
    [InlineData("""{"choices":[{"message":{"content":"x"},"finish_reason":"content_filter"}]}""")]
    public async Task Malformed_Or_Filtered_Reply_Is_Unavailable(string json)
    {
        var reply = await Client(FakeHttpHandler.Json(json)).CompleteAsync(Request());

        Assert.False(reply.IsAvailable);
    }

    [Theory]
    [InlineData(null, Endpoint)]
    [InlineData("", Endpoint)]
    [InlineData("sahte-anahtar", null)]
    [InlineData("sahte-anahtar", "https://api.anthropic.com/v1/messages")]
    public async Task Missing_Key_Or_Endpoint_Never_Calls_The_Network(string? key, string? endpoint)
    {
        var handler = FakeHttpHandler.Json("""{"choices":[]}""");
        var client = Client(handler, key, endpoint);

        var reply = await client.CompleteAsync(Request());

        Assert.False(client.IsConfigured);
        Assert.Same(LlmReply.NotConfigured, reply);
        Assert.Empty(handler.Calls);
    }

    private static ILlmClient Resolve(Dictionary<string, string?> settings)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.Configure<AiOptions>(config.GetSection(AiOptions.Section));
        services.AddKuryeOpsLlm();
        return services.BuildServiceProvider().GetRequiredService<ILlmClient>();
    }

    [Fact]
    public void Provider_Setting_Selects_The_Client()
    {
        Assert.IsType<AnthropicLlmClient>(Resolve([]));
        Assert.IsType<AnthropicLlmClient>(Resolve(new() { ["Ai:Provider"] = "Anthropic" }));
        Assert.IsType<AzureOpenAiLlmClient>(Resolve(new() { ["Ai:Provider"] = "AzureOpenAI" }));
        Assert.IsType<AzureOpenAiLlmClient>(Resolve(new() { ["Ai:Provider"] = "azureopenai" }));
    }

    [Fact]
    public void Key_And_Endpoint_Are_Not_In_Repo_Json()
    {
        var root = Directory.GetParent(Directory.GetCurrentDirectory())!;
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "KuryeOps.slnx"))) root = root.Parent;
        foreach (var file in Directory.GetFiles(Path.Combine(root!.FullName, "KuryeOps.Web"), "appsettings*.json"))
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotContain("api-key", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("openai.azure.com", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("\"ApiKey\"", text);
        }
    }
}
