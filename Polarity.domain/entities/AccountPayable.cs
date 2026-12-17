namespace Polarity.domain.entities
{
    public static class BalanceStatus
    {
        public const string Unpaid = "Unpaid";
        public const string Partial = "Partial";
        public const string Paid = "Paid";
        public const string Overdue = "Overdue";
    }

    public class AccountPayable
    {
        public int AccountPayableId { get; set; }
        public string ReferenceNumber { get; set; } = string.Empty;
        public int? SupplierId { get; set; }
        public string SupplierName { get; set; } = string.Empty;
        public int? GoodsReceiptId { get; set; }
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

