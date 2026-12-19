using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class FoodOrderItem
{
    public int FoodOrderItemId { get; set; }

    public int FoodOrderId { get; set; }

    public string ItemName { get; set; } = null!;

    public int Quantity { get; set; }

    public decimal UnitPrice { get; set; }

    public virtual FoodOrder FoodOrder { get; set; } = null!;
}
