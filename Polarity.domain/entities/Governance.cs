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

    /// <summary>Immutable audit trail stored in MasterErp for SuperAdmin and platform operations.</summary>
    public class MasterAuditLog
    {
        public long MasterAuditLogId { get; set; }
        public string? UserId { get; set; }
        public string? UserName { get; set; }
        public string Action { get; set; } = string.Empty;
        public string Module { get; set; } = string.Empty;
        public string EntityType { get; set; } = string.Empty;
        public string? EntityId { get; set; }
        public string? TransactionReference { get; set; }
        public string? OldValues { get; set; }
        public string? NewValues { get; set; }
        public string? Reason { get; set; }
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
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

    /// <summary>Immutable chronological decision record inside a centralized ApprovalRequest.</summary>
    public class ApprovalHistory
    {
        public long ApprovalHistoryId { get; set; }
        public int ApprovalRequestId { get; set; }
        public int Stage { get; set; } = 1;
        public string Action { get; set; } = string.Empty;
        public string? ApproverUserId { get; set; }
        public string ApproverName { get; set; } = string.Empty;
        public string ApproverRole { get; set; } = string.Empty;
        public string PreviousStatus { get; set; } = string.Empty;
        public string NewStatus { get; set; } = string.Empty;
        public string? Remarks { get; set; }
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
        public decimal DurationHours { get; set; }
    }
}

