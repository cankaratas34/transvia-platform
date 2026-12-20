using System.Text.RegularExpressions;
using KuryeOps.Tests.Screens;
using KuryeOps.Tests.Site;

namespace KuryeOps.Tests.Status;

/// <summary>A12: Durum sayfasında örnek yokken açıklayıcı boş durum; dar ekranda giriş düğmesi tek satır.</summary>
public class StatusEmptyTests
{
    [Theory]
    [InlineData("tr", "Veri toplanıyor. İlk ölçümler birkaç dakika içinde burada görünür.")]
    [InlineData("en", "Veri toplanıyor. İlk ölçümler birkaç dakika içinde burada görünür.")]   // "en" istense de Türkçe
    public async Task Status_chart_without_samples_shows_collecting_message(string lang, string text)
    {
        var host = await FreightWebHost.StartAsync();
        await host.GetAsync($"/dil/{lang}?r=/", "");
        var (_, html, _) = await host.GetAsync("/Durum", "");
        var chart = Regex.Match(html, "<div class=\"card chart\">.*?</div>\\s*</div>\\s*</section>", RegexOptions.Singleline).Value;
        Assert.Contains("class=\"chart-empty\"", chart);
        Assert.Contains(text, chart);
        Assert.DoesNotContain("<p class=\"muted\">—</p>", chart);
    }

    [Fact]
    public void Signin_button_does_not_wrap_on_phones()
    {
        var css = SiteFiles.Read("wwwroot/css/transvia.css").Replace(" ", "");
        Assert.Matches("\\.tv\\.signin\\{[^}]*white-space:nowrap", css);
    }
}
