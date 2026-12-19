using KuryeOps.Web.Infrastructure;

namespace KuryeOps.Tests;

public class DeploySecretsTests
{
    [Fact]
    public void Write_merges_keys_and_keeps_other_lines()
    {
        var dir = Path.Combine(Path.GetTempPath(), "deploysecrets-" + Guid.NewGuid().ToString("N"));
        var file = Path.Combine(dir, "x.local.txt");
        try
        {
            string[] rest = ["--dagitim", "--cikti", file];
            DeploySecrets.Write(dir, rest, new Dictionary<string, string> { ["MODA:A"] = "1", ["SICAKSEPET:B"] = "2" });
            DeploySecrets.Write(dir, rest, new Dictionary<string, string> { ["MODA:A"] = "3" });
            var lines = File.ReadAllLines(file);
            Assert.Contains("MODA:A=3", lines);
            Assert.DoesNotContain("MODA:A=1", lines);
            Assert.Contains("SICAKSEPET:B=2", lines);
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    [Fact]
    public void Option_reads_the_value_after_the_flag()
    {
        Assert.Equal("http://x", DeploySecrets.Option(["--webhook-url", "http://x"], "--webhook-url"));
        Assert.Null(DeploySecrets.Option(["--webhook-url"], "--webhook-url"));
    }

    [Fact]
    public void Local_secrets_files_are_gitignored()
    {
        var root = Directory.GetParent(Directory.GetCurrentDirectory())!;
        while (root is not null && !File.Exists(Path.Combine(root.FullName, ".gitignore"))) root = root.Parent;
        var ignore = File.ReadAllText(Path.Combine(root!.FullName, ".gitignore"));
        Assert.Contains("deploy/azure-secrets.local.txt", ignore);
        Assert.Contains("deploy/sql/all.sql", ignore);
        Assert.Contains(".env.local", ignore);
    }
}
