using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class QuoteRequest
{
    public int QuoteRequestId { get; set; }

    public string FullName { get; set; } = null!;

    public string Company { get; set; } = null!;

    public string Email { get; set; } = null!;

    public string? Phone { get; set; }

    public string? Modes { get; set; }

    public string? MonthlyVolume { get; set; }

    public string? Message { get; set; }

    public string Language { get; set; } = null!;

    public string Status { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public string? PlanCode { get; set; }
}
