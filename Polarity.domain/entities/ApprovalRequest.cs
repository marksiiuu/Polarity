namespace Polarity.domain.entities
{
    public static class ApprovalStatuses
    {
        public const string Draft = "Draft";
        public const string Pending = "Pending";
        public const string UnderReview = "Under Review";
        public const string Approved = "Approved";
        public const string Rejected = "Rejected";
        public const string ReturnedForCorrection = "Returned for Correction";
        public const string Cancelled = "Cancelled";
        public const string Completed = "Completed";

        public static readonly string[] All =
        {
            Draft, Pending, UnderReview, Approved, Rejected, ReturnedForCorrection, Cancelled, Completed
        };
    }

    /// <summary>Centralized workflow state for any ERP document requiring approval.</summary>
    public class ApprovalRequest
    {
        public int ApprovalRequestId { get; set; }
        public string Module { get; set; } = string.Empty;
        public string EntityType { get; set; } = string.Empty;
        public string EntityId { get; set; } = string.Empty;
        public string TransactionReference { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;

        public int CurrentStage { get; set; } = 1;
        public int TotalStages { get; set; } = 1;
        public string Status { get; set; } = ApprovalStatuses.Pending;
        public string CurrentResponsibleRole { get; set; } = "Manager";
        public string? CurrentResponsibleUserId { get; set; }

        public string RequestedByUserId { get; set; } = string.Empty;
        public string RequestedBy { get; set; } = string.Empty;
        public DateTime SubmittedAt { get; set; } = DateTime.UtcNow;
        public DateTime? DueAt { get; set; }

        public string? LastActionByUserId { get; set; }
        public string? LastActionBy { get; set; }
        public DateTime? LastActionAt { get; set; }
        public string? Remarks { get; set; }
        public int? BranchId { get; set; }

        public List<ApprovalHistory> History { get; set; } = new();
    }
}

