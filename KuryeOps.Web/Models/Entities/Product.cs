using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class Product
{
    public int ProductId { get; set; }

    public int MerchantId { get; set; }

    public int ProductCategoryId { get; set; }

    public string ProductName { get; set; } = null!;

    public string Sku { get; set; } = null!;

    public decimal Price { get; set; }

    public decimal WeightKg { get; set; }

    public int StockQty { get; set; }

    public bool IsActive { get; set; }

    public virtual ICollection<CartItem> CartItems { get; set; } = new List<CartItem>();

    public virtual Merchant Merchant { get; set; } = null!;

    public virtual ICollection<OrderItem> OrderItems { get; set; } = new List<OrderItem>();

    public virtual ProductCategory ProductCategory { get; set; } = null!;
}
