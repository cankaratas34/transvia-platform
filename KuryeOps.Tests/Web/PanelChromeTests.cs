using System.Net;
using System.Text.RegularExpressions;
using KuryeOps.Tests.Screens;
using KuryeOps.Tests.Site;

namespace KuryeOps.Tests.Screens;

/// <summary>B1-B3: panel logosu, Kargo başlığının üst çubuğun altında kalmaması, mod ekranlarından ana panele dönüş.</summary>
public class PanelChromeTests
{
    [Fact]
    public async Task Layout_shows_logo_image_instead_of_empty_square()
    {
        var host = await FreightWebHost.StartAsync();
        var (status, html, _) = await host.GetAsync("/Kargo", "Admin");
        Assert.Equal(HttpStatusCode.OK, status);
        var brand = Regex.Match(html, "<a class=\"brand\"[^>]*>.*?</a>", RegexOptions.Singleline).Value;
        Assert.Contains("<img", brand);
        Assert.Contains("/img/transvia-logo-isaret-beyaz.svg", brand);
        Assert.DoesNotContain("<i aria-hidden=\"true\"></i>", brand);
        Assert.True(File.Exists(Path.Combine(SiteFiles.Root, "wwwroot", "img", "transvia-logo-isaret-beyaz.svg")));
    }

    [Theory]
    [InlineData("Views/Shared/_Layout.cshtml")]
    [InlineData("Views/Shared/_CourierLayout.cshtml")]
    [InlineData("Views/Cargo/_CargoCourierLayout.cshtml")]
    public void Every_panel_layout_uses_the_logo(string view)
    {
        var html = SiteFiles.Read(view);
        Assert.Contains("transvia-logo-isaret-beyaz.svg", html);
        Assert.DoesNotContain("<i aria-hidden=\"true\"></i>Transvia", html);
    }

    [Theory]
    [InlineData("/Deniz")]
    [InlineData("/Hava")]
    [InlineData("/Demiryolu")]
    public async Task Mode_shell_has_logo_and_labelled_back_button(string path)
    {
        var host = await FreightWebHost.StartAsync();
        var (status, html, _) = await host.GetAsync(path, "Admin");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Matches("<a class=\"m-back\" href=\"/Hesap\">\\s*<span aria-hidden=\"true\">←</span>\\s*<span class=\"m-back-t\">Ana panele dön</span>\\s*</a>", html);
        var brand = Regex.Match(html, "<a class=\"mode-brand\"[^>]*>.*?</a>", RegexOptions.Singleline).Value;
        Assert.Contains("transvia-logo-isaret-beyaz.svg", brand);
        Assert.Contains("href=\"/Hesap\"", brand);
    }

    [Fact]
    public void Cargo_header_is_pushed_below_fixed_topbar()
    {
        var css = SiteFiles.Read("wwwroot/css/cargo.css").Replace(" ", "");
        var kg = Regex.Match(css, "\\n\\.kg\\{[^}]*\\}").Value;
        Assert.Contains("padding:calc(var(--top)+var(--sp-4))", kg);
        // Dar ekranda üst çubuk akışa katılır; Kargo sayfası da .page gibi ek boşluğu bırakmalı.
        Assert.Contains("body:has(main>.kg).topbar", SiteFiles.Read("wwwroot/css/site.css").Replace(" ", ""));
    }
}
