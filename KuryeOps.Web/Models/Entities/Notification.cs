using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class Notification
{
    public int NotificationId { get; set; }

    public string? UserId { get; set; }

    public int? OrderId { get; set; }

    public string Title { get; set; } = null!;

    public string? Body { get; set; }

    public bool IsRead { get; set; }

    public DateTime CreatedAt { get; set; }

    public string Channel { get; set; } = null!;

    public string? Recipient { get; set; }

    public string DeliveryStatus { get; set; } = null!;

    public virtual Order? Order { get; set; }
}
