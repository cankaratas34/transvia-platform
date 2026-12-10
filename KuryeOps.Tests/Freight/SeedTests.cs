using System.Text.RegularExpressions;
using KuryeOps.Web.Services.Freight;

namespace KuryeOps.Tests.Freight;

/// <summary>Kilometre taşı şablonları: C# kataloğu (testler, servisler) ile SQL tohumu aynı olmalı.</summary>
public class SeedTests
{
    [Theory]
    [InlineData("sea", 11)]
    [InlineData("air", 8)]
    [InlineData("rail", 8)]
    public void TemplatesExistForEveryMode(string mode, int expected)
    {
        var catalog = MilestoneCatalog.For(mode);
        Assert.Equal(expected, catalog.Count);
        Assert.Equal(Enumerable.Range(1, expected), catalog.Select(t => t.Seq));

        var sql = SqlTemplates().Where(r => r.Mode == mode).OrderBy(r => r.Seq).ToList();
        Assert.Equal(expected, sql.Count);
        Assert.Equal(Enumerable.Range(1, expected), sql.Select(r => r.Seq));
        Assert.Equal(catalog.Select(t => t.Code), sql.Select(r => r.Code));
    }

    [Fact]
    public void Air_codes_follow_cargo_imp_order()
    {
        Assert.Equal(["FWB", "RCS", "MAN", "DEP", "ARR", "RCF", "NFD", "DLV"], MilestoneCatalog.For("air").Select(t => t.Code));
    }

    [Fact]
    public void Auto_milestones_match_prototype()
    {
        string[] Auto(string m) => MilestoneCatalog.For(m).Where(t => t.Source == MilestoneTemplateSource.Auto).Select(t => t.Code).ToArray();
        Assert.Equal(["PC1", "PC2", "ARR"], Auto("sea"));
        Assert.Equal(["ARR"], Auto("air"));
        Assert.Equal(["BRD", "ARR"], Auto("rail"));
    }

    private static IEnumerable<(string Mode, int Seq, string Code)> SqlTemplates()
    {
        var path = Path.Combine(RepoRoot(), "scripts_v5_freight.sql");
        var text = File.ReadAllText(path);
        // Satır biçimi: ('sea', 1, 'BKG', N'...', ...)
        foreach (Match m in Regex.Matches(text, @"\(\s*'(sea|air|rail)'\s*,\s*(\d+)\s*,\s*'([A-Z0-9]+)'\s*,\s*N'"))
            yield return (m.Groups[1].Value, int.Parse(m.Groups[2].Value), m.Groups[3].Value);
    }

    internal static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "KuryeOps.slnx")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Depo kökü bulunamadı.");
    }
}
