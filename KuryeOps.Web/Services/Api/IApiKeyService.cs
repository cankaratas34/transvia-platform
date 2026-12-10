namespace KuryeOps.Web.Services.Api;

/// <summary>Mağaza API anahtarları. Ham anahtar yalnızca oluşturulurken bir kez döner; veritabanında SHA-256 özeti durur.</summary>
public interface IApiKeyService
{
    /// <summary>Tüm kapsamlarla yeni anahtar.</summary>
    Task<(int Id, string RawKey)> CreateAsync(int merchantId, string name, CancellationToken ct = default);

    /// <summary>Seçili kapsamlarla yeni anahtar (bkz. <see cref="ApiScopes"/>).</summary>
    Task<(int Id, string RawKey)> CreateAsync(int merchantId, string name, IReadOnlyCollection<string> scopes, CancellationToken ct = default);

    /// <summary>Geçerli ve aktif anahtarın mağazası ve kapsamları; değilse null.</summary>
    Task<ApiKeyIdentity?> ResolveAsync(string rawKey, CancellationToken ct = default);

    /// <summary>Geçerli ve aktif anahtarın mağaza kimliği; değilse null.</summary>
    Task<int?> ValidateAsync(string rawKey, CancellationToken ct = default);
}
