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
}

