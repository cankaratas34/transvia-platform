using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class OrderStatus
{
    public int OrderStatusId { get; set; }

    public string Code { get; set; } = null!;

    public string StatusName { get; set; } = null!;

    public int SortOrder { get; set; }

    public bool IsFinal { get; set; }

    public virtual ICollection<OrderStatusTransition> OrderStatusTransitionFromStatuses { get; set; } = new List<OrderStatusTransition>();

    public virtual ICollection<OrderStatusTransition> OrderStatusTransitionToStatuses { get; set; } = new List<OrderStatusTransition>();

    public virtual ICollection<Order> Orders { get; set; } = new List<Order>();
}
