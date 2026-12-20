using KuryeOps.Web.Services.Site;

namespace KuryeOps.Tests.Tur3;

/// <summary>Panel metinleri: TR ve EN aynı anahtarlara sahip, boş metin yok, yasaklı ifade yok.</summary>
public class PanelTextTests
{
    private static readonly string[] Banned =
    [
        "uçtan uca", "kesintisiz", "sorunsuz", "yenilikçi", "çözüm ortağı", "dijital dönüşüm", "güçlü altyapı", "lider", "en iyi", "eşsiz", "tek tıkla",
        "end-to-end", "seamless", "innovative", "cutting-edge", "best-in-class", "one-click", "world-class"
    ];

    [Fact]
    public void Tr_And_En_Have_Same_Keys()
    {
        var tr = PanelText.Load("tr");
        var en = PanelText.Load("en");
        Assert.Empty(tr.Keys.Except(en.Keys));
        Assert.Empty(en.Keys.Except(tr.Keys));
        Assert.All(tr.Values.Concat(en.Values), v => Assert.False(string.IsNullOrWhiteSpace(v)));
    }

    [Fact]
    public void Texts_Follow_Copy_Rules()
    {
        foreach (var v in PanelText.Load("tr").Values.Concat(PanelText.Load("en").Values))
        {
            Assert.DoesNotContain("!", v);
            Assert.DoesNotContain("—", v);
            foreach (var b in Banned) Assert.DoesNotContain(b, v, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Missing_Key_Returns_Key_And_Format_Uses_Culture()
    {
        var t = new PanelText();
        Assert.Equal("yok.boyle.bir.anahtar", t.For("tr")["yok.boyle.bir.anahtar"]);
        Assert.Equal("Telefon", t.For("tr")["order.phone"]);
        // Dil seçimi kapalı: "en" istense de Türkçe döner; EN kaynak dosyası korunur ve doğrudan okunabilir.
        Assert.Equal("Telefon", t.For("en")["order.phone"]);
        Assert.Equal("tr", t.For("en").Lang);
        Assert.Equal("Phone", PanelText.Load("en")["order.phone"]);
    }
}
