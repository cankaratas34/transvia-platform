using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class WebhookDelivery
{
    public long WebhookDeliveryId { get; set; }

    public int WebhookEndpointId { get; set; }

    public int OrderId { get; set; }

    public string EventType { get; set; } = null!;

    public string Payload { get; set; } = null!;

    public bool Success { get; set; }

    public int Attempts { get; set; }

    public DateTime? NextAttemptAt { get; set; }

    public int? LastStatusCode { get; set; }

    public string? LastError { get; set; }

    public DateTime CreatedAt { get; set; }

    public virtual Order Order { get; set; } = null!;

    public virtual WebhookEndpoint WebhookEndpoint { get; set; } = null!;
}
