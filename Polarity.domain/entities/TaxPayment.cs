namespace Polarity.domain.entities
{
    public class TaxPayment
    {
        public int TaxPaymentId { get; set; }
        public string PaymentNumber { get; set; } = string.Empty;
        public string? ClientReference { get; set; }
        public string TaxType { get; set; } = string.Empty;
        public string TaxPeriod { get; set; } = string.Empty;
        public decimal AmountPayable { get; set; }
        public decimal AmountPaid { get; set; }
        public DateTime PaymentDate { get; set; } = DateTime.UtcNow;
        public string PaymentMethod { get; set; } = PaymentMethods.Cash;
        public string? BirReferenceNumber { get; set; }
        public string? SupportingDocument { get; set; }
        public string? Notes { get; set; }
        public string RecordedByUserId { get; set; } = string.Empty;
        public string RecordedBy { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}

