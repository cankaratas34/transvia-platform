namespace KuryeOps.Tests.Site;

/// <summary>Depodaki web dosyalarına (wwwroot, Resources) testten erişim.</summary>
internal static class SiteFiles
{
    public static string Root
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "KuryeOps.Web"))) dir = dir.Parent;
            return Path.Combine(dir!.FullName, "KuryeOps.Web");
        }
    }

    public static string Read(string relative) => File.ReadAllText(Path.Combine(Root, relative));
}
