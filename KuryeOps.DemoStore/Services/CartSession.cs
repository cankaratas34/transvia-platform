using System.Text.Json;
using KuryeOps.DemoStore.Models;

namespace KuryeOps.DemoStore.Services;

/// <summary>Sepet ve ziyaretçi kimliği oturumda (çerez + sunucu belleği) durur.</summary>
public static class CartSession
{
    private const string CartKey = "cart";
    private const string VisitorKey = "visitor";
    private const string CheckoutKey = "checkout-key";

    public static Dictionary<string, int> Read(ISession session) =>
        session.GetString(CartKey) is { } json ? JsonSerializer.Deserialize<Dictionary<string, int>>(json) ?? [] : [];

    public static void Write(ISession session, Dictionary<string, int> cart)
    {
        session.SetString(CartKey, JsonSerializer.Serialize(cart));
        session.Remove(CheckoutKey); // sepet değişti: yeni sipariş denemesi yeni anahtarla
    }

    public static CartViewModel View(ISession session) => new(Read(session)
        .Select(kv => Catalog.Find(kv.Key) is { } p && kv.Value > 0 ? new CartLine(p, kv.Value) : null)
        .OfType<CartLine>()
        .ToList());

    public static string VisitorId(ISession session)
    {
        var id = session.GetString(VisitorKey);
        if (id is null)
        {
            id = Guid.NewGuid().ToString("N");
            session.SetString(VisitorKey, id);
        }
        return id;
    }

    /// <summary>
    /// Bir sipariş denemesinin Idempotency-Key'i: hata sonrası yeniden denemede aynı anahtar gider,
    /// böylece ilk istek sunucuya ulaşmış ama yanıt kaybolmuşsa ikinci sipariş açılmaz.
    /// </summary>
    public static string CheckoutKeyFor(ISession session)
    {
        var key = session.GetString(CheckoutKey);
        if (key is null)
        {
            key = Guid.NewGuid().ToString();
            session.SetString(CheckoutKey, key);
        }
        return key;
    }

    public static void Clear(ISession session)
    {
        session.Remove(CartKey);
        session.Remove(CheckoutKey);
    }
}
