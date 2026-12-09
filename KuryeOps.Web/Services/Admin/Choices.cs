using Microsoft.AspNetCore.Mvc.Rendering;

namespace KuryeOps.Web.Services.Admin;

/// <summary>Açılır liste seçenekleri (sabit durum kodları ve tablolardan gelen listeler).</summary>
public static class Choices
{
    public static IReadOnlyList<SelectListItem> Of(params (string Value, string Label)[] items) =>
        items.Select(i => new SelectListItem(i.Label, i.Value)).ToList();

    public static IReadOnlyList<SelectListItem> From<T>(IEnumerable<T> rows, Func<T, object> value, Func<T, string> label) =>
        rows.Select(r => new SelectListItem(label(r), Convert.ToString(value(r), System.Globalization.CultureInfo.InvariantCulture))).ToList();

    public static string LabelOf(this (string Value, string Label)[] items, string? value) =>
        items.FirstOrDefault(i => i.Value == value).Label ?? value ?? "—";

    public static readonly (string, string)[] CourierStatus = [("Available", "Müsait"), ("Busy", "Meşgul"), ("OnBreak", "Molada"), ("Offline", "Çevrim dışı")];
    public static readonly (string, string)[] VehicleStatus = [("Available", "Müsait"), ("InUse", "Kullanımda"), ("Maintenance", "Bakımda"), ("Retired", "Hizmet dışı")];
    public static readonly (string, string)[] DocumentStatus = [("Valid", "Geçerli"), ("Pending", "Onay bekliyor"), ("Expired", "Süresi doldu")];
    public static readonly (string, string)[] IncidentSeverity = [("Low", "Düşük"), ("Medium", "Orta"), ("High", "Yüksek")];
    public static readonly (string, string)[] IncidentStatus = [("Open", "Açık"), ("Investigating", "İnceleniyor"), ("Resolved", "Çözüldü")];
    public static readonly (string, string)[] CompensationStatus = [("Pending", "Bekliyor"), ("Approved", "Onaylandı"), ("Paid", "Ödendi"), ("Rejected", "Reddedildi")];
    public static readonly (string, string)[] ReturnStatus = [("Pending", "Bekliyor"), ("Approved", "Onaylandı"), ("Completed", "Tamamlandı"), ("Rejected", "Reddedildi")];
    public static readonly (string, string)[] PaymentStatus = [("Pending", "Bekliyor"), ("Paid", "Ödendi"), ("Failed", "Başarısız"), ("Refunded", "İade edildi")];
    public static readonly (string, string)[] DiscountType = [("Amount", "Tutar (₺)"), ("Percent", "Yüzde (%)")];
    public static readonly (string, string)[] CustomerType = [("Individual", "Bireysel"), ("Business", "Kurumsal")];
    public static readonly (string, string)[] MapLayer = [("city", "Şehir haritası"), ("sea", "Deniz haritası")];
}
