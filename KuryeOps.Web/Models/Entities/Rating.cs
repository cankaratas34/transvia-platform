using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class Rating
{
    public int RatingId { get; set; }

    public int DeliveryId { get; set; }

    public int CustomerId { get; set; }

    public int Score { get; set; }

    public string? Comment { get; set; }

    public DateTime CreatedAt { get; set; }

    public virtual Customer Customer { get; set; } = null!;

    public virtual Delivery Delivery { get; set; } = null!;
}
