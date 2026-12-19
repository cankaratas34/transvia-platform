using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class MenuItem
{
    public int MenuItemId { get; set; }

    public int RestaurantId { get; set; }

    public string ItemName { get; set; } = null!;

    public decimal Price { get; set; }

    public bool IsActive { get; set; }

    public virtual Restaurant Restaurant { get; set; } = null!;
}
