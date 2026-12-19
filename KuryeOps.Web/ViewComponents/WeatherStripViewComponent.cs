using KuryeOps.Web.Services.Modes;
using KuryeOps.Web.Services.Orders;
using KuryeOps.Web.Services.Site;
using KuryeOps.Web.Services.Weather;
using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Web.ViewComponents;

public sealed record WeatherStripModel(IReadOnlyList<CityWeather> Cities, IReadOnlyList<string> Notes, DateTime NowUtc, PanelStrings Tx);

/// <summary>
/// Panel ana sayfasındaki hava durumu şeridi (TUR3 madde 16). Şehirler firmanın gönderilerinden (<see cref="WeatherCityResolver"/>),
/// veri sunucudan (<see cref="IWeatherService"/>). Operasyon notu yalnızca koşul varsa ve ilgili mod firmada açıksa.
/// </summary>
public sealed class WeatherStripViewComponent(WeatherCityResolver resolver, IWeatherService weather, IModeAccess modes, IPanelText text, TimeProvider clock)
    : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        var ct = HttpContext.RequestAborted;
        var tx = text.For(HttpContext);
        var scope = PanelScope.For(UserClaimsPrincipal);
        var allowed = await modes.AllowedAsync(UserClaimsPrincipal, ct);
        var cities = await weather.GetAsync(await resolver.ResolveAsync(scope?.MerchantId, ct), ct);
        return View(new WeatherStripModel(cities, Notes(cities, allowed, tx), clock.GetUtcNow().UtcDateTime, tx));
    }

    /// <summary>Rüzgâr ≥ 40 km/s + Deniz modu + liman şehri; yoğun yağış/kar + Kurye; gök gürültülü fırtına + Hava.</summary>
    public static IReadOnlyList<string> Notes(IReadOnlyList<CityWeather> cities, IReadOnlyCollection<string> modes, PanelStrings tx)
    {
        var notes = new List<string>();
        var data = cities.Where(c => c.Now is not null).ToList();
        if (modes.Contains(OpsModes.Sea) && data.Where(c => c.City.Port && c.Now!.WindKmh >= Wmo.WindLimitKmh).MaxBy(c => c.Now!.WindKmh) is { } windy)
            notes.Add(tx.F("wx.note.wind", Math.Round(windy.Now!.WindKmh)));
        if (modes.Contains(OpsModes.Courier) && data.Any(c => Wmo.HeavyPrecip(c.Now!))) notes.Add(tx["wx.note.rain"]);
        if (modes.Contains(OpsModes.Air) && data.Any(c => Wmo.Storm(c.Now!))) notes.Add(tx["wx.note.storm"]);
        return notes;
    }
}
