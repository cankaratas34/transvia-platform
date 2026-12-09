using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class Invoice
{
    public int InvoiceId { get; set; }

    public int OrderId { get; set; }

    public string InvoiceNo { get; set; } = null!;

    public DateOnly IssueDate { get; set; }

    public decimal Subtotal { get; set; }

    public decimal TaxAmount { get; set; }

    public decimal Total { get; set; }

    public virtual Order Order { get; set; } = null!;
}
