using System.Security.Cryptography;
using System.Text;

namespace KuryeOps.DemoStore.Services;

/// <summary>KuryeOps webhook imzası: "X-KuryeOps-Signature: sha256=&lt;hex&gt;" = HMAC-SHA256(sır, ham gövde).</summary>
public static class WebhookVerifier
{
    public const string Header = "X-KuryeOps-Signature";
    private const string Prefix = "sha256=";

    public static bool Verify(string secret, string body, string? signatureHeader)
    {
        if (string.IsNullOrEmpty(secret) || string.IsNullOrEmpty(signatureHeader)) return false;
        if (!signatureHeader.StartsWith(Prefix, StringComparison.Ordinal)) return false;

        byte[] given;
        try { given = Convert.FromHexString(signatureHeader.AsSpan(Prefix.Length)); }
        catch (FormatException) { return false; }

        var expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(body));
        // Uzunluk farkında da sabit süreli karşılaştırma false döner.
        return CryptographicOperations.FixedTimeEquals(given, expected);
    }
}
