using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class WebhookEndpoint
{
    public int WebhookEndpointId { get; set; }

    public int MerchantId { get; set; }

    public string Url { get; set; } = null!;

    public string Secret { get; set; } = null!;

    public bool IsActive { get; set; }

    public DateTime CreatedAt { get; set; }

    public virtual Merchant Merchant { get; set; } = null!;

    public virtual ICollection<WebhookDelivery> WebhookDeliveries { get; set; } = new List<WebhookDelivery>();
}
