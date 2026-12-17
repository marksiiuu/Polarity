namespace Polarity.domain.entities
{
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

