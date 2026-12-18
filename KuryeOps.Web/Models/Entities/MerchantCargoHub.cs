using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class MerchantCargoHub
{
    public int MerchantCargoHubId { get; set; }

    public int MerchantId { get; set; }

    public int CargoHubId { get; set; }

    public DateTime ContractedAt { get; set; }

    public virtual CargoHub CargoHub { get; set; } = null!;

    public virtual Merchant Merchant { get; set; } = null!;
}
