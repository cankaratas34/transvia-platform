namespace KuryeOps.Web.Models;

/// <summary>
/// Harita karo kaynağı (appsettings "Map:Tiles"). Anahtar ya da hesap gerektirmeyen bir kaynak seçilmelidir.
/// Not: CARTO basemaps (dark_all) artık anahtarsız isteklerde "API KEY REQUIRED" filigranı döndürüyor;
/// bu yüzden varsayılan Esri World Dark Gray (anahtarsız, atıf zorunlu).
/// Alternatif (tamamen açık veri): Url = https://tile.openstreetmap.org/{z}/{x}/{y}.png,
/// Filter = "invert(1) hue-rotate(180deg) brightness(.95) contrast(.9) saturate(.35)", LabelsUrl boş.
/// </summary>
public sealed class MapTileOptions
{
    public const string Section = "Map:Tiles";

    /// <summary>Leaflet karo adresi, ör. https://tile.openstreetmap.org/{z}/{x}/{y}.png</summary>
    public string Url { get; set; } =
        "https://server.arcgisonline.com/ArcGIS/rest/services/Canvas/World_Dark_Gray_Base/MapServer/tile/{z}/{y}/{x}";

    /// <summary>Lisansın istediği atıf metni (HTML).</summary>
    public string Attribution { get; set; } = "Karolar &copy; Esri &mdash; Esri, HERE, Garmin, &copy; OpenStreetMap katkıcıları";

    /// <summary>{s} yer tutucusu için alt alan adları; yoksa boş.</summary>
    public string Subdomains { get; set; } = "";

    public int MaxZoom { get; set; } = 19;

    /// <summary>Kaynağın gerçekten sunduğu en yüksek seviye; üstü büyütülerek gösterilir.</summary>
    public int MaxNativeZoom { get; set; } = 16;

    /// <summary>
    /// Açık renkli karoları koyulaştırmak için CSS filtresi (ör. OSM için invert + hue-rotate).
    /// Kaynak zaten koyuysa boş bırakılır.
    /// </summary>
    public string Filter { get; set; } = "";

    /// <summary>İsteğe bağlı, filtrelenmeden üstte çizilen etiket katmanı.</summary>
    public string? LabelsUrl { get; set; }
}
