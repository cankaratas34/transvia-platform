using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Localization;

namespace KuryeOps.Web.Infrastructure;

/// <summary>
/// İstek kültürü her zaman tr-TR: form değerleri ("2,5" kg, "12,50" TL) ve tarihler sunucunun işletim sistemi kültürüne
/// bakmadan Türkçe kurallarla ayrışır. Linux kapsayıcıda kültür varsayılan olarak Invariant olur; kültür sabitlenmezse
/// "2,5" 25 olarak okunur. Dil seçimi (/dil, TR/EN) yalnızca metinleri değiştirir, sayı biçimini değiştirmez.
/// </summary>
public static class TurkishRequestCulture
{
    public static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    public static IApplicationBuilder UseKuryeOpsRequestCulture(this IApplicationBuilder app) =>
        app.UseRequestLocalization(new RequestLocalizationOptions
        {
            DefaultRequestCulture = new RequestCulture(Turkish),
            SupportedCultures = [Turkish],
            SupportedUICultures = [Turkish],
            RequestCultureProviders = []   // çerez, Accept-Language ve sorgu dizesi dikkate alınmaz
        });
}
