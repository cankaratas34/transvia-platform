namespace KuryeOps.Web.Services.Freight;

/// <summary>
/// Yük ekranlarının harita altlıkları (anahtarsız): Esri koyu gri + etiketler; denizde OpenSeaMap şamandıra/fener katmanı,
/// demiryolunda OpenRailwayMap. Atıf metinleri lisansın istediği biçimde harita köşesinde gösterilir.
/// Karolar yüklenmezse basemaps.js çevrimdışı vektör altlığa (/data/land.json, countries.json) geçer.
/// </summary>
public static class FreightBasemaps
{
    public const string Base = "https://server.arcgisonline.com/ArcGIS/rest/services/Canvas/World_Dark_Gray_Base/MapServer/tile/{z}/{y}/{x}";
    public const string Labels = "https://server.arcgisonline.com/ArcGIS/rest/services/Canvas/World_Dark_Gray_Reference/MapServer/tile/{z}/{y}/{x}";
    public const string BaseAttribution = "Karolar &copy; Esri &mdash; Esri, HERE, Garmin, &copy; OpenStreetMap katkıcıları";
    public const string SeaMarks = "https://tiles.openseamap.org/seamark/{z}/{x}/{y}.png";
    public const string SeaAttribution = "Deniz işaretleri &copy; <a href=\"https://www.openseamap.org\">OpenSeaMap</a> katkıcıları";
    public const string Railways = "https://{s}.tiles.openrailwaymap.org/standard/{z}/{x}/{y}.png";
    public const string RailAttribution = "Demiryolu &copy; <a href=\"https://www.openrailwaymap.org\">OpenRailwayMap</a> (CC-BY-SA), &copy; OpenStreetMap katkıcıları";
    public const string OfflineAttribution = "Çevrimdışı altlık: Natural Earth";

    /// <summary>CSP img-src için tüm karo adresleri.</summary>
    public static readonly string[] All = [Base, Labels, SeaMarks, Railways];

    public static object ConfigFor(string mode) => new
    {
        mode,
        @base = Base, labels = Labels, baseAttribution = BaseAttribution, maxNativeZoom = 16,
        overlay = mode switch { TransportModes.Sea => SeaMarks, TransportModes.Rail => Railways, _ => null },
        overlayAttribution = mode switch { TransportModes.Sea => SeaAttribution, TransportModes.Rail => RailAttribution, _ => null },
        overlaySubdomains = mode == TransportModes.Rail ? "abc" : "",
        offlineAttribution = OfflineAttribution,
        offline = new { land = "/data/land.json", countries = "/data/countries.json", rail = mode == TransportModes.Rail ? "/data/rail.json" : null }
    };
}
