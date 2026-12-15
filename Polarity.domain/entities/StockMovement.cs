namespace Polarity.domain.entities
{
    public static class StockMovementTypes
    {
        public const string InitialStock = "Initial Stock";
        public const string Adjustment = "Adjustment";
        public const string Sale = "Sale";
        public const string SaleVoid = "Sale Void";
        public const string SaleReturn = "Sale Return";
        public const string PurchaseReceipt = "Purchase Receipt";
        public const string BranchTransferOut = "Branch Transfer Out";
        public const string BranchTransferIn = "Branch Transfer In";
    }

    /// <summary>Immutable ledger of every stock quantity change.</summary>
    public class StockMovement
    {
        public long StockMovementId { get; set; }
        public int ProductId { get; set; }
        public DateTime MovementDate { get; set; } = DateTime.UtcNow;
        public string MovementType { get; set; } = string.Empty;

        /// <summary>Signed quantity: positive = stock in, negative = stock out.</summary>
        public decimal Quantity { get; set; }

        public decimal QuantityAfter { get; set; }

        public string? ReferenceType { get; set; }
        public int? ReferenceId { get; set; }
        public string? ReferenceNumber { get; set; }
        public string? Notes { get; set; }

        public string? PerformedByUserId { get; set; }
        public string? PerformedBy { get; set; }
        public int? BranchId { get; set; }
        public decimal? UnitCost { get; set; }
        public decimal? TotalCost { get; set; }
        public decimal? CostAfter { get; set; }
    }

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

