using System.Security.Cryptography;

namespace KuryeOps.Web.Services.Orders;

/// <summary>Tahmin edilemez takip token'ı: 32 rastgele bayt, 64 küçük harf hex karakter.</summary>
public static class TrackingTokens
{
    public const int Length = 64;

    public static string New() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    /// <summary>Biçim kontrolü (veritabanına gitmeden bozuk token'ı elemek için).</summary>
    public static bool IsWellFormed(string? token) =>
        token is { Length: Length } && token.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}
