using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class FoodCustomer
{
    public int FoodCustomerId { get; set; }

    public string Email { get; set; } = null!;

    public string FullName { get; set; } = null!;

    public string Phone { get; set; } = null!;

    public int FoodNeighborhoodId { get; set; }

    public string AddressLine { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public virtual FoodNeighborhood FoodNeighborhood { get; set; } = null!;

    public virtual ICollection<FoodOrder> FoodOrders { get; set; } = new List<FoodOrder>();
}
