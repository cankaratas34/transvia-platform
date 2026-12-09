namespace KuryeOps.Web.Models.Entities;

/// <summary>
/// Scaffold, "mağaza başına tek aktif abonelik" filtreli tekil indeksini bire-bir ilişki sandı (Merchant.Subscription).
/// Abonelik geçmişi tutulduğu için ilişki bire-çoktur; ayar KuryeOpsDbContext.Custom.cs'te. Bu dosya scaffold'da ezilmez.
/// </summary>
public partial class Merchant
{
    public virtual ICollection<Subscription> Subscriptions { get; set; } = new List<Subscription>();
}
