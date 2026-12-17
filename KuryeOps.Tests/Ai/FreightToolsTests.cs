using System.Text.Json.Nodes;
using KuryeOps.Tests.Freight;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Admin;
using KuryeOps.Web.Services.Ai;
using KuryeOps.Web.Services.Billing;
using KuryeOps.Web.Services.Freight;
using KuryeOps.Web.Services;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace KuryeOps.Tests.Ai;

public class FreightToolsTests
{
    private static readonly DateTime Now = FreightTestDb.Now;
    private static readonly AssistantContext Staff1 = new("staff-1", Roles.MerchantStaff, 1);
    private static readonly AssistantContext Dispatcher = new("disp-1", Roles.Dispatcher, null);

    /// <summary>
    /// Mağaza 1: deniz (Rotterdam'da boşaltıldı, 7 serbest günün 6'sı geçti → demuraj riski), hava (kalkış planı geçti → gecikmiş).
    /// Mağaza 2: deniz "OTHER-SEA" (gizli olmalı).
    /// </summary>
    private static async Task<KuryeOpsDbContext> SeedAsync(bool ai = true)
    {
        var db = FreightTestDb.Create();
        if (ai) db.MerchantAddOns.Add(new MerchantAddOn { MerchantId = 1, AddOnCode = AddOnCatalog.AiAssistant, IsEnabled = true, ChangedAt = Now.AddDays(-10) });
        db.SaveChanges();
        var past = new UtcFixedTime(Now.AddDays(-20));
        var svc = FreightTestDb.Service(db, clock: past);
        var sea = await svc.CreateAsync(FreightTestDb.SeaRequest("BKG-1") with { InternalNote = "İÇ NOT" }, 1);
        foreach (var c in new[] { "BKG", "EMP", "GTI", "LOD", "DEP", "PC1", "PC2", "ARR" })
            await svc.RecordMilestoneAsync(sea.ShipmentId, c, MilestoneSource.Manual, Roles.Dispatcher, "op", null, null);
        await FreightTestDb.Service(db, clock: new UtcFixedTime(Now.AddDays(-6)))
            .RecordMilestoneAsync(sea.ShipmentId, "DIS", MilestoneSource.Manual, Roles.Dispatcher, "op", null, null);
        var air = await FreightTestDb.Service(db, clock: new UtcFixedTime(Now.AddDays(-1)))
            .CreateAsync(FreightTestDb.AirRequest() with { PlannedDepartureUtc = Now.AddHours(-6) }, 1);
        await FreightTestDb.Service(db, clock: new UtcFixedTime(Now.AddDays(-1))).CreateAsync(FreightTestDb.SeaRequest("OTHER-SEA"), 2);
        return db;
    }

    private static FreightTools Tools(KuryeOpsDbContext db) => new(new ShipmentQueries(db, new UtcFixedTime(Now)), new UtcFixedTime(Now));

    private static OperationsAssistant Assistant(KuryeOpsDbContext db, ILlmClient llm)
    {
        var clock = new UtcFixedTime(Now);
        var plans = FreightTestDb.Plans(db);
        var tools = new AssistantTools(db, new TrafficService(db, new MemoryCache(new MemoryCacheOptions())), clock, Tools(db));
        return new OperationsAssistant(llm, tools, new RuleBasedExplainer(tools), new FeatureGate(db, plans),
            new QuotaService(db, plans, clock), new AuditService(db, clock), db,
            Options.Create(new AiOptions { ApiKey = "x", DailyLimitPerMerchant = 100 }), clock);
    }

    private static LlmToolCall Call(string name, object? args = null) =>
        new("t1", name, args is null ? "{}" : System.Text.Json.JsonSerializer.Serialize(args));

    [Fact]
    public async Task Tool_calls_are_scoped_to_callers_merchant()
    {
        using var db = await SeedAsync();
        var tools = Tools(db);

        var list = await tools.ExecuteAsync(Staff1, Call("list_shipments"), default);
        Assert.Contains("BKG-1", list!.Content);
        Assert.DoesNotContain("OTHER-SEA", list.Content);

        var other = await tools.ExecuteAsync(Staff1, Call("get_shipment", new { reference = "OTHER-SEA" }), default);
        Assert.True(other!.IsError);
        Assert.Contains("bulunamadı", other.Content);

        var own = await tools.ExecuteAsync(Staff1, Call("get_shipment", new { reference = "BKG-1" }), default);
        Assert.False(own!.IsError);
        Assert.Contains("TCNU 4826157", own.Content);
        Assert.DoesNotContain("İÇ NOT", own.Content);            // iç not modele gitmez
        Assert.DoesNotContain("trackingToken", own.Content);

        foreach (var name in new[] { "delayed_shipments", "demurrage_risk" })
            Assert.DoesNotContain("OTHER-SEA", (await tools.ExecuteAsync(Staff1, Call(name, new { daysAhead = 30 }), default))!.Content);

        // Admin hepsini görür; Dispatcher kurye modundadır, yük sevkiyatlarını asistan üzerinden de göremez (mod izolasyonu).
        Assert.Contains("OTHER-SEA", (await tools.ExecuteAsync(new AssistantContext("adm-1", Roles.Admin, null), Call("list_shipments", new { mode = "sea" }), default))!.Content);
        var leak = await tools.ExecuteAsync(Dispatcher, Call("list_shipments", new { mode = "sea" }), default);
        Assert.True(leak!.IsError);
        Assert.DoesNotContain("OTHER-SEA", leak.Content);
        // Sevkiyat aracı değilse null: AssistantTools kendi araçlarına bakar.
        Assert.Null(await tools.ExecuteAsync(Staff1, Call("get_late_orders"), default));
    }

    [Fact]
    public async Task Tools_hidden_when_ai_addon_off()
    {
        using var db = await SeedAsync(ai: false);
        var llm = new ScriptedLlm(ScriptedLlm.Final("x"));
        var assistant = Assistant(db, llm);

        Assert.False(await assistant.IsAvailableAsync(Staff1));
        var answer = await assistant.AskAsync(Staff1, "Hangi konteynerlerde demuraj riski var?");
        Assert.Equal(AssistantStatus.Forbidden, answer.Status);
        Assert.Empty(llm.Requests);                                // araçlar modele hiç sunulmadı

        // Eklenti açıkken araç tanımları modele gider.
        using var on = await SeedAsync(ai: true);
        var llm2 = new ScriptedLlm(ScriptedLlm.Final("Tamam"));
        await Assistant(on, llm2).AskAsync(Staff1, "Gecikmeli sevkiyat?");
        var names = llm2.Requests.Single().Tools.Select(t => t.Name).ToList();
        Assert.Contains("demurrage_risk", names);
        Assert.Contains("draft_customer_update", names);
    }

    [Fact]
    public async Task Rule_based_fallback_answers_delayed_and_demurrage_questions_without_llm()
    {
        using var db = await SeedAsync();
        var llm = new ScriptedLlm(ScriptedLlm.Final("x")) { IsConfigured = false };
        var assistant = Assistant(db, llm);

        var delayed = await assistant.AskAsync(Staff1, "Bu hafta gecikmeli hava sevkiyatları?");
        Assert.False(delayed.UsedAi);
        var awb = db.Shipments.Single(x => x.Mode == "air" && x.MerchantId == 1).ReferenceNo;
        Assert.Contains(awb, delayed.Text);                        // kalkış planı 6 saat önce geçti
        Assert.Contains("planlanan kalkış", delayed.Text);
        Assert.DoesNotContain("OTHER-SEA", delayed.Text);

        var risk = await assistant.AskAsync(Staff1, "Hangi konteynerlerde demuraj riski var?");
        Assert.False(risk.UsedAi);
        Assert.Contains("TCNU 4826157", risk.Text);
        Assert.Contains("1 serbest gün", risk.Text);

        Assert.All(llm.Requests, r => Assert.Empty(r.Messages.Skip(1)));   // yapılandırılmamış model: araç döngüsü yok
    }

    [Fact]
    public async Task Draft_does_not_send_anything()
    {
        using var db = await SeedAsync();
        var before = (db.Notifications.Count(), db.WebhookDeliveries.Count(), db.ShipmentMilestones.Count(m => m.Status == MilestoneStatus.Actual), db.AuditLogs.Count());
        var tools = Tools(db);

        var draft = await tools.ExecuteAsync(Staff1, Call("draft_customer_update", new { reference = "BKG-1" }), default);

        Assert.False(draft!.IsError);
        Assert.Contains("BKG-1", draft.Content);
        Assert.Contains("Rotterdam", draft.Content);
        Assert.Contains("taslak", draft.Content, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("İÇ NOT", draft.Content);
        Assert.Equal(before, (db.Notifications.Count(), db.WebhookDeliveries.Count(), db.ShipmentMilestones.Count(m => m.Status == MilestoneStatus.Actual), db.AuditLogs.Count()));

        // Kural tabanlı yol: referansla taslak istenince aynı metin, gönderim yok.
        var llm = new ScriptedLlm(ScriptedLlm.Final("x")) { IsConfigured = false };
        var answer = await Assistant(db, llm).AskAsync(Staff1, "BKG-1 için müşteriye bilgilendirme taslağı yaz");
        Assert.Contains("BKG-1", answer.Text);
        Assert.Contains("Taslak", answer.Text);
        Assert.Equal(before.Item1, db.Notifications.Count());
    }
}
