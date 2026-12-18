namespace KuryeOps.Web.Models.Entities;

/// <summary>
/// Scaffold, "siparişte tek bekleyen yeniden planlama talebi" filtreli tekil indeksini bire-bir ilişki sandı
/// (Order.DeliveryRescheduleRequest). Onaylanan/reddedilen talepler de tutulduğu için ilişki bire-çoktur;
/// ayar KuryeOpsDbContext.Custom.cs'te. Bu dosya scaffold'da ezilmez.
/// </summary>
public partial class Order
{
    public virtual ICollection<DeliveryRescheduleRequest> DeliveryRescheduleRequests { get; set; } = new List<DeliveryRescheduleRequest>();
}
