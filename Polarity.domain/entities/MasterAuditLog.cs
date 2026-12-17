namespace Polarity.domain.entities
{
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
}

