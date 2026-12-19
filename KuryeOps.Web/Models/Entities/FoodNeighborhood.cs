using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class FoodNeighborhood
{
    public int FoodNeighborhoodId { get; set; }

    public int FoodDistrictId { get; set; }

    public string NeighborhoodName { get; set; } = null!;

    public decimal Lat { get; set; }

    public decimal Lng { get; set; }

    public virtual ICollection<FoodCustomer> FoodCustomers { get; set; } = new List<FoodCustomer>();

    public virtual FoodDistrict FoodDistrict { get; set; } = null!;

    public virtual ICollection<FoodOrder> FoodOrders { get; set; } = new List<FoodOrder>();

    public virtual ICollection<Restaurant> Restaurants { get; set; } = new List<Restaurant>();
}
