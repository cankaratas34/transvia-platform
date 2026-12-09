using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class Shift
{
    public int ShiftId { get; set; }

    public string ShiftName { get; set; } = null!;

    public TimeOnly StartTime { get; set; }

    public TimeOnly EndTime { get; set; }

    public virtual ICollection<CourierShift> CourierShifts { get; set; } = new List<CourierShift>();
}
