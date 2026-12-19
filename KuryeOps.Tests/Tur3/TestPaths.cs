namespace KuryeOps.Tests.Tur3;

public static class TestPaths
{
    /// <summary>KuryeOps.slnx'in bulunduğu klasör.</summary>
    public static string RepoRoot
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "KuryeOps.slnx"))) dir = dir.Parent;
            return dir?.FullName ?? throw new InvalidOperationException("Depo kökü bulunamadı.");
        }
    }
}
