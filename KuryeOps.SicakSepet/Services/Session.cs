using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace KuryeOps.SicakSepet.Services;

/// <summary>Girişli müşteri ve seçili teslimat adresi (oturumda). Telefon ve adres yalnızca müşterinin kendisine gösterilir.</summary>
public sealed record Shopper(string Email, string FullName, string Phone, string Side, int NeighborhoodId, string District, string Neighborhood, string AddressLine,
    string? PhoneDisplay = null);

public sealed record CartLine(int MenuItemId, string Name, decimal Price, int Quantity);

/// <summary>Sepet tek restoranlıdır. Yaka değişince boşaltılır.</summary>
public sealed record Cart(string? RestaurantCode, string? RestaurantName, decimal MinBasket, List<CartLine> Lines)
{
    public static Cart Empty => new(null, null, 0, []);
    public decimal Total => Lines.Sum(l => l.Price * l.Quantity);
    public int Count => Lines.Sum(l => l.Quantity);
    public decimal Missing => Math.Max(0, MinBasket - Total);
}

public static class SessionStore
{
    private const string ShopperKey = "ss.shopper", CartKey = "ss.cart";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static Shopper? Shopper(this ISession s) => Read<Shopper>(s, ShopperKey);
    public static void SetShopper(this ISession s, Shopper? v) => Write(s, ShopperKey, v);
    public static Cart Cart(this ISession s) => Read<Cart>(s, CartKey) ?? Services.Cart.Empty;
    public static void SetCart(this ISession s, Cart v) => Write(s, CartKey, v);

    private static T? Read<T>(ISession s, string key) where T : class =>
        s.GetString(key) is { } json ? JsonSerializer.Deserialize<T>(json, Json) : null;

    private static void Write<T>(ISession s, string key, T? v) where T : class
    {
        if (v is null) s.Remove(key); else s.SetString(key, JsonSerializer.Serialize(v, Json));
    }
}

/// <summary>
/// Demo girişi: e-posta Transvia'daki yemek müşterisi olmalı, şifre Seed:DemoPassword (sitenin user-secrets'ı) ya da depo kökündeki
/// seed-passwords.local.txt. Karşılaştırma sabit zamanlı. Şifre kodda, günlükte ve ekranda yok.
/// </summary>
public sealed class DemoLogin(IConfiguration config, IWebHostEnvironment env)
{
    private const string FileKey = "Seed:DemoPassword=";

    public string? Password()
    {
        if (config["Seed:DemoPassword"] is { Length: > 0 } p) return p;
        var file = Path.GetFullPath(Path.Combine(env.ContentRootPath, "..", "seed-passwords.local.txt"));
        if (!File.Exists(file)) return null;
        var line = File.ReadAllLines(file).FirstOrDefault(l => l.StartsWith(FileKey, StringComparison.Ordinal));
        return line is { Length: > 0 } && line.Length > FileKey.Length ? line[FileKey.Length..] : null;
    }

    public bool Matches(string? given)
    {
        var expected = Password();
        if (expected is null || given is null) return false;
        return CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(given)), SHA256.HashData(Encoding.UTF8.GetBytes(expected)));
    }
}
