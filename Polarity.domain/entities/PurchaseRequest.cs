namespace Polarity.domain.entities
{
    public static class PurchaseRequestStatus
    {
        public const string Pending = "Pending";
        public const string Approved = "Approved";
        public const string Rejected = "Rejected";
        public const string Returned = "Returned for Correction";
        public const string Converted = "Converted to PO";
    }

    public class PurchaseRequest
    {
        public int PurchaseRequestId { get; set; }
        public string RequestNumber { get; set; } = string.Empty;
        public DateTime RequestDate { get; set; } = DateTime.UtcNow;
        public string RequestedByUserId { get; set; } = string.Empty;
        public string RequestedBy { get; set; } = string.Empty;
        public DateTime? NeededByDate { get; set; }
        public string Status { get; set; } = PurchaseRequestStatus.Pending;
        public string? Notes { get; set; }
        public int? ConvertedPurchaseOrderId { get; set; }
        public int? BranchId { get; set; }
        public DateTime? SubmittedAt { get; set; }
        public DateTime? DueAt { get; set; }
        public string? ApprovedBy { get; set; }
        public DateTime? ApprovedAt { get; set; }
        public string? RejectedBy { get; set; }
        public DateTime? RejectedAt { get; set; }
        public string? RejectionReason { get; set; }
        public string? Remarks { get; set; }
        public List<PurchaseRequestItem> Items { get; set; } = new();
    }
}

