namespace Polarity.domain.entities
{
    /// <summary>Audit trail of important business operations within a tenant.</summary>
    public class AuditLog
    {
        public long AuditLogId { get; set; }
        public DateTime Timestamp { get; set; } = DateTime.UtcNow;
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
        public int? BranchId { get; set; }
        public string? Details { get; set; }
    }
}

