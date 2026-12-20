using System.Text.Json;
using KuryeOps.Tests.Screens;
using KuryeOps.Web.Services.Site;

namespace KuryeOps.Tests.Site;

/// <summary>A2/A3/A4/A11 ve "Metin kuralları": yasaklı kalıplar yok, çalışma saatleri, Hakkımızda, örnek değişken adı.</summary>
public class CopyRulesTests
{
    public static readonly string[] Banned =
    [
        "uçtan uca", "kesintisiz", "sorunsuz", "yenilikçi", "çözüm ortağı", "dijital dönüşüm", "güçlü altyapı", "lider", "en iyi",
        "eşsiz", "tek tıkla", "bir sonraki seviye", "geleceği şekillendir",
        "end-to-end", "end to end", "seamless", "cutting-edge", "game-changing", "empower", "leverage", "unlock", "—"
    ];

    /// <summary>JSON içindeki tüm dizge değerleri (anahtarlar hariç).</summary>
    public static IEnumerable<string> Strings(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.String => [e.GetString()!],
        JsonValueKind.Array => e.EnumerateArray().SelectMany(Strings),
        JsonValueKind.Object => e.EnumerateObject().SelectMany(p => Strings(p.Value)),
        _ => []
    };

    public static IEnumerable<string> ResourceFiles() =>
        Directory.GetFiles(Path.Combine(SiteFiles.Root, "Resources", "Site"), "*.json");

    [Fact]
    public void Site_texts_have_no_banned_phrases()
    {
        var problems = new List<string>();
        foreach (var file in ResourceFiles())
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            foreach (var s in Strings(doc.RootElement))
            foreach (var b in Banned)
                // "lider" gibi kısa kalıplar kelime olarak aranır ("liderlik" de yasak sayılır).
                if (s.Contains(b, StringComparison.OrdinalIgnoreCase)) problems.Add($"{Path.GetFileName(file)}: \"{b}\" → {s}");
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    [Fact]
    public void About_keeps_integration_sentence_without_banned_parts()
    {
        var texts = new SiteText();
        var tr = texts.For("tr").Abp;
        Assert.Contains("sistemlerini entegre etmesini sağlar", tr);
        Assert.DoesNotContain("API ile", tr);
        Assert.DoesNotContain("uçtan uca", tr);
        var en = SiteText.Load("en").Abp;   // dil seçimi kapalı; EN kaynak dosyası korunuyor
        Assert.Contains("integrate their systems", en);
        Assert.DoesNotContain("end-to-end", en, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("end to end", en, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("via API", en, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("through the API", en, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Working_hours_card_is_for_quotes_9_to_18()
    {
        var texts = new SiteText();
        var tr = texts.For("tr").Ct.Single(c => c.H.Length == 0 && c.V.Contains("18"));
        Assert.Equal("Teklif ve kurumsal görüşmeler", tr.T);
        Assert.Equal("09.00 – 18.00", tr.V);
        var en = SiteText.Load("en").Ct.Single(c => c.H.Length == 0 && c.V.Contains("18"));
        Assert.Equal("Quotes and corporate meetings", en.T);
        Assert.Equal("09:00 – 18:00", en.V);
        Assert.DoesNotContain(texts.For("tr").Ct, c => c.V.Contains("haftanın her günü"));
    }

    [Fact]
    public void Support_247_lines_are_kept()
    {
        var texts = new SiteText();
        Assert.Contains(texts.For("tr").Rows, r => r.C.Contains("7/24 destek"));
        Assert.Contains("7/24", texts.For("tr").Status.HelpText);
        Assert.Contains(SiteText.Load("en").Rows, r => r.C.Contains("24/7 support"));
    }

    [Fact]
    public async Task Docs_use_transvia_env_var()
    {
        var host = await FreightWebHost.StartAsync();
        var (_, html, _) = await host.GetAsync("/docs/api", "");
        Assert.Contains("TRANSVIA_API_KEY", html);
        Assert.DoesNotContain("KURYEOPS_API_KEY", html);
        Assert.Contains("X-Api-Key", html);
        var repo = Directory.GetParent(SiteFiles.Root)!.FullName;
        var leftovers = Directory.GetFiles(repo, "*.*", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}.git{Path.DirectorySeparatorChar}") && !f.Contains(".superpowers")
                        && (f.EndsWith(".cs") || f.EndsWith(".cshtml") || f.EndsWith(".ps1") || f.EndsWith(".js") || f.EndsWith(".json"))
                        && !f.EndsWith("CopyRulesTests.cs"))
            .Where(f => File.ReadAllText(f).Contains("KURYEOPS_API_KEY")).ToList();
        Assert.True(leftovers.Count == 0, string.Join("\n", leftovers));
    }
}
