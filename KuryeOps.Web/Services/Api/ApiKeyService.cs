using KuryeOps.Web.Services.Freight;
﻿using System.Security.Cryptography;
using System.Text;
using KuryeOps.Web.Data;
using KuryeOps.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace KuryeOps.Web.Services.Api;

/// <summary>
/// Anahtar biçimi: "ko_{paket}_" (ko_starter_, ko_growth_, ko_scale_; aboneliği olmayan mağazada ko_live_) + 32 rastgele karakter.
/// Eski ko_live_ anahtarlar çalışmaya devam eder. Veritabanında yalnızca SHA-256 özeti ve
/// arama için ilk 12 karakter (önek) saklanır; ham anahtar bir daha gösterilemez.
/// </summary>
public sealed class ApiKeyService(KuryeOpsDbContext db, TimeProvider clock) : IApiKeyService
{
    public const string Prefix = "ko_live_";
    public static readonly string[] Prefixes = [Prefix, "ko_starter_", "ko_growth_", "ko_scale_"];

    public static string PrefixFor(string? planCode) => Prefixes.FirstOrDefault(p => p == $"ko_{planCode}_") ?? Prefix;
    public const int RandomLength = 32;
    public const int LookupLength = 12;
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";

    /// <summary>Son kullanım zamanı her istekte değil, en fazla dakikada bir yazılır.</summary>
    private static readonly TimeSpan TouchInterval = TimeSpan.FromMinutes(1);

    public Task<(int Id, string RawKey)> CreateAsync(int merchantId, string name, CancellationToken ct = default) =>
        CreateAsync(merchantId, name, ApiScopes.All, ct);

    public async Task<(int Id, string RawKey)> CreateAsync(int merchantId, string name, IReadOnlyCollection<string> scopes, CancellationToken ct = default)
    {
        var plan = await db.Subscriptions.Where(s => s.MerchantId == merchantId && s.Status == "Active")
            .OrderByDescending(s => s.SubscriptionId).Select(s => s.Plan.Code).FirstOrDefaultAsync(ct);
        var raw = PrefixFor(plan) + new string(RandomNumberGenerator.GetItems<char>(Alphabet, RandomLength));
        var key = new ApiKey
        {
            MerchantId = merchantId,
            Name = name.Trim(),
            KeyPrefix = raw[..LookupLength],
            KeyHash = Hash(raw),
            IsActive = true,
            CreatedAt = TrTime.Now(clock),
            Scopes = ApiScopes.Format(scopes)
        };
        db.ApiKeys.Add(key);
        await db.SaveChangesAsync(ct);
        return (key.ApiKeyId, raw);
    }

    public async Task<int?> ValidateAsync(string rawKey, CancellationToken ct = default) =>
        (await ResolveAsync(rawKey, ct))?.MerchantId;

    public async Task<ApiKeyIdentity?> ResolveAsync(string rawKey, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(rawKey) || !Prefixes.Any(p => rawKey.Length == p.Length + RandomLength && rawKey.StartsWith(p, StringComparison.Ordinal)))
            return null;

        var lookup = rawKey[..LookupLength];
        var hash = Encoding.ASCII.GetBytes(Hash(rawKey));
        var candidates = await db.ApiKeys.Where(k => k.KeyPrefix == lookup && k.IsActive && k.Merchant.IsActive).ToListAsync(ct);
        // Özet karşılaştırması sabit sürede yapılır.
        var match = candidates.FirstOrDefault(k => CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(k.KeyHash), hash));
        if (match is null) return null;

        var now = TrTime.Now(clock);
        if (match.LastUsedAt is null || now - match.LastUsedAt >= TouchInterval)
        {
            match.LastUsedAt = now;
            await db.SaveChangesAsync(ct);
        }
        return new ApiKeyIdentity(match.MerchantId, ApiScopes.Effective(match.Scopes));
    }

    public static string Hash(string rawKey) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(rawKey)));
}
