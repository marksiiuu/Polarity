namespace Polarity.domain.entities
{
    public static class FinancialTransactionTypes
    {
        public const string Income = "Income";
        public const string Expense = "Expense";
    }

    /// <summary>
    /// General ledger entry. Created automatically by sales (income), voids/returns
    /// (negative income) and, later, purchases/expenses. (SourceType, SourceId) is
    /// unique so the same business event can never be posted twice.
    /// </summary>
    public class FinancialTransaction
    {
        public long FinancialTransactionId { get; set; }
        public DateTime TransactionDate { get; set; } = DateTime.UtcNow;
        public string TransactionType { get; set; } = FinancialTransactionTypes.Income;
        public string Category { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string? PaymentMethod { get; set; }

        public string SourceType { get; set; } = string.Empty;
        public int SourceId { get; set; }
        public string? Reference { get; set; }
        public string? Description { get; set; }

        public string? CreatedByUserId { get; set; }
        public string? CreatedBy { get; set; }
        public int? BranchId { get; set; }
        public int? CategoryId { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}

