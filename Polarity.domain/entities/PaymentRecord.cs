namespace Polarity.domain.entities
{
    public class PaymentRecord
    {
        public int PaymentRecordId { get; set; }
        public string PaymentNumber { get; set; } = string.Empty;
        public string? ClientReference { get; set; }
        public DateTime PaymentDate { get; set; } = DateTime.UtcNow;
        public string TargetType { get; set; } = string.Empty; // "AP" or "AR"
        public int TargetId { get; set; }
        public string TargetReference { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string PaymentMethod { get; set; } = PaymentMethods.Cash;
        public string? Reference { get; set; }
        public string? Notes { get; set; }
        public string RecordedByUserId { get; set; } = string.Empty;
        public string RecordedBy { get; set; } = string.Empty;
    }
}

