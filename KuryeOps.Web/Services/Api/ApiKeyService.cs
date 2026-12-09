using System.Security.Cryptography;
using System.Text;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Api;

/// <summary>
/// Anahtar biçimi: "ko_live_" + 32 rastgele karakter. Veritabanında yalnızca SHA-256 özeti ve
/// arama için ilk 12 karakter (önek) saklanır; ham anahtar bir daha gösterilemez.
/// </summary>
public sealed class ApiKeyService(KuryeOpsDbContext db, TimeProvider clock) : IApiKeyService
{
    public const string Prefix = "ko_live_";
    public const int RandomLength = 32;
    public const int LookupLength = 12;
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";

    /// <summary>Son kullanım zamanı her istekte değil, en fazla dakikada bir yazılır.</summary>
    private static readonly TimeSpan TouchInterval = TimeSpan.FromMinutes(1);

    public async Task<(int Id, string RawKey)> CreateAsync(int merchantId, string name, CancellationToken ct = default)
    {
        var raw = Prefix + new string(RandomNumberGenerator.GetItems<char>(Alphabet, RandomLength));
        var key = new ApiKey
        {
            MerchantId = merchantId,
            Name = name.Trim(),
            KeyPrefix = raw[..LookupLength],
            KeyHash = Hash(raw),
            IsActive = true,
            CreatedAt = clock.GetLocalNow().DateTime
        };
        db.ApiKeys.Add(key);
        await db.SaveChangesAsync(ct);
        return (key.ApiKeyId, raw);
    }

    public async Task<int?> ValidateAsync(string rawKey, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(rawKey) || rawKey.Length != Prefix.Length + RandomLength || !rawKey.StartsWith(Prefix, StringComparison.Ordinal))
            return null;

        var lookup = rawKey[..LookupLength];
        var hash = Encoding.ASCII.GetBytes(Hash(rawKey));
        var candidates = await db.ApiKeys.Where(k => k.KeyPrefix == lookup && k.IsActive && k.Merchant.IsActive).ToListAsync(ct);
        // Özet karşılaştırması sabit sürede yapılır.
        var match = candidates.FirstOrDefault(k => CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(k.KeyHash), hash));
        if (match is null) return null;

        var now = clock.GetLocalNow().DateTime;
        if (match.LastUsedAt is null || now - match.LastUsedAt >= TouchInterval)
        {
            match.LastUsedAt = now;
            await db.SaveChangesAsync(ct);
        }
        return match.MerchantId;
    }

    public static string Hash(string rawKey) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(rawKey)));
}
