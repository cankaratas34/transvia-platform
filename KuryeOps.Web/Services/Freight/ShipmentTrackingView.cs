namespace KuryeOps.Web.Services.Freight;

/// <summary>
/// Müşteri takip sayfasının (/t/{token}) gördüğü tek model. Bilinçli olarak dar tutulur (beyaz liste):
/// firma, gönderici/alıcı, yük, ekipman/belge numaraları, ücret ve demuraj, iç not, taş notları ve kaydı yapan kişi YOKTUR.
/// Sayfa ve /t/{token}/data yalnızca bu kaydı yazar; FreightPanel/ShipmentView görünüme hiç verilmez.
/// </summary>
public sealed record ShipmentTrackingView(
    string Mode, string Reference, string Title, string Origin, string Destination, string Status, string StatusLabel,
    string Badge, double RouteKm, double ProgressKm, double Progress,
    IReadOnlyList<double[]> Route, IReadOnlyList<ShipmentTrackingStop> Stops,
    IReadOnlyList<ShipmentTrackingMilestone> Milestones, ShipmentTrackingPosition? Position)
{
    public double RemainingKm => Math.Max(0, RouteKm - ProgressKm);
    public string ModeLabel => TransportModes.Label(Mode);
    public ShipmentTrackingMilestone? Next => Milestones.FirstOrDefault(m => m.Status == MilestoneStatus.Planned);
    public ShipmentTrackingMilestone? Last => Milestones.LastOrDefault(m => m.Status == MilestoneStatus.Actual);

    public static ShipmentTrackingView From(FreightPanel p)
    {
        var s = p.Shipment;
        var title = s.Unit?.Name ?? $"{TransportModes.Label(s.Mode)} sevkiyatı";
        return new ShipmentTrackingView(
            s.Mode, s.Reference, title, s.Origin.Name, s.Destination.Name, s.Status, s.StatusLabel,
            FreightBadges.For(p.Position?.Source, s.Mode),   // bu sevkiyatın taşıtına göre, akışın geneline göre değil
            p.RouteKm, p.ProgressKm, Math.Round(p.Progress, 4), p.RoutePath,
            p.Stops.Select((x, i) => new ShipmentTrackingStop(x.Name, s.Stops[i].Lat, s.Stops[i].Lon, x.Km, x.Reached)).ToList(),
            s.Milestones.OrderBy(m => m.Seq)
                .Select(m => new ShipmentTrackingMilestone(m.Code, m.Name, m.Status, m.IsAuto, m.ActualAt, m.PlannedAt)).ToList(),
            p.Position is { } x
                ? new ShipmentTrackingPosition(Math.Round(x.Lat, 4), Math.Round(x.Lon, 4), Math.Round(x.Heading), Math.Round(x.SpeedKmh), x.AltitudeFt, x.Source == "Live")
                : null);
    }
}

public sealed record ShipmentTrackingStop(string Name, double Lat, double Lon, double Km, bool Reached);

public sealed record ShipmentTrackingMilestone(string Code, string Name, string Status, bool IsAuto, DateTime? ActualAt, DateTime? PlannedAt);

public sealed record ShipmentTrackingPosition(double Lat, double Lon, double Heading, double SpeedKmh, int? AltitudeFt, bool Live);

/// <summary>Müşteri takip bağlantısından sevkiyat (sipariş değilse). Bilinmeyen, bozuk ya da iptal edilmiş token null.</summary>
public interface IShipmentTracking
{
    Task<ShipmentTrackingView?> GetAsync(string token, CancellationToken ct);
}

public sealed class ShipmentTracking(FreightPanelService panels) : IShipmentTracking
{
    public async Task<ShipmentTrackingView?> GetAsync(string token, CancellationToken ct) =>
        await panels.GetByTokenAsync(token, ct) is { } panel ? ShipmentTrackingView.From(panel) : null;
}
