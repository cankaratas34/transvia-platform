using System.Text.Json;
using System.Text.Json.Nodes;

namespace KuryeOps.Web.Services.Demo;

/// <summary>Başka bir projenin user-secrets dosyasına (secrets.json) anahtar yazar; diğer anahtarlar korunur.</summary>
public static class UserSecretsFile
{
    /// <summary>%APPDATA%\Microsoft\UserSecrets\&lt;id&gt;\secrets.json (Windows); diğer sistemlerde ~/.microsoft/usersecrets.</summary>
    public static string PathFor(string userSecretsId) => OperatingSystem.IsWindows()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft", "UserSecrets", userSecretsId, "secrets.json")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".microsoft", "usersecrets", userSecretsId, "secrets.json");

    public static void Merge(string path, IReadOnlyDictionary<string, string> values)
    {
        var root = File.Exists(path) && JsonNode.Parse(File.ReadAllText(path)) is JsonObject existing ? existing : new JsonObject();
        foreach (var (key, value) in values) root[key] = value;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }
}
