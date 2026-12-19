using System.Text.RegularExpressions;

namespace KuryeOps.Tests.Site;

/// <summary>
/// 390 px: sipariş tablosu yana kaymaz (satırlar karta döner, durum sütunu kesilmez) ve sitedeki
/// "Oturum aç / Hesabım" düğmesi logo ve menüyle aynı satırda kalır. Görsel kontrol: docs/ekranlar/*-390x844.png.
/// </summary>
public class MobileLayoutTests
{
    /// <summary>Verilen genişlikteki tüm @media bloklarının içeriği (dosyada birden çok olabilir).</summary>
    private static string MediaBlock(string css, int maxWidth)
    {
        var marker = $"@media (max-width: {maxWidth}px)";
        var blocks = new List<string>();
        for (var start = css.IndexOf(marker, StringComparison.Ordinal); start >= 0; start = css.IndexOf(marker, start + 1, StringComparison.Ordinal))
        {
            var depth = 0;
            for (var i = css.IndexOf('{', start); i < css.Length; i++)
            {
                if (css[i] == '{') depth++;
                else if (css[i] == '}' && --depth == 0) { blocks.Add(css[start..(i + 1)]); break; }
            }
        }
        Assert.True(blocks.Count > 0, marker + " yok");
        return string.Join("\n", blocks);
    }

    [Fact]
    public void Orders_table_rows_become_cards_with_labels()
    {
        var view = SiteFiles.Read("Views/Orders/Index.cshtml");
        Assert.Contains("<table class=\"tbl stack\">", view);
        var body = view[view.IndexOf("@foreach (var o in Model.Orders)", StringComparison.Ordinal)..];
        body = body[..body.IndexOf("</tbody>", StringComparison.Ordinal)];
        var cells = Regex.Matches(body, "<td[ >]").Count;
        Assert.True(cells >= 6);
        Assert.Equal(cells, Regex.Matches(body, "<td[^>]*data-label=\"[^\"]+\"").Count);
    }

    [Fact]
    public void Panel_css_stacks_tables_on_narrow_screens()
    {
        var narrow = MediaBlock(SiteFiles.Read("wwwroot/css/panel.css"), 760);
        Assert.Contains(".tbl.stack thead", narrow);
        Assert.Matches(@"\.tbl\.stack td::before\s*\{[^}]*content:\s*attr\(data-label\)", narrow);
        Assert.Matches(@"\.tbl\.stack td\s*\{[^}]*white-space:\s*normal", narrow);
    }

    [Fact]
    public void Site_header_keeps_account_button_on_logo_row()
    {
        var narrow = MediaBlock(SiteFiles.Read("wwwroot/css/transvia.css"), 760);
        // Sıra: logo, giriş/hesap düğmesi, menü; menü listesi alta kendi satırına iner.
        Assert.Matches(@"\.tv \.signin\s*\{[^}]*order:\s*1[^}]*margin-left:\s*auto", narrow);
        Assert.Matches(@"\.tv \.menu-toggle\s*\{[^}]*order:\s*2[^}]*margin-left:\s*0", narrow);
        Assert.Matches(@"\.tv \.site-nav\s*\{[^}]*order:\s*3", narrow);
        Assert.Matches(@"\.tv \.logo img\s*\{[^}]*width:\s*1[0-4]\dpx", narrow);
        Assert.Matches(@"\.tv \.site-head \.wrap\s*\{[^}]*gap:\s*12px", narrow);
    }
}
