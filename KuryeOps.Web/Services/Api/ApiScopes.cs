namespace KuryeOps.Web.Services.Api;

/// <summary>
/// API anahtarı kapsamları (ApiKeys.Scopes, boşlukla ayrılmış). Kapsamı boş (NULL) anahtarlar bu özellikten önce üretildi:
/// sipariş uç noktalarında eskisi gibi çalışır, sevkiyat uç noktalarına giremez. Yeni anahtarlar varsayılan olarak tüm kapsamları alır.
/// </summary>
public static class ApiScopes
{
    public const string OrdersRead = "orders:read";
    public const string OrdersWrite = "orders:write";
    public const string ShipmentsRead = "shipments:read";
    public const string ShipmentsWrite = "shipments:write";
    public const string MilestonesWrite = "milestones:write";

    public const string ClaimType = "scope";

    public static readonly string[] All = [OrdersRead, OrdersWrite, ShipmentsRead, ShipmentsWrite, MilestonesWrite];

    /// <summary>Kapsamı tanımlanmamış (eski) anahtarın kapsamları.</summary>
    public static readonly string[] Legacy = [OrdersRead, OrdersWrite];

    public static string Label(string scope) => scope switch
    {
        OrdersRead => "Siparişleri okuma",
        OrdersWrite => "Sipariş oluşturma ve iptal",
        ShipmentsRead => "Sevkiyatları ve konumu okuma",
        ShipmentsWrite => "Sevkiyat (booking) oluşturma",
        MilestonesWrite => "Kilometre taşı işaretleme",
        _ => scope
    };

    /// <summary>Boşluk ya da virgülle ayrılmış metni bilinen kapsamlara çevirir; bilinmeyenleri atar.</summary>
    public static IReadOnlyList<string> Parse(string? text) =>
        (text ?? "").Split([' ', ',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(All.Contains).Distinct().ToList();

    public static IReadOnlyList<string> Effective(string? stored) => stored is null ? Legacy : Parse(stored);

    public static string? Format(IEnumerable<string>? scopes) => scopes is null ? null : string.Join(' ', scopes.Where(All.Contains).Distinct());
}

/// <summary>Doğrulanmış anahtarın sahibi ve kapsamları.</summary>
public sealed record ApiKeyIdentity(int MerchantId, IReadOnlyList<string> Scopes);
