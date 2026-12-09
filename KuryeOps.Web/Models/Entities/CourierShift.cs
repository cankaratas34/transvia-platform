using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class CourierShift
{
    public int CourierShiftId { get; set; }

    public int CourierId { get; set; }

    public int ShiftId { get; set; }

    public DateOnly ShiftDate { get; set; }

    public virtual Courier Courier { get; set; } = null!;

    public virtual Shift Shift { get; set; } = null!;
}
