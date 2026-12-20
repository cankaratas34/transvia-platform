using System.Text.Json;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Services;
using KuryeOps.Web.Services.Ai;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace KuryeOps.Tests;

/// <summary>Asistanın sipariş aracı: takip kodu ve bağlantısı, tek ve net durum alanı, yetki kapsamı, salt okunurluk.</summary>
public class AssistantTrackingTests
{
    private sealed class FakeLinks : ITrackingLinks
    {
        public string For(string token) => "https://takip.test/t/" + token;
    }

    private static AssistantTools Tools(KuryeOps.Web.Data.KuryeOpsDbContext db) =>
        new(db, new TrafficService(db, new MemoryCache(new MemoryCacheOptions())), new FixedTime(new DateTime(2026, 12, 9, 10, 0, 0)), links: new FakeLinks());

    private static JsonElement Timeline(ToolOutcome o)
    {
        Assert.False(o.IsError);
        return JsonDocument.Parse(o.Content).RootElement.GetProperty("data");
    }

    [Fact]
    public async Task Order_tool_returns_tracking_code_and_link_from_the_same_source_as_the_detail_page()
    {
        using var db = AssistantTests.Seed();
        var token = db.Orders.Single(o => o.OrderNo == "KO-1").TrackingToken;

        var data = Timeline(await Tools(db).ExecuteAsync(new AssistantContext("s", Roles.MerchantStaff, 1),
            new LlmToolCall("1", "get_order_timeline", """{"orderNo":"KO-1"}"""), default));

        Assert.Equal(token, data.GetProperty("trackingCode").GetString());
        Assert.Equal("https://takip.test/t/" + token, data.GetProperty("trackingUrl").GetString());
    }

    [Fact]
    public async Task Store_user_cannot_get_another_stores_tracking_code()
    {
        using var db = AssistantTests.Seed();
        var other = db.Orders.Single(o => o.OrderNo == "KO-2").TrackingToken;

        var outcome = await Tools(db).ExecuteAsync(new AssistantContext("s", Roles.MerchantStaff, 1),
            new LlmToolCall("1", "get_order_timeline", """{"orderNo":"KO-2"}"""), default);

        Assert.True(outcome.IsError);
        Assert.DoesNotContain(other, outcome.Content);
        // Operasyon ekibi aynı siparişi görür.
        var ops = Timeline(await Tools(db).ExecuteAsync(new AssistantContext("d", Roles.Dispatcher, null),
            new LlmToolCall("2", "get_order_timeline", """{"orderNo":"KO-2"}"""), default));
        Assert.Equal(other, ops.GetProperty("trackingCode").GetString());
    }

    [Fact]
    public async Task Status_is_single_and_delivery_time_only_when_delivered()
    {
        using var db = AssistantTests.Seed();
        var ctx = new AssistantContext("d", Roles.Dispatcher, null);

        var open = Timeline(await Tools(db).ExecuteAsync(ctx, new LlmToolCall("1", "get_order_timeline", """{"orderNo":"KO-1"}"""), default));
        Assert.Equal(DeliveryStatuses.DisplayName(DeliveryStatuses.Assigned), open.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, open.GetProperty("deliveredAt").ValueKind);

        var order = db.Orders.Single(o => o.OrderNo == "KO-1");
        order.OrderStatusId = TestDb.StatusId(db, DeliveryStatuses.Delivered);
        db.Deliveries.Single(d => d.DeliveryId == 1).DeliveredAt = new DateTime(2026, 12, 9, 9, 45, 0);
        db.SaveChanges();

        var done = Timeline(await Tools(db).ExecuteAsync(ctx, new LlmToolCall("2", "get_order_timeline", """{"orderNo":"KO-1"}"""), default));
        Assert.Equal(DeliveryStatuses.DisplayName(DeliveryStatuses.Delivered), done.GetProperty("status").GetString());
        Assert.Equal("2026-12-09 09:45", done.GetProperty("deliveredAt").GetString());
    }

    [Fact]
    public async Task Tool_does_not_change_any_record_and_system_prompt_carries_the_rules()
    {
        using var db = AssistantTests.Seed();
        var before = (db.Orders.Count(), db.DeliveryEvents.Count(), db.Orders.Single(o => o.OrderNo == "KO-1").OrderStatusId);
        var llm = new ScriptedLlm(ScriptedLlm.ToolUse("t1", "get_order_timeline", """{"orderNo":"KO-1"}"""), ScriptedLlm.Final("Atandı."));

        await AssistantTests.Assistant(db, llm).AskAsync(new AssistantContext("d", Roles.Dispatcher, null), "KO-1 takip numarası?");

        Assert.Equal(before, (db.Orders.Count(), db.DeliveryEvents.Count(), db.Orders.Single(o => o.OrderNo == "KO-1").OrderStatusId));
        var system = llm.Requests[0].System;
        Assert.Contains("yalnızca araç çıktısındaki Status alanından", system);
        Assert.Contains("TrackingCode", system);
    }
}
