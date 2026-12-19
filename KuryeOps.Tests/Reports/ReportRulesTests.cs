using System.Net;
using KuryeOps.Tests.Freight;
using KuryeOps.Tests.Reschedule;
using KuryeOps.Tests.Screens;
using KuryeOps.Web.Services.Reports;

namespace KuryeOps.Tests.Reports;

/// <summary>B5: rapor tarih kuralları (İstanbul günü, gelecek yok, en fazla 366 gün, en eski 2 yıl) ve firma kapsamı.</summary>
public class ReportRulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 18);

    [Fact]
    public void Empty_input_defaults_to_last_7_days_without_error()
    {
        var r = ReportRules.Parse(null, null, Today);
        Assert.Null(r.Error);
        Assert.Equal((new DateOnly(2026, 12, 12), Today), (r.Range.From, r.Range.To));
    }

    [Fact]
    public void Today_is_accepted()
    {
        var r = ReportRules.Parse("2026-12-18", "2026-12-18", Today);
        Assert.Null(r.Error);
        Assert.Equal(1, r.Range.Days);
    }

    [Theory]
    [InlineData("2026-12-10", "2026-12-19")]
    [InlineData("2026-12-19", "2026-12-19")]
    public void Future_date_is_rejected_and_default_used(string from, string to)
    {
        var r = ReportRules.Parse(from, to, Today);
        Assert.Equal("Gelecek tarih seçilemez.", r.Error);
        Assert.Equal((new DateOnly(2026, 12, 12), Today), (r.Range.From, r.Range.To));
    }

    [Fact]
    public void Reversed_range_is_rejected()
    {
        var r = ReportRules.Parse("2026-12-15", "2026-12-10", Today);
        Assert.Equal("Başlangıç tarihi bitiş tarihinden sonra olamaz.", r.Error);
    }

    [Fact]
    public void Over_366_days_is_rejected_but_366_is_fine()
    {
        Assert.Null(ReportRules.Parse("2025-12-18", "2026-12-18", Today).Error);
        Assert.Equal("En fazla 366 günlük aralık seçilebilir.", ReportRules.Parse("2025-12-17", "2026-12-18", Today).Error);
    }

    [Fact]
    public void Older_than_two_years_is_rejected()
    {
        Assert.Equal("En fazla 2 yıl öncesine kadar rapor alınabilir.", ReportRules.Parse("2024-12-17", "2024-12-20", Today).Error);
        Assert.Null(ReportRules.Parse("2024-12-18", "2024-12-20", Today).Error);
    }

    [Theory]
    [InlineData("abc", "2026-12-18")]
    [InlineData("2026-13-01", null)]
    [InlineData("18.12.2026", null)]
    public void Garbage_format_falls_back_to_last_7_days(string from, string? to)
    {
        var r = ReportRules.Parse(from, to, Today);
        Assert.Equal("Tarih biçimi geçersiz.", r.Error);
        Assert.Equal((new DateOnly(2026, 12, 12), Today), (r.Range.From, r.Range.To));
    }

    [Fact]
    public void Istanbul_midnight_boundary()
    {
        // İstanbul UTC+3: 20:59 UTC hâlâ 18 Aralık, 21:01 UTC 19 Aralık.
        Assert.Equal(new DateOnly(2026, 12, 18), ReportRules.TodayIstanbul(new UtcFixedTime(new DateTime(2026, 12, 18, 20, 59, 0, DateTimeKind.Utc))));
        Assert.Equal(new DateOnly(2026, 12, 19), ReportRules.TodayIstanbul(new UtcFixedTime(new DateTime(2026, 12, 18, 21, 1, 0, DateTimeKind.Utc))));
    }

    private static async Task<FreightWebHost> HostWithOrdersAsync()
    {
        var host = await FreightWebHost.StartAsync();
        ReschedulePagesTests.SeedOrder(host.Db);
        ReschedulePagesTests.SeedOrder(host.Db, "OnTheWay", "KO-69993", new string('e', 64), merchantId: 2);
        foreach (var o in host.Db.Orders) o.CreatedAt = FreightTestDb.Now.AddHours(-1);
        await host.Db.SaveChangesAsync();
        return host;
    }

    [Fact]
    public async Task Merchant_staff_sees_only_own_company_even_with_query()
    {
        var host = await HostWithOrdersAsync();
        var (status, html, _) = await host.GetAsync("/Raporlar?merchantId=2", "MerchantStaff", merchant: 1);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains(ReschedulePagesTests.No, html);
        Assert.DoesNotContain("KO-69993", html);
        Assert.Contains("<a href=\"/Raporlar\" aria-current=\"page\">Raporlar</a>", html);

        (status, html, _) = await host.GetAsync("/Raporlar", "Admin");
        Assert.Contains("KO-69993", html);
    }

    [Fact]
    public async Task Csv_uses_same_rules_and_scope()
    {
        var host = await HostWithOrdersAsync();
        var (status, _, _) = await host.GetAsync("/Raporlar/csv/kayit-kurye?from=2026-12-01&to=2026-12-31", "Admin");
        Assert.Equal(HttpStatusCode.BadRequest, status);
        string csv;
        (status, csv, _) = await host.GetAsync("/Raporlar/csv/kayit-kurye?merchantId=2", "MerchantStaff", merchant: 1);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains(ReschedulePagesTests.No, csv);
        Assert.DoesNotContain("KO-69993", csv);
    }

    [Fact]
    public async Task Page_shows_error_max_today_and_empty_state()
    {
        var host = await FreightWebHost.StartAsync();
        var (_, html, _) = await host.GetAsync("/Raporlar?from=2026-12-01&to=2026-12-31", "Admin");
        Assert.Contains("Gelecek tarih seçilemez.", html);
        Assert.Contains("max=\"2026-12-10\"", html);
        Assert.Contains("min=\"2024-12-10\"", html);
        Assert.Contains("Bu aralıkta kayıt yok. Aralığı genişletmeyi deneyin.", html);
    }

    [Fact]
    public async Task Starter_company_gets_upgrade_message_instead_of_reports()
    {
        var host = await FreightWebHost.StartAsync("starter");
        var (status, html, _) = await host.GetAsync("/Raporlar", "MerchantStaff", merchant: 1);
        Assert.Equal(HttpStatusCode.Forbidden, status);
        Assert.Contains("Raporlar Growth paketinden itibaren kullanılabilir.", html);
    }
}
