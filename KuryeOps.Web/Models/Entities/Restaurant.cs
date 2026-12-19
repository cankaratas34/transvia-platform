using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class Restaurant
{
    public int RestaurantId { get; set; }

    public string Code { get; set; } = null!;

    public string RestaurantName { get; set; } = null!;

    public int MerchantId { get; set; }

    public int FoodNeighborhoodId { get; set; }

    public string Side { get; set; } = null!;

    public decimal Lat { get; set; }

    public decimal Lng { get; set; }

    public string Cuisine { get; set; } = null!;

    public int PrepMinutes { get; set; }

    public decimal MinBasket { get; set; }

    public bool IsActive { get; set; }

    public virtual FoodNeighborhood FoodNeighborhood { get; set; } = null!;

    public virtual ICollection<FoodOrder> FoodOrders { get; set; } = new List<FoodOrder>();

    public virtual ICollection<MenuItem> MenuItems { get; set; } = new List<MenuItem>();

    public virtual Merchant Merchant { get; set; } = null!;
}
