namespace Polarity.domain.entities
{
    public class SaleReturn
    {
        public int SaleReturnId { get; set; }
        public string ReturnNumber { get; set; } = string.Empty;
        public int SaleId { get; set; }
        public DateTime ReturnDate { get; set; } = DateTime.UtcNow;
        public string Reason { get; set; } = string.Empty;
        public decimal RefundAmount { get; set; }
        public string ProcessedByUserId { get; set; } = string.Empty;
        public string ProcessedBy { get; set; } = string.Empty;

        public List<SaleReturnItem> Items { get; set; } = new();
    }
}

