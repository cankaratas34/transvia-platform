namespace KuryeOps.Web.Constants;

/// <summary>Panelde gösterilen SLA durumu.</summary>
public static class SlaStates
{
    /// <summary>Tahmini varış söz verilen zamandan önce, uyarı eşiği aşılmamış.</summary>
    public const string OnTime = "OnTime";

    /// <summary>Uyarı eşiği (SlaPolicies.WarnMinutes) aşılıyor ama söz verilen zaman henüz kaçmıyor.</summary>
    public const string Risk = "Risk";

    /// <summary>Tahmini varış söz verilen zamandan sonra.</summary>
    public const string Late = "Late";
}
