using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using KuryeOps.Web.Services.Ai;
using Microsoft.Extensions.Options;

namespace KuryeOps.Tests;

/// <summary>Sahte HTTP işleyicisi: gerçek API'ye hiç gidilmez.</summary>
public sealed class FakeHttpHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
{
    public List<(HttpRequestMessage Request, string Body)> Calls { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
        Calls.Add((request, body));
        return await respond(request, ct);
    }

    public static FakeHttpHandler Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new((_, _) => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") }));
}

public class LlmClientTests
{
    private static AnthropicLlmClient Client(FakeHttpHandler handler, string? key = "test-key", int timeoutSeconds = 20) =>
        new(new HttpClient(handler), Options.Create(new AiOptions { ApiKey = key, TimeoutSeconds = timeoutSeconds }));

    private static LlmRequest Request() => new("Sistem", [LlmMessage.UserText("Geciken siparişler?")],
        [new LlmTool("get_late_orders", "Geciken siparişler", JsonNode.Parse("""{"type":"object","properties":{},"additionalProperties":false}""")!.AsObject())]);

    [Fact]
    public async Task Builds_Request_With_Headers_And_Model()
    {
        var handler = FakeHttpHandler.Json("""{"content":[{"type":"text","text":"Tamam"}],"stop_reason":"end_turn"}""");

        var reply = await Client(handler).CompleteAsync(Request());

        var (req, body) = Assert.Single(handler.Calls);
        Assert.Equal(HttpMethod.Post, req.Method);
        Assert.Equal("https://api.anthropic.com/v1/messages", req.RequestUri!.ToString());
        Assert.Equal("test-key", req.Headers.GetValues("x-api-key").Single());
        Assert.Equal("2023-06-01", req.Headers.GetValues("anthropic-version").Single());
        var json = JsonNode.Parse(body)!;
        Assert.Equal("claude-haiku-5-5", (string?)json["model"]);
        Assert.Equal(800, (int)json["max_tokens"]!);
        Assert.Equal("Sistem", (string?)json["system"]);
        Assert.Equal("get_late_orders", (string?)json["tools"]![0]!["name"]);
        Assert.NotNull(json["tools"]![0]!["input_schema"]);
        Assert.Equal("user", (string?)json["messages"]![0]!["role"]);
        Assert.Null(json["temperature"]);
        Assert.True(reply.IsAvailable);
        Assert.Equal("Tamam", reply.Text);
    }

    [Fact]
    public async Task Parses_Tool_Use_Blocks()
    {
        var handler = FakeHttpHandler.Json("""
            {"content":[
              {"type":"thinking","thinking":"","signature":"abc"},
              {"type":"text","text":"Bakıyorum."},
              {"type":"tool_use","id":"toolu_1","name":"get_order_timeline","input":{"orderNo":"KO-1"}}
            ],"stop_reason":"tool_use"}
            """);

        var reply = await Client(handler).CompleteAsync(Request());

        var call = Assert.Single(reply.ToolCalls);
        Assert.Equal(("toolu_1", "get_order_timeline"), (call.Id, call.Name));
        Assert.Equal("KO-1", (string?)JsonNode.Parse(call.ArgumentsJson)!["orderNo"]);
        Assert.Equal("tool_use", reply.StopReason);
        Assert.Equal("Bakıyorum.", reply.Text);
        // Düşünme blokları dahil yanıt içeriği aynen geri gönderilmek üzere saklanır.
        Assert.Equal(3, reply.AssistantContent!.AsArray().Count);
    }

    [Fact]
    public async Task Timeout_Returns_Not_Available_Not_Exception()
    {
        var handler = new FakeHttpHandler(async (_, ct) => { await Task.Delay(TimeSpan.FromSeconds(30), ct); return new HttpResponseMessage(HttpStatusCode.OK); });

        var reply = await Client(handler, timeoutSeconds: 1).CompleteAsync(Request());

        Assert.True(reply.IsConfigured);
        Assert.False(reply.IsAvailable);
        Assert.Equal("timeout", reply.Error);
    }

    [Fact]
    public async Task Api_Error_Returns_Not_Available()
    {
        var reply = await Client(FakeHttpHandler.Json("""{"type":"error","error":{"type":"overloaded_error"}}""", (HttpStatusCode)529)).CompleteAsync(Request());

        Assert.False(reply.IsAvailable);
        Assert.Equal("http_529", reply.Error);
    }

    [Fact]
    public async Task Missing_Key_Makes_No_Network_Call()
    {
        var handler = FakeHttpHandler.Json("{}");

        var reply = await Client(handler, key: " ").CompleteAsync(Request());

        Assert.Empty(handler.Calls);
        Assert.False(reply.IsConfigured);
        Assert.False(reply.IsAvailable);
    }
}
