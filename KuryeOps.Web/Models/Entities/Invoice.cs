using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class Invoice
{
    public int InvoiceId { get; set; }

    public int? OrderId { get; set; }

    public string InvoiceNo { get; set; } = null!;

    public DateOnly IssueDate { get; set; }

    public decimal Subtotal { get; set; }

    public decimal TaxAmount { get; set; }

    public decimal Total { get; set; }

    public int? MerchantId { get; set; }

    public DateOnly? PeriodStart { get; set; }

    public string Currency { get; set; } = null!;

    public virtual Merchant? Merchant { get; set; }

    public virtual Order? Order { get; set; }
}
