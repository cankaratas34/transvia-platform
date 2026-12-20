using System.Net;
using System.Text.RegularExpressions;
using KuryeOps.Tests.Freight;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Models.Entities;
using KuryeOps.Web.Services.Cargo;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Tests.Screens;

/// <summary>Açılış sitesi (Transvia): içerik site-icerik.md'den, iki dil, ölü bağlantı yok, takip kutusu, paket tablosu, teklif formu.</summary>
public class LandingTests
{
    private static readonly string[] Anchors = ["takip", "teklif", "paketler", "hizmetler", "kurye", "kargo", "deniz", "hava", "demiryolu", "panel", "destek", "hakkimizda", "yasal"];

    [Fact]
    public async Task Anonymous_home_is_the_landing_site_in_turkish()
    {
        var host = await FreightWebHost.StartAsync();
        var (status, html, _) = await host.GetAsync("/", "");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("<html lang=\"tr\"", html);
        Assert.Matches("<h1[^>]*>\\s*Taşıma operasyonunuzu tek platformdan yönetin\\s*</h1>", html);
        Assert.Contains("Gönderinizi takip edin", html);
        Assert.Contains("Yeni: Kargo modülü yayında.", html);
        Assert.Contains("href=\"tel:+905000000000\"", html);
        Assert.Contains("href=\"/Account/Login\"", html);
        Assert.Contains("href=\"/Durum\"", html);
        Assert.Contains("/img/transvia-logo.svg", html);
        Assert.Contains("rel=\"icon\" href=\"/img/transvia-uygulama-ikonu.svg\"", html);
        Assert.Contains("<title>Transvia", html);
        Assert.DoesNotContain("KuryeOps", html);
    }

    [Theory]
    [InlineData("/", "")]
    [InlineData("/Durum", "")]
    [InlineData("/", "en")]
    public async Task Support_email_is_the_corrected_lowercase_address(string path, string lang)
    {
        var host = await FreightWebHost.StartAsync();
        if (lang != "") await host.GetAsync($"/dil/{lang}?r=/", "");
        var (_, html, _) = await host.GetAsync(path, "");
        Assert.Contains("href=\"mailto:destek@transvia.example\"", html);
        Assert.DoesNotContain("OGRENCI-NO", html);
    }

    [Fact]
    public async Task Every_in_page_link_has_a_target_and_no_link_is_empty()
    {
        var host = await FreightWebHost.StartAsync();
        var (_, html, _) = await host.GetAsync("/", "");
        foreach (var a in Anchors) Assert.Contains($"id=\"{a}\"", html);
        foreach (Match m in Regex.Matches(html, "href=\"#([^\"]*)\""))
            Assert.True(m.Groups[1].Value.Length > 0 && html.Contains($"id=\"{m.Groups[1].Value}\""), "ölü bağlantı: #" + m.Groups[1].Value);
        Assert.DoesNotMatch("href=\"\"", html);
        Assert.DoesNotContain("href=\"javascript", html);
        // Kamuya açık sitede API bölümü ve PDF'i yok.
        Assert.DoesNotContain("/docs/api", html);
        Assert.DoesNotContain(".pdf", html);
    }

    [Fact]
    public async Task Language_switch_is_gone_old_endpoint_redirects_locally_and_changes_nothing()
    {
        var host = await FreightWebHost.StartAsync();
        var (status, _, res) = await host.GetAsync("/dil/en?r=/", "");
        Assert.Equal(HttpStatusCode.Redirect, status);
        Assert.Equal("/", res.Headers.Location!.OriginalString);
        Assert.False(res.Headers.TryGetValues("Set-Cookie", out var set) && set.Any(c => c.StartsWith("Transvia.Lang=en")), "dil çerezi yazılmamalı");
        var (_, html, _) = await host.GetAsync("/", "");
        Assert.Contains("<html lang=\"tr\"", html);
        Assert.DoesNotContain("Run your entire transport operation on one platform", html);
        Assert.DoesNotContain("/dil/", html);   // TR/EN düğmesi yok
        // Tarayıcıda eskiden kalmış İngilizce çerez de yok sayılır.
        host.ExtraHeaders["Cookie"] = "Transvia.Lang=en";
        (_, html, _) = await host.GetAsync("/", "");
        Assert.Contains("<html lang=\"tr\"", html);
        host.ExtraHeaders.Remove("Cookie");

        (_, _, res) = await host.GetAsync("/dil/tr?r=https://evil.example/", "");
        Assert.Equal("/", res.Headers.Location!.OriginalString);
        (status, _, _) = await host.GetAsync("/dil/xx?r=/", "");
        Assert.Equal(HttpStatusCode.Redirect, status);
        (_, html, _) = await host.GetAsync("/", "");
        Assert.Contains("<html lang=\"tr\"", html);
    }

    [Fact]
    public async Task Hero_uses_muted_looping_videos_with_posters()
    {
        var host = await FreightWebHost.StartAsync();
        var (_, html, _) = await host.GetAsync("/", "");
        foreach (var clip in new[] { "gemi", "ucak", "tren", "kamyon" })
        {
            var tag = Regex.Match(html, $"<video[^>]*data-src=\"/video/{clip}.mp4\"[^>]*>").Value;
            Assert.False(string.IsNullOrEmpty(tag), clip + " videosu yok");
            Assert.Contains($"poster=\"/video/{clip}.jpg\"", tag);
            foreach (var attr in new[] { "muted", "loop", "playsinline" }) Assert.Contains(attr, tag);
        }
    }

    [Fact]
    public async Task Plan_table_has_no_price_row_has_tips_and_mode_rows_match_plans()
    {
        var host = await FreightWebHost.StartAsync();
        var (_, html, _) = await host.GetAsync("/", "");
        var table = Regex.Match(html, "<table class=\"plans\".*?</table>", RegexOptions.Singleline).Value;
        Assert.NotEmpty(table);
        Assert.DoesNotContain("ücret", table, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("$", table);
        Assert.Equal(14, Regex.Matches(table, "class=\"tip\"").Count);   // 18 satır - 4 grup satırı
        Assert.Contains("Yazılımınızın Transvia'ya güvenli biçimde bağlanmasını", WebUtility.HtmlDecode(table));

        // Mod satırları paket tablosundan (Plans.FeaturesJson): Starter yalnız kurye, Growth + kargo/deniz/hava, Scale hepsi.
        string Row(string name) => Regex.Match(table, $"<tr[^>]*>\\s*<th[^>]*>{Regex.Escape(name)}.*?</tr>", RegexOptions.Singleline).Value;
        string[] Cells(string row) => Regex.Matches(row, "<td[^>]*>(.*?)</td>", RegexOptions.Singleline).Select(m => m.Groups[1].Value.Trim()).ToArray();
        Assert.Equal(["✓", "✓", "✓"], Cells(Row("Şehir içi kurye")));
        Assert.Equal(["–", "✓", "✓"], Cells(Row("Kargo ve dağıtım")));
        Assert.Equal(["–", "✓", "✓"], Cells(Row("Deniz taşımacılığı")));
        Assert.Equal(["–", "–", "✓"], Cells(Row("Demiryolu taşımacılığı")));
        Assert.Equal(["–", "✓", "✓"], Cells(Row("Webhook")));
    }

    [Fact]
    public async Task Tracking_box_finds_cargo_orders_and_shipments_by_number()
    {
        var host = await FreightWebHost.StartAsync();
        var svc = FreightTestDb.Service(host.Db, clock: host.Clock);
        var shipment = await svc.CreateAsync(FreightTestDb.SeaRequest("BKG-TEST-1"), 1);
        var token = (await host.Db.Shipments.SingleAsync(s => s.ShipmentId == shipment.ShipmentId)).TrackingToken;

        var (status, _, res) = await host.GetAsync("/t?no=" + Uri.EscapeDataString(" bkg-test-1 "), "");
        Assert.Equal(HttpStatusCode.Redirect, status);
        Assert.Equal("/t/" + token, res.Headers.Location!.OriginalString);

        host.Db.CargoShipments.Add(new CargoShipment
        {
            MerchantId = 1, TrackingNo = "KG-123456", TrackingToken = "tok-cargo-1", SenderName = "A", RecipientName = "B", RecipientPhone = "1",
            District = "Kadıköy", Neighbourhood = "Caferağa", AddressLine = "x", Status = CargoStatuses.Accepted, CreatedAt = FreightTestDb.Now, UpdatedAt = FreightTestDb.Now
        });
        await host.Db.SaveChangesAsync();
        (_, _, res) = await host.GetAsync("/t?no=KG-123456", "");
        Assert.Equal("/t/tok-cargo-1", res.Headers.Location!.OriginalString);

        string html;
        (status, html, _) = await host.GetAsync("/t?no=YOK-000", "");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Bu numara ile gönderi bulunamadı", html);
        Assert.Contains("value=\"YOK-000\"", html);
    }

    private static Dictionary<string, string> Quote(string email = "ali@ornek.com") => new()
    {
        ["FullName"] = "Ali Veli", ["Company"] = "Örnek Lojistik", ["Email"] = email, ["Phone"] = "+90 555 000 00 00",
        ["Modes"] = "sea", ["MonthlyVolume"] = "500", ["Message"] = "Deniz ve hava için teklif", ["Website"] = ""
    };

    [Fact]
    public async Task Quote_form_saves_and_thanks_and_rejects_bad_input_and_bots()
    {
        var host = await FreightWebHost.StartAsync();
        var (status, _, res) = await host.PostFormAsync("/", "/Teklif", "", null, Quote());
        Assert.Equal(HttpStatusCode.Redirect, status);
        Assert.Equal("/Teklif/Tesekkurler", res.Headers.Location!.OriginalString);
        var saved = await host.Db.QuoteRequests.SingleAsync();
        Assert.Equal(("Ali Veli", "Örnek Lojistik", "sea", "tr", "New"), (saved.FullName, saved.Company, saved.Modes, saved.Language, saved.Status));
        var (_, thanks, _) = await host.GetAsync("/Teklif/Tesekkurler", "");
        Assert.Contains("Teklif talebiniz alındı", thanks);

        string html;
        (status, html, _) = await host.PostFormAsync("/", "/Teklif", "", null, Quote("gecersiz"));
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Geçerli bir e-posta adresi girin.", html);

        var bot = Quote(); bot["Website"] = "http://spam";
        (status, _, _) = await host.PostFormAsync("/", "/Teklif", "", null, bot);
        Assert.Equal(HttpStatusCode.Redirect, status);   // bota başarılı görünür
        Assert.Equal(1, await host.Db.QuoteRequests.CountAsync());

        // CSRF: belirteçsiz gönderim reddedilir.
        (status, _, _) = await host.SendAsync(HttpMethod.Post, "/Teklif", "", null, Quote());
        Assert.Equal(HttpStatusCode.BadRequest, status);
    }

    [Fact]
    public async Task Quote_form_is_rate_limited_per_client()
    {
        var host = await FreightWebHost.StartAsync();
        HttpStatusCode last = 0;
        for (var i = 0; i < 6; i++) (last, _, _) = await host.PostFormAsync("/", "/Teklif", "", null, Quote($"k{i}@ornek.com"));
        Assert.Equal(HttpStatusCode.TooManyRequests, last);
        Assert.Equal(5, await host.Db.QuoteRequests.CountAsync());
    }

    [Fact]
    public async Task Admin_sees_quote_list_others_do_not()
    {
        var host = await FreightWebHost.StartAsync();
        host.Db.QuoteRequests.Add(new QuoteRequest { FullName = "Ayşe", Company = "Deniz A.Ş.", Email = "a@b.c", Language = "tr", Status = "New", CreatedAt = FreightTestDb.Now });
        await host.Db.SaveChangesAsync();
        var (status, html, _) = await host.GetAsync("/Teklifler", Roles.Admin);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("Deniz A.Ş.", html);
        (status, _, _) = await host.GetAsync("/Teklifler", Roles.MerchantStaff, 1);
        Assert.Equal(HttpStatusCode.Forbidden, status);
        (status, _, _) = await host.GetAsync("/Teklifler", "");
        Assert.NotEqual(HttpStatusCode.OK, status);
    }

    [Theory]
    [InlineData("/Deniz")]
    [InlineData("/Hava")]
    [InlineData("/Demiryolu")]
    [InlineData("/Kargo")]
    [InlineData("/Kargo/Kargocu")]
    [InlineData("/Hesap")]
    [InlineData("/Teklifler")]
    [InlineData("/yuk/sea/liman/TRAMB")]
    public async Task Anonymous_users_only_see_the_public_site(string path)
    {
        var host = await FreightWebHost.StartAsync();
        var (status, _, _) = await host.GetAsync(path, "");
        Assert.True(status is HttpStatusCode.Unauthorized or HttpStatusCode.Redirect, $"{path} anonim: {status}");
    }
}
