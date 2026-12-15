namespace Polarity.domain.contracts
{
    public class CloudBackupStatusDto
    {
        public bool IsLocalPrimary { get; set; }
        public string PrimaryServer { get; set; } = string.Empty;
        public string PrimaryDatabase { get; set; } = string.Empty;
        public bool HasCloudTarget { get; set; }
        public string? CloudServer { get; set; }
        public string? CloudDatabase { get; set; }
        public bool? CloudReachable { get; set; }
        public DateTime? LastSyncedAtUtc { get; set; }
        public string? LastSyncedSummary { get; set; }
    }

    public class CloudBackupSyncResultDto
    {
        public string Direction { get; set; } = string.Empty; // LocalToCloud | CloudToLocal
        public string SourceDatabase { get; set; } = string.Empty;
        public string TargetDatabase { get; set; } = string.Empty;
        public int TablesSynced { get; set; }
        public long RowsCopied { get; set; }
        public DateTime SyncedAtUtc { get; set; }
        public string Message { get; set; } = string.Empty;
    }
}
