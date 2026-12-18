using System.Security.Cryptography;

namespace KuryeOps.Web.Services.Demo.Seed;

/// <summary>
/// Seed kullanıcılarının şifresi: önce <c>Seed:DemoPassword</c> (user-secrets). Ayar yoksa 20 karakterlik rastgele şifre üretilir
/// ve yalnızca gitignore'lu <c>seed-passwords.local.txt</c> dosyasına yazılır; ikinci çalıştırma aynı dosyadan okur.
/// Şifre konsola ya da loga yazılmaz.
/// </summary>
public static class SeedPassword
{
    public const string FileName = "seed-passwords.local.txt";
    private const string Key = "Seed:DemoPassword=";

    /// <summary>Depo kökündeki dosya (içerik kökü KuryeOps.Web); .gitignore'da.</summary>
    public static string PathFor(string contentRoot) => Path.GetFullPath(Path.Combine(contentRoot, "..", FileName));

    public static string Resolve(string? configured, string filePath)
    {
        if (!string.IsNullOrWhiteSpace(configured)) return configured;
        if (File.Exists(filePath))
        {
            var line = File.ReadAllLines(filePath).FirstOrDefault(l => l.StartsWith(Key, StringComparison.Ordinal));
            if (line is { Length: > 0 } && line.Length > Key.Length) return line[Key.Length..];
        }
        var password = Generate();
        File.WriteAllLines(filePath,
        [
            "# Transvia demo seed kullanıcılarının şifresi. Bu dosya gitignore'dadır; paylaşmayın.",
            "# Kalıcı şifre için: dotnet user-secrets set \"Seed:DemoPassword\" \"<şifre>\" --project KuryeOps.Web",
            Key + password
        ]);
        return password;
    }

    /// <summary>Identity kuralları: rakam, büyük, küçük, özel karakter; uzunluk 20.</summary>
    public static string Generate()
    {
        const string upper = "ABCDEFGHJKLMNPQRSTUVWXYZ", lower = "abcdefghijkmnpqrstuvwxyz", digits = "23456789", special = "!@#$%*-_+=";
        const string all = upper + lower + digits + special;
        var chars = new char[20];
        chars[0] = upper[RandomNumberGenerator.GetInt32(upper.Length)];
        chars[1] = lower[RandomNumberGenerator.GetInt32(lower.Length)];
        chars[2] = digits[RandomNumberGenerator.GetInt32(digits.Length)];
        chars[3] = special[RandomNumberGenerator.GetInt32(special.Length)];
        for (var i = 4; i < chars.Length; i++) chars[i] = all[RandomNumberGenerator.GetInt32(all.Length)];
        RandomNumberGenerator.Shuffle(chars.AsSpan());
        return new string(chars);
    }
}
