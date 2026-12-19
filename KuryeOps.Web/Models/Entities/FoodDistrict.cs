using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class FoodDistrict
{
    public int FoodDistrictId { get; set; }

    public string Side { get; set; } = null!;

    public string DistrictName { get; set; } = null!;

    public decimal Lat { get; set; }

    public decimal Lng { get; set; }

    public virtual ICollection<FoodNeighborhood> FoodNeighborhoods { get; set; } = new List<FoodNeighborhood>();
}
