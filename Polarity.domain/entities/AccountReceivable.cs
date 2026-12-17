namespace Polarity.domain.entities
{
    public class AccountReceivable
    {
        public int AccountReceivableId { get; set; }
        public string ReferenceNumber { get; set; } = string.Empty;
        public int? CustomerId { get; set; }
        public string CustomerName { get; set; } = string.Empty;
        public int? SaleId { get; set; }
        public int? BranchId { get; set; }
        public DateTime IssueDate { get; set; } = DateTime.UtcNow;
        public DateTime DueDate { get; set; } = DateTime.UtcNow.AddDays(30);
        public string? PaymentTerms { get; set; }
        public decimal TotalAmount { get; set; }
        public decimal PaidAmount { get; set; }
        public string Status { get; set; } = BalanceStatus.Unpaid;
        public string? Notes { get; set; }
    }
}

