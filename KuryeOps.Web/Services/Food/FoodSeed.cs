using System.Text.Json;
using System.Text.Json.Serialization;

namespace KuryeOps.Web.Services.Food;

/// <summary>docs/seed/yemek-seed.json (salt okunur; bu kod dosyayı değiştirmez).</summary>
public sealed class FoodSeed
{
    public FoodSeedPlatform Platform { get; set; } = new();
    public List<FoodSeedDistrict> Districts { get; set; } = [];
    public List<FoodSeedRestaurant> Restaurants { get; set; } = [];
    public List<FoodSeedRestaurantUser> RestaurantUsers { get; set; } = [];
    public List<FoodSeedCourier> Couriers { get; set; } = [];
    public List<FoodSeedCustomer> Customers { get; set; } = [];
    public FoodSeedProfile OrderProfile { get; set; } = new();
    public List<FoodSeedShowcase> ShowcaseOrders { get; set; } = [];

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { NumberHandling = JsonNumberHandling.AllowReadingFromString };

    public static string DefaultPath(string contentRoot) => Path.GetFullPath(Path.Combine(contentRoot, "..", "docs", "seed", "yemek-seed.json"));

    public static FoodSeed Load(string path) =>
        JsonSerializer.Deserialize<FoodSeed>(File.ReadAllText(path), Options) ?? throw new InvalidDataException("Seed dosyası boş: " + path);
}

public sealed class FoodSeedPlatform
{
    public string Slug { get; set; } = "";
    public string Name { get; set; } = "";
    public string TaxNumber { get; set; } = "";
    public string Plan { get; set; } = "Growth";
    public bool FoodModuleEnabled { get; set; }
    public string ManagerEmail { get; set; } = "";
    public string ManagerName { get; set; } = "";
}

public sealed class FoodSeedDistrict
{
    public string Side { get; set; } = "";
    public string Name { get; set; } = "";
    public decimal Lat { get; set; }
    public decimal Lon { get; set; }
    public List<FoodSeedPoint> Neighborhoods { get; set; } = [];
}

public sealed class FoodSeedPoint
{
    public string Name { get; set; } = "";
    public decimal Lat { get; set; }
    public decimal Lon { get; set; }
}

public sealed class FoodSeedRestaurant
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Side { get; set; } = "";
    public string District { get; set; } = "";
    public string Neighborhood { get; set; } = "";
    public decimal Lat { get; set; }
    public decimal Lon { get; set; }
    public string Cuisine { get; set; } = "";
    public int PrepMinutes { get; set; }
    public decimal MinBasket { get; set; }
    public List<FoodSeedMenuItem> Menu { get; set; } = [];
}

public sealed class FoodSeedMenuItem
{
    public string Name { get; set; } = "";
    public decimal Price { get; set; }
}

public sealed class FoodSeedRestaurantUser
{
    public string Email { get; set; } = "";
    public string Name { get; set; } = "";
    public string Restaurant { get; set; } = "";
}

public sealed class FoodSeedCourier
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Side { get; set; } = "";
    public decimal StartLat { get; set; }
    public decimal StartLon { get; set; }
    public string Vehicle { get; set; } = "";
}

public sealed class FoodSeedCustomer
{
    public string Email { get; set; } = "";
    public string Name { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Side { get; set; } = "";
    public string District { get; set; } = "";
    public string Neighborhood { get; set; } = "";
    public string AddressLine { get; set; } = "";
}

public sealed class FoodSeedProfile
{
    public int RngSeed { get; set; }
    public int Days { get; set; } = 14;
    public int PerDayPerSide { get; set; } = 14;
    public Dictionary<string, int> HourWeights { get; set; } = [];
    public double Delivered { get; set; } = 0.93;
    public double Canceled { get; set; } = 0.03;
    public double Late { get; set; } = 0.12;
    public List<int> ItemsPerOrder { get; set; } = [1, 4];
}

public sealed class FoodSeedShowcase
{
    public string No { get; set; } = "";
    public string Customer { get; set; } = "";
    public string Restaurant { get; set; } = "";
    public int MinutesAgo { get; set; }
    public string Status { get; set; } = "";
    /// <summary>[["Kıymalı pide", 1], ["Ayran", 2]]</summary>
    public List<List<JsonElement>> Items { get; set; } = [];
}
