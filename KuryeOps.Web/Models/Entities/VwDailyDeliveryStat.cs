using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class VwDailyDeliveryStat
{
    public DateOnly? StatDate { get; set; }

    public int? TotalOrders { get; set; }

    public int? DeliveredCount { get; set; }

    public int? FailedCount { get; set; }

    public int? OnTimeCount { get; set; }
}
