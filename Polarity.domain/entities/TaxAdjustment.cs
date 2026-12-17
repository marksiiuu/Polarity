namespace Polarity.domain.entities
{
    public class TaxAdjustment
    {
        public int TaxAdjustmentId { get; set; }
        public string AdjustmentNumber { get; set; } = string.Empty;
        public DateTime AdjustmentDate { get; set; } = DateTime.UtcNow;
        public string TaxPeriod { get; set; } = string.Empty;
        public string AdjustmentType { get; set; } = string.Empty;
        public decimal SignedAmount { get; set; }
        public string Reason { get; set; } = string.Empty;
        public string? Reference { get; set; }
        public string RecordedByUserId { get; set; } = string.Empty;
        public string RecordedBy { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}

