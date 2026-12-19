using KuryeOps.Tests.Site;

namespace KuryeOps.Tests;

/// <summary>
/// Docker'daki veritabanı kurulumu (docker/db-init.sh) depodaki tüm ek şema betiklerini çalıştırmalı: scaffold edilmiş model
/// v7/v8 sütunlarını sorgular, eksik betikle kurulan veritabanında uygulama açılmaz.
/// </summary>
public class DockerInitTests
{
    private static string RepoRoot => Directory.GetParent(SiteFiles.Root)!.FullName;

    private static List<string> InitLoop()
    {
        var sh = File.ReadAllText(Path.Combine(RepoRoot, "docker", "db-init.sh"));
        var line = sh.Split('\n').Single(l => l.TrimStart().StartsWith("for f in ", StringComparison.Ordinal));
        return line.Trim()["for f in ".Length..].Split(';')[0].Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
    }

    [Fact]
    public void Db_init_runs_every_schema_script_in_repo()
    {
        var loop = InitLoop();
        var scripts = Directory.GetFiles(RepoRoot, "scripts_v*.sql").Select(Path.GetFileName).ToList();
        Assert.NotEmpty(scripts);
        Assert.All(scripts, s => Assert.Contains(s, loop));
        Assert.All(loop, s => Assert.True(File.Exists(Path.Combine(RepoRoot, s)), s + " depoda yok"));
    }

    [Fact]
    public void Db_init_runs_scripts_in_version_order()
    {
        var versions = InitLoop().Select(s => int.Parse(s["scripts_v".Length..].Split('_')[0])).ToList();
        Assert.Equal(versions.OrderBy(v => v), versions);
    }
}
