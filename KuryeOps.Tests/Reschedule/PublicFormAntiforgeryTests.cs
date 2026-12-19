using System.Net;
using System.Text.RegularExpressions;
using KuryeOps.Tests.Screens;
using KuryeOps.Web.Constants;

namespace KuryeOps.Tests.Reschedule;

/// <summary>
/// Madde 22'nin nedeni: takip sayfasındaki puan formu "400 İstek tamamlanamadı" veriyordu. Antiforgery belirteci sayfayı açan
/// kullanıcıya bağlıdır; sayfa açıkken aynı tarayıcıda başka sekmede giriş ya da çıkış yapılınca gönderim 400 döner. Puan formu
/// kaldırıldı; aynı nedenle bozulan yeniden planlama formları artık 400 yerine formu "yeniden gönderin" iletisiyle açar.
/// </summary>
public class PublicFormAntiforgeryTests
{
    private static string TokenOf(string html) =>
        Regex.Match(html, "name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"").Groups[1].Value;

    [Fact]
    public async Task Login_In_Another_Tab_Gives_A_Clear_Message_Instead_Of_400()
    {
        var host = await FreightWebHost.StartAsync();
        ReschedulePagesTests.SeedOrder(host.Db);

        // Sayfa girişsiz açılır, sonra aynı tarayıcıda panele giriş yapılır (istek artık oturumlu kullanıcıyla gelir).
        var (_, page, _) = await host.GetAsync("/yeniden-planla", "");
        host.User = "panel-kullanicisi";
        var (status, _, res) = await host.SendAsync(HttpMethod.Post, "/yeniden-planla/ara", Roles.Admin, null,
            new Dictionary<string, string> { ["no"] = ReschedulePagesTests.No, ["__RequestVerificationToken"] = TokenOf(page) });

        Assert.Equal(HttpStatusCode.Redirect, status);
        Assert.Equal("/yeniden-planla?form=yenile", res.Headers.Location!.OriginalString);
        var (_, again, _) = await host.GetAsync("/yeniden-planla?form=yenile", "");
        Assert.Contains("Sayfa açıkken oturum değişti ya da formun süresi doldu. Takip numarasını yeniden girip gönderin.", again);
        Assert.DoesNotContain("İstek tamamlanamadı", again);
    }

    [Fact]
    public async Task Missing_Token_Is_Still_Refused()
    {
        var host = await FreightWebHost.StartAsync();
        ReschedulePagesTests.SeedOrder(host.Db);
        var (status, _, res) = await host.SendAsync(HttpMethod.Post, "/yeniden-planla/dogrula", "", null,
            new Dictionary<string, string> { ["no"] = ReschedulePagesTests.No, ["last4"] = "4321" });
        Assert.Equal(HttpStatusCode.Redirect, status);
        Assert.Equal("/yeniden-planla?form=yenile", res.Headers.Location!.OriginalString);
        Assert.DoesNotContain(res.Headers.TryGetValues("Set-Cookie", out var c) ? c : [], v => v.StartsWith("Transvia.Reschedule="));
    }

    [Fact]
    public async Task Same_User_Flow_Still_Works()
    {
        var host = await FreightWebHost.StartAsync();
        ReschedulePagesTests.SeedOrder(host.Db);
        var (status, html, _) = await host.PostFormAsync("/yeniden-planla", "/yeniden-planla/ara", "", null,
            new Dictionary<string, string> { ["no"] = ReschedulePagesTests.No });
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("name=\"last4\"", html);
    }
}
