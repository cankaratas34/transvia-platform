using System;
using System.Collections.Generic;

namespace KuryeOps.Web.Models.Entities;

public partial class CourierDocument
{
    public int CourierDocumentId { get; set; }

    public int CourierId { get; set; }

    public string DocumentType { get; set; } = null!;

    public string? DocumentNo { get; set; }

    public DateOnly? ExpiryDate { get; set; }

    public string Status { get; set; } = null!;

    public string? StoredFileName { get; set; }

    public string? OriginalFileName { get; set; }

    public string? ContentType { get; set; }

    public int? FileSizeBytes { get; set; }

    public DateTime? UploadedAt { get; set; }

    public virtual Courier Courier { get; set; } = null!;
}
