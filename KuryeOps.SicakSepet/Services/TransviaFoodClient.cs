using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace KuryeOps.SicakSepet.Services;

/// <summary>Transvia bağlantısı. BaseUrl ve ApiKey yalnızca user-secrets'ta (provision-sicak-sepet yazar); appsettings'te yok.</summary>
public sealed class TransviaOptions
{
    public const string Section = "Transvia";
    public string? BaseUrl { get; set; }
    public string? ApiKey { get; set; }

    /// <summary>
    /// Müşterinin tarayıcısının açacağı Transvia adresi (canlı takip bağlantısı, madde 21). Yerel varsayılan appsettings.json'da;
    /// canlıda ortam değişkeniyle (Transvia__PublicBaseUrl) değişir. Boşsa bağlantı gösterilmez.
    /// </summary>
    public string? PublicBaseUrl { get; set; }

    /// <summary>
    /// Takip sayfasının tam adresi: Transvia /t/YM-… adresini müşterinin bildiği numarayla açar (takip belirtecine yönlendirir).
    /// Ayar ya da numara yoksa null.
    /// </summary>
    public string? TrackingUrl(string? trackingNo) =>
        string.IsNullOrWhiteSpace(PublicBaseUrl) || string.IsNullOrWhiteSpace(trackingNo) ? null
        : PublicBaseUrl.TrimEnd('/') + "/t/" + Uri.EscapeDataString(trackingNo);

    /// <summary>Canlı takip yalnızca kurye yoldayken anlamlı: Kurye atandı, Siparişi aldı, Yolda.</summary>
    public static bool IsLive(string status) => status is "CourierAssigned" or "PickedUp" or "OnTheWay";

    public bool Ready => !string.IsNullOrWhiteSpace(BaseUrl) && !string.IsNullOrWhiteSpace(ApiKey);
}

public sealed record Hood(int Id, string Name);
public sealed record District(int Id, string Name, string Side, List<Hood> Neighborhoods);
public sealed record MenuItem(int Id, string Name, decimal Price);
public sealed record Restaurant(string Code, string Name, string Side, string District, string Neighborhood, string Cuisine, int PrepMinutes, decimal MinBasket, List<MenuItem>? Menu);
public sealed record Customer(string Email, string FullName, string Phone, string Side, int NeighborhoodId, string District, string Neighborhood, string AddressLine,
    string? PhoneDisplay = null);
public sealed record OrderLine(string Name, int Quantity, decimal UnitPrice);
public sealed record FoodOrder(string TrackingNo, string Status, int Step, string RestaurantCode, string RestaurantName, string RestaurantAddress,
    string District, string Neighborhood, string AddressLine, string Phone, string? CourierFirstName, DateTime CreatedAt, DateTime? PromisedAt,
    DateTime? DeliveredAt, string? CancelReason, decimal Total, List<OrderLine> Items, int? EtaMinutes = null, string? TrackingToken = null,
    string? PhoneDisplay = null);

/// <summary>Sonuç: başarılıysa Value; değilse ErrorKey (Texts anahtarı). İstemci istisna fırlatmaz.</summary>
public sealed record ApiResult<T>(T? Value, string? ErrorKey, HttpStatusCode? Status = null)
{
    public bool Ok => ErrorKey is null;
}

public interface ITransviaFood
{
    bool Ready { get; }
    Task<ApiResult<Customer>> CustomerAsync(string email, CancellationToken ct = default);
    Task<ApiResult<List<District>>> DistrictsAsync(CancellationToken ct = default);
    Task<ApiResult<List<Restaurant>>> RestaurantsAsync(string side, CancellationToken ct = default);
    Task<ApiResult<Restaurant>> RestaurantAsync(string code, CancellationToken ct = default);
    Task<ApiResult<string>> PlaceAsync(string email, string restaurantCode, IEnumerable<(int MenuItemId, int Quantity)> items, int neighborhoodId, string addressLine, CancellationToken ct = default);
    Task<ApiResult<FoodOrder>> OrderAsync(string trackingNo, string email, CancellationToken ct = default);
    Task<ApiResult<List<FoodOrder>>> OrdersAsync(string email, CancellationToken ct = default);
}

/// <summary>Transvia yemek API'si (/api/v1/food) istemcisi. Hata kodları sitenin metin anahtarlarına çevrilir.</summary>
public sealed class TransviaFoodClient(HttpClient http, IOptions<TransviaOptions> options, ILogger<TransviaFoodClient> logger) : ITransviaFood
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private sealed record Created(string TrackingNo, string Status);
    private sealed record Problem(string? Title, string? Detail, string? Code);

    public bool Ready => options.Value.Ready;

    public Task<ApiResult<Customer>> CustomerAsync(string email, CancellationToken ct = default) =>
        SendAsync<Customer>(HttpMethod.Get, "api/v1/food/customers/" + Uri.EscapeDataString(email), null, ct);

    public Task<ApiResult<List<District>>> DistrictsAsync(CancellationToken ct = default) =>
        SendAsync<List<District>>(HttpMethod.Get, "api/v1/food/districts", null, ct);

    public Task<ApiResult<List<Restaurant>>> RestaurantsAsync(string side, CancellationToken ct = default) =>
        SendAsync<List<Restaurant>>(HttpMethod.Get, "api/v1/food/restaurants?side=" + Uri.EscapeDataString(side), null, ct);

    public Task<ApiResult<Restaurant>> RestaurantAsync(string code, CancellationToken ct = default) =>
        SendAsync<Restaurant>(HttpMethod.Get, "api/v1/food/restaurants/" + Uri.EscapeDataString(code), null, ct);

    public async Task<ApiResult<string>> PlaceAsync(string email, string restaurantCode, IEnumerable<(int MenuItemId, int Quantity)> items,
        int neighborhoodId, string addressLine, CancellationToken ct = default)
    {
        var body = new
        {
            customerEmail = email, restaurantCode, neighborhoodId, addressLine,
            items = items.Select(i => new { menuItemId = i.MenuItemId, quantity = i.Quantity })
        };
        var r = await SendAsync<Created>(HttpMethod.Post, "api/v1/food/orders", body, ct);
        return r.Ok ? new(r.Value!.TrackingNo, null) : new(null, r.ErrorKey, r.Status);
    }

    public Task<ApiResult<FoodOrder>> OrderAsync(string trackingNo, string email, CancellationToken ct = default) =>
        SendAsync<FoodOrder>(HttpMethod.Get, $"api/v1/food/orders/{Uri.EscapeDataString(trackingNo)}?customer={Uri.EscapeDataString(email)}", null, ct);

    public Task<ApiResult<List<FoodOrder>>> OrdersAsync(string email, CancellationToken ct = default) =>
        SendAsync<List<FoodOrder>>(HttpMethod.Get, "api/v1/food/orders?customer=" + Uri.EscapeDataString(email), null, ct);

    private async Task<ApiResult<TOut>> SendAsync<TOut>(HttpMethod method, string path, object? body, CancellationToken ct) where TOut : class
    {
        var o = options.Value;
        if (!o.Ready) return new(null, "login.not_ready");
        using var req = new HttpRequestMessage(method, new Uri(new Uri(o.BaseUrl!.EndsWith('/') ? o.BaseUrl : o.BaseUrl + "/"), path));
        req.Headers.Add("X-Api-Key", o.ApiKey);
        if (body is not null) req.Content = JsonContent.Create(body, options: Json);
        HttpResponseMessage res;
        try { res = await http.SendAsync(req, ct); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Transvia'ya ulaşılamadı ({Path}).", path);
            return new(null, "err.unreachable");
        }
        using (res)
        {
            if (res.IsSuccessStatusCode)
            {
                try { return await res.Content.ReadFromJsonAsync<TOut>(Json, ct) is { } v ? new(v, null) : new(null, "err.unreachable"); }
                catch (JsonException) { return new(null, "err.unreachable"); }
            }
            if (res.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) return new(null, "err.key", res.StatusCode);
            if (res.StatusCode == HttpStatusCode.NotFound) return new(null, "order.not_found", res.StatusCode);
            Problem? p = null;
            try { p = await res.Content.ReadFromJsonAsync<Problem>(Json, ct); } catch (JsonException) { }
            var key = p?.Code is { } code && Texts.All.ContainsKey(code) ? code : "food.err.other";
            logger.LogInformation("Transvia isteği reddetti: {Status} {Code}", (int)res.StatusCode, p?.Code);
            return new(null, (int)res.StatusCode >= 500 ? "err.unreachable" : key, res.StatusCode);
        }
    }
}
