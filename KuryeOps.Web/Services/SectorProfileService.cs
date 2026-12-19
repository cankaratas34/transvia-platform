using System.Text.RegularExpressions;
using KuryeOps.Web.Constants;
using KuryeOps.Web.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace KuryeOps.Web.Services;

/// <summary>Arayüzün kullandığı, doğrulanmış sektör profili bilgisi.</summary>
public sealed record SectorProfileInfo(
    string Code,
    string Name,
    string AccentColor,
    string UnitTerm,
    string ItemTerm,
    string MapLayer)
{
    /// <summary>Tablo boşsa ya da okunamazsa kullanılan varsayılan profil.</summary>
    public static readonly SectorProfileInfo Fallback =
        new("courier", "Kurye", "#ff7a1a", "Kurye", "Sipariş", "city");
}

public interface ISectorProfileService
{
    /// <summary>Aktif profiller, SectorProfileId sırasıyla. Kısa süre önbelleğe alınır.</summary>
    Task<IReadOnlyList<SectorProfileInfo>> GetActiveAsync(CancellationToken ct = default);

    /// <summary>Koda karşılık gelen aktif profil; bulunamazsa listedeki ilk profil.</summary>
    Task<SectorProfileInfo> ResolveAsync(string? code, CancellationToken ct = default);
}

public sealed partial class SectorProfileService(
    KuryeOpsDbContext db,
    IMemoryCache cache,
    ILogger<SectorProfileService> logger) : ISectorProfileService
{
    public const string CacheKey = "sector-profiles";

    public async Task<IReadOnlyList<SectorProfileInfo>> GetActiveAsync(CancellationToken ct = default)
    {
        if (cache.TryGetValue(CacheKey, out IReadOnlyList<SectorProfileInfo>? cached) && cached is not null)
            return cached;

        var rows = await db.SectorProfiles.AsNoTracking()
            .Where(p => p.IsActive)
            .OrderBy(p => p.SectorProfileId)
            .Select(p => new { p.Code, p.ProfileName, p.AccentColor, p.UnitTerm, p.ItemTerm, p.MapLayer })
            .ToListAsync(ct);

        IReadOnlyList<SectorProfileInfo> list = rows
            .Select(p => new SectorProfileInfo(p.Code, p.ProfileName, SafeColor(p.AccentColor, p.Code),
                p.UnitTerm, p.ItemTerm, p.MapLayer))
            .ToList();

        if (list.Count == 0)
        {
            logger.LogWarning("SectorProfiles tablosunda aktif profil yok; varsayılan profil kullanılıyor.");
            list = [SectorProfileInfo.Fallback];
        }

        cache.Set(CacheKey, list, TimeSpan.FromMinutes(5));
        return list;
    }

    public async Task<SectorProfileInfo> ResolveAsync(string? code, CancellationToken ct = default)
    {
        var list = await GetActiveAsync(ct);
        return list.FirstOrDefault(p => string.Equals(p.Code, code, StringComparison.OrdinalIgnoreCase))
               ?? list[0];
    }

    /// <summary>
    /// Renk değeri view'da style niteliğine yazıldığı için yalnızca #rgb / #rrggbb / #rrggbbaa kabul edilir.
    /// </summary>
    private string SafeColor(string color, string code)
    {
        if (HexColor().IsMatch(color)) return color;
        logger.LogWarning("'{Code}' profilinin vurgu rengi geçersiz ({Color}); varsayılan renk kullanılıyor.", code, color);
        return SectorProfileInfo.Fallback.AccentColor;
    }

    [GeneratedRegex("^#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})$")]
    private static partial Regex HexColor();
}

/// <summary>İstek boyunca geçerli sektör profili. <see cref="SectorProfileMiddleware"/> doldurur.</summary>
public interface ISectorContext
{
    SectorProfileInfo Current { get; }
    IReadOnlyList<SectorProfileInfo> Available { get; }
}

public sealed class SectorContext : ISectorContext
{
    public SectorProfileInfo Current { get; set; } = SectorProfileInfo.Fallback;
    public IReadOnlyList<SectorProfileInfo> Available { get; set; } = [SectorProfileInfo.Fallback];
}

/// <summary>
/// İsteğin <see cref="ISectorContext"/>'ini hazırlar. Tur 3'ten beri profil seçici yok: arayüz her zaman kurye profilinin
/// terimlerini kullanır, vurgu rengi tek (<see cref="Constants.Brand.Accent"/>). Eski "KuryeOps.Sector" çerezi yok sayılır.
/// </summary>
public sealed class SectorProfileMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext http, ISectorProfileService profiles, SectorContext context)
    {
        context.Available = await profiles.GetActiveAsync(http.RequestAborted);
        context.Current = await profiles.ResolveAsync(SectorProfileInfo.Fallback.Code, http.RequestAborted);
        await next(http);
    }
}
