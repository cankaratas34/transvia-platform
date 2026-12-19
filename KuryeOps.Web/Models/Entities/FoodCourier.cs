using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class FoodCourier
{
    public int FoodCourierId { get; set; }

    public int CourierId { get; set; }

    public string Code { get; set; } = null!;

    public string Side { get; set; } = null!;

    public decimal StartLat { get; set; }

    public decimal StartLng { get; set; }

    public virtual Courier Courier { get; set; } = null!;

    public virtual ICollection<FoodOrder> FoodOrders { get; set; } = new List<FoodOrder>();
}
