namespace KuryeOps.Web.Infrastructure;

/// <summary>
/// Dağıtım değerlerinin yazıldığı yerel dosya: deploy/azure-secrets.local.txt (gitignore'da). Satır biçimi
/// <c>BÖLÜM:ANAHTAR=değer</c>; aynı bölüm+anahtar yeniden yazılır, diğer satırlar korunur. Değerler ekrana yazılmaz.
/// </summary>
public static class DeploySecrets
{
    public const string DefaultRelativePath = "deploy/azure-secrets.local.txt";

    public static bool Wants(string[] rest) => rest.Contains("--dagitim");

    public static string? Option(string[] rest, string name)
    {
        var i = Array.IndexOf(rest, name);
        return i >= 0 && i + 1 < rest.Length ? rest[i + 1] : null;
    }

    public static string TransviaUrl(IConfiguration config, string[] rest) =>
        (Option(rest, "--transvia-url") ?? Services.PublicUrl.Base(config, null) ?? "http://localhost:5005").TrimEnd('/') + "/";

    public static string Write(string contentRoot, string[] rest, IReadOnlyDictionary<string, string> values)
    {
        var path = Path.GetFullPath(Option(rest, "--cikti") ?? Path.Combine(contentRoot, "..", DefaultRelativePath));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : new List<string>
        {
            "# Transvia dağıtım değerleri. Yerel dosya, gitignore'da; paylaşmayın, repoya koymayın.",
            "# Satır biçimi: BÖLÜM:ANAHTAR=değer. Container Apps'te anahtar ortam değişkeni ya da sır olur."
        };
        foreach (var (key, value) in values)
        {
            var i = lines.FindIndex(l => l.StartsWith(key + "=", StringComparison.Ordinal));
            if (i >= 0) lines[i] = key + "=" + value; else lines.Add(key + "=" + value);
        }
        File.WriteAllLines(path, lines);
        return path;
    }
}
