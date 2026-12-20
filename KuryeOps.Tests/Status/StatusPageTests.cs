using System.Net;
using System.Text.Json;
using KuryeOps.Tests.Freight;
using KuryeOps.Tests.Screens;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Status;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Tests.Status;

/// <summary>/Durum: gerçek örneklerden hesap, ölçüm yoksa "—", otomatik olay aç/kapat, Admin duyurusu, JSON.</summary>
public class StatusPageTests
{
    private static ServiceCheck C(string service, string status, int? ms = 40) => new(service, status, ms);

    private static IReadOnlyList<ServiceCheck> All(string status = HealthLevel.Operational, string? only = null, string onlyStatus = HealthLevel.Outage) =>
        StatusServiceCodes.All.Select(s => C(s, s == only ? onlyStatus : status)).ToList();

    [Fact]
    public async Task Recorder_opens_automatic_incident_on_outage_and_closes_it_when_back()
    {
        using var db = FreightTestDb.Create();
        var clock = new UtcFixedTime(FreightTestDb.Now);
        var recorder = new ServiceStatusRecorder(db, clock);

        await recorder.RecordAsync(All(only: StatusServiceCodes.Realtime));
        var open = await db.ServiceIncidents.SingleAsync();
        Assert.Equal((StatusServiceCodes.Realtime, "Canlı takip hizmetinde kesinti", "Investigating", true, (DateTime?)null),
            (open.Service, open.Title, open.Status, open.IsAutomatic, open.ResolvedUtc));

        clock.Advance(TimeSpan.FromMinutes(1));
        await recorder.RecordAsync(All(only: StatusServiceCodes.Realtime));
        Assert.Equal(1, await db.ServiceIncidents.CountAsync());   // aynı kesinti için ikinci olay yok

        clock.Advance(TimeSpan.FromMinutes(1));
        await recorder.RecordAsync(All());
        var closed = await db.ServiceIncidents.SingleAsync();
        Assert.Equal("Resolved", closed.Status);
        Assert.Equal(clock.GetUtcNow().UtcDateTime, closed.ResolvedUtc);
        Assert.Equal(18, await db.ServiceHealthSamples.CountAsync());
    }

    [Fact]
    public async Task Measurements_taken_while_database_was_down_are_written_later_with_their_own_time()
    {
        using var db = FreightTestDb.Create();
        var clock = new UtcFixedTime(FreightTestDb.Now);
        var recorder = new ServiceStatusRecorder(db, clock);
        var t0 = FreightTestDb.Now;
        var t1 = t0.AddMinutes(1);
        var backlog = new StatusBacklog();
        backlog.Add(t0, All(only: StatusServiceCodes.Panel));
        backlog.Add(t1, All(only: StatusServiceCodes.Panel));
        clock.Advance(TimeSpan.FromMinutes(2));

        await backlog.FlushAsync(recorder);
        await recorder.RecordAsync(All());

        Assert.Equal(0, backlog.Count);
        var incident = await db.ServiceIncidents.SingleAsync();
        Assert.Equal((t0, (DateTime?)clock.GetUtcNow().UtcDateTime, "Resolved"), (incident.StartedUtc, incident.ResolvedUtc, incident.Status));
        Assert.Equal(2, await db.ServiceHealthSamples.CountAsync(x => x.Service == StatusServiceCodes.Panel && x.Status == HealthLevel.Outage));
        Assert.Contains(db.ServiceHealthSamples, x => x.CheckedAtUtc == t0);
    }

    [Fact]
    public void Backlog_keeps_at_most_two_hours()
    {
        var backlog = new StatusBacklog();
        for (var i = 0; i < 500; i++) backlog.Add(FreightTestDb.Now.AddMinutes(i), All());
        Assert.Equal(StatusBacklog.Max, backlog.Count);
    }

    [Fact]
    public async Task Recorder_deletes_samples_older_than_90_days()
    {
        using var db = FreightTestDb.Create();
        var clock = new UtcFixedTime(FreightTestDb.Now);
        db.ServiceHealthSamples.Add(new ServiceHealthSample { Service = "api", Status = HealthLevel.Operational, ResponseMs = 10, CheckedAtUtc = FreightTestDb.Now.AddDays(-91) });
        db.ServiceHealthSamples.Add(new ServiceHealthSample { Service = "api", Status = HealthLevel.Operational, ResponseMs = 10, CheckedAtUtc = FreightTestDb.Now.AddDays(-89) });
        await db.SaveChangesAsync();
        await new ServiceStatusRecorder(db, clock).RecordAsync(All());
        Assert.Equal(7, await db.ServiceHealthSamples.CountAsync());
        Assert.DoesNotContain(db.ServiceHealthSamples, s => s.CheckedAtUtc < FreightTestDb.Now.AddDays(-90));
    }

    [Fact]
    public async Task Page_without_samples_shows_dashes_not_invented_numbers()
    {
        var host = await FreightWebHost.StartAsync();
        var (status, html, _) = await host.GetAsync("/Durum", "");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("<h1>Servis Durumu</h1>", html);
        Assert.Contains("Henüz ölçüm yok.", html);
        Assert.DoesNotContain("Tüm sistemler normal çalışıyor", html);
        Assert.DoesNotContain("%", Between(html, "data-tiles", "</div></div></div>"));
        Assert.Contains("http-equiv=\"refresh\" content=\"60\"", html);
        Assert.DoesNotContain("Tasarım önizlemesi", html);
    }

    [Fact]
    public async Task Overall_is_worst_service_and_page_survives_a_throwing_check()
    {
        var host = await FreightWebHost.StartAsync();
        var checker = new ServiceHealthChecker(
            [.. StatusServiceCodes.All.Where(s => s != StatusServiceCodes.Webhook).Select(s => (IServiceProbe)new FixedProbe(s, HealthLevel.Operational)),
             new ThrowingProbe(StatusServiceCodes.Webhook)],
            Microsoft.Extensions.Options.Options.Create(new StatusOptions()), Microsoft.Extensions.Logging.Abstractions.NullLogger<ServiceHealthChecker>.Instance);
        await host.Services<ServiceStatusRecorder>().RecordAsync(await checker.CheckAllAsync(default));

        var (status, html, _) = await host.GetAsync("/Durum", "");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Bir hizmette kesinti yaşanıyor", html);
        Assert.Contains("Webhook teslimi hizmetinde kesinti", html);   // otomatik güncel olay
        var row = Between(html, "data-service=\"webhook\"", "data-bars");
        Assert.Contains("Kesinti", row);
        Assert.Contains("Çalışıyor", Between(html, "data-service=\"api\"", "data-bars"));
        Assert.Contains("40 ms", Between(html, "data-service=\"api\"", "data-bars"));

        var (_, json, res) = await host.GetAsync("/Durum.json", "");
        Assert.Equal("application/json", res.Content.Headers.ContentType!.MediaType);
        using var doc = JsonDocument.Parse(json);
        Assert.Equal("Outage", doc.RootElement.GetProperty("overall").GetString());
        Assert.Equal(6, doc.RootElement.GetProperty("services").GetArrayLength());
    }

    [Fact]
    public async Task Degraded_banner_and_language_switch_is_gone()
    {
        var host = await FreightWebHost.StartAsync();
        await host.Services<ServiceStatusRecorder>().RecordAsync(All(only: StatusServiceCodes.Api, onlyStatus: HealthLevel.Degraded));
        var (_, html, _) = await host.GetAsync("/Durum", "");
        Assert.Contains("Bazı hizmetlerde performans düşüşü yaşanıyor", html);
        Assert.Contains("Sipariş ve gönderi API'si normalden yavaş çalışıyor.", html);
        Assert.Contains("100,0", Between(html, "data-tiles", "</div></div></div>"));   // 90 gün erişilebilirlik (Degraded erişilebilir sayılır)

        await host.GetAsync("/dil/en?r=/Durum", "");   // dil seçimi kaldırıldı: yok sayılır
        (_, html, _) = await host.GetAsync("/Durum", "");
        Assert.Contains("<html lang=\"tr\"", html);
        Assert.Contains("Bazı hizmetlerde performans düşüşü yaşanıyor", html);
        Assert.DoesNotContain("Some services are experiencing degraded performance", html);
    }

    [Fact]
    public async Task Admin_posts_service_notice_which_shows_as_current_then_past()
    {
        var host = await FreightWebHost.StartAsync();
        var (status, _, _) = await host.PostFormAsync("/Durum/Duyurular", "/Durum/Duyurular", Roles.Admin, null, new()
        {
            ["Service"] = StatusServiceCodes.Api, ["Title"] = "API yanıtlarında yavaşlık", ["Status"] = "Investigating", ["Note"] = "API yanıt süreleri normalden uzun."
        });
        Assert.Equal(HttpStatusCode.Redirect, status);
        var (_, html, _) = await host.GetAsync("/Durum", "");
        Assert.Contains("Güncel olay", html);
        Assert.Contains("API yanıtlarında yavaşlık", html);
        Assert.Contains("İnceleniyor", html);
        Assert.Contains("API yanıt süreleri normalden uzun.", html);

        var id = (await host.Db.ServiceIncidents.SingleAsync()).ServiceIncidentId;
        host.Clock.Advance(TimeSpan.FromMinutes(42));
        (status, _, _) = await host.PostFormAsync("/Durum/Duyurular", $"/Durum/Duyurular/{id}", Roles.Admin, null, new()
        {
            ["Status"] = "Resolved", ["Note"] = "Sorun giderildi."
        });
        Assert.Equal(HttpStatusCode.Redirect, status);
        (_, html, _) = await host.GetAsync("/Durum", "");
        Assert.DoesNotContain("Güncel olay", html);
        Assert.Contains("Geçmiş olaylar (son 30 gün)", html);
        Assert.Contains("Çözüldü · 42 dk", Between(html, "data-history", "</section>"));
    }

    [Theory]
    [InlineData(Roles.Dispatcher)]
    [InlineData(Roles.MerchantStaff)]
    [InlineData("")]
    public async Task Only_admin_manages_service_notices(string role)
    {
        var host = await FreightWebHost.StartAsync();
        var (status, _, _) = await host.GetAsync("/Durum/Duyurular", role, role == Roles.MerchantStaff ? 1 : null);
        Assert.NotEqual(HttpStatusCode.OK, status);
        (status, _, _) = await host.GetAsync("/Durum", role, role == Roles.MerchantStaff ? 1 : null);
        Assert.Equal(HttpStatusCode.OK, status);
    }

    private static string Between(string s, string start, string end)
    {
        var a = s.IndexOf(start, StringComparison.Ordinal);
        Assert.True(a >= 0, "bulunamadı: " + start);
        var b = s.IndexOf(end, a + start.Length, StringComparison.Ordinal);
        return b < 0 ? s[a..] : s[a..b];
    }

    private sealed class FixedProbe(string service, string status) : IServiceProbe
    {
        public string Service => service;
        public Task<ProbeResult> RunAsync(CancellationToken ct) => Task.FromResult(new ProbeResult(status, 40));
    }

    private sealed class ThrowingProbe(string service) : IServiceProbe
    {
        public string Service => service;
        public Task<ProbeResult> RunAsync(CancellationToken ct) => throw new InvalidOperationException("bozuk");
    }
}
