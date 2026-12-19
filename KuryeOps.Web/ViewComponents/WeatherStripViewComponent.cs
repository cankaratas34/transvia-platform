using Microsoft.AspNetCore.Mvc;

namespace KuryeOps.Web.ViewComponents;

/// <summary>Panel ana sayfasındaki hava durumu şeridi (Faz 4'te doldurulur).</summary>
public sealed class WeatherStripViewComponent : ViewComponent
{
    public IViewComponentResult Invoke() => Content("");
}
