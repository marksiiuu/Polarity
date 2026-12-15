namespace Polarity.domain.entities
{
    public static class SaleStatus
    {
        public const string Completed = "Completed";
        public const string PartiallyReturned = "Partially Returned";
        public const string Returned = "Returned";
        public const string Voided = "Voided";
    }

    public static class PaymentMethods
    {
        public const string Cash = "Cash";
        public const string Card = "Card";
        public const string EWallet = "E-wallet";
        public const string BankTransfer = "Bank Transfer";
        public const string Credit = "Credit";

        public static readonly string[] All = { Cash, Card, EWallet, BankTransfer, Credit };
    }

    public static class TaxClassifications
    {
        public const string Vatable = "VATable";
        public const string VatExempt = "VAT-Exempt";
        public const string ZeroRated = "Zero-Rated";

        public static readonly string[] All = { Vatable, VatExempt, ZeroRated };
    }

    public static class VatRegistrationStatuses
    {
        public const string VatRegistered = "VAT-Registered";
        public const string NonVat = "Non-VAT";

        public static readonly string[] All = { VatRegistered, NonVat };
    }

    public class Sale
    {
        public int SaleId { get; set; }

        /// <summary>Human readable receipt number, e.g. INV-20261202-000015.</summary>
        public string SaleNumber { get; set; } = string.Empty;

        /// <summary>Client-generated idempotency key; prevents duplicate sales on retry.</summary>
        public string? ClientReference { get; set; }

        public DateTime SaleDate { get; set; } = DateTime.UtcNow;

        public int? CustomerId { get; set; }
        public string? CustomerName { get; set; }

        public decimal Subtotal { get; set; }
        public decimal DiscountAmount { get; set; }
        public decimal TaxRate { get; set; }
        public decimal TaxAmount { get; set; }
        public decimal Total { get; set; }
        public string TaxClassification { get; set; } = TaxClassifications.Vatable;
        public bool IsTaxInclusive { get; set; }

        public string PaymentMethod { get; set; } = PaymentMethods.Cash;
        public string? PaymentReference { get; set; }
        public decimal AmountReceived { get; set; }
        public decimal ChangeAmount { get; set; }

        /// <summary>Sum of refunds issued through returns.</summary>
        public decimal RefundedAmount { get; set; }

        public string Status { get; set; } = SaleStatus.Completed;

        public string CashierUserId { get; set; } = string.Empty;
        public string CashierName { get; set; } = string.Empty;

        public DateTime? VoidedAt { get; set; }
        public string? VoidedBy { get; set; }
        public string? VoidReason { get; set; }

        public string? Notes { get; set; }
        public int? BranchId { get; set; }

        public List<SaleItem> Items { get; set; } = new();
    }

    public class SaleItem
    {
        public int SaleItemId { get; set; }
        public int SaleId { get; set; }
        public int ProductId { get; set; }

        // Snapshot of product data at time of sale
        public string ProductCode { get; set; } = string.Empty;
        public string ProductName { get; set; } = string.Empty;
        public decimal UnitPrice { get; set; }
        public decimal UnitCost { get; set; }

        public decimal Quantity { get; set; }
        public decimal LineTotal { get; set; }
        public decimal ReturnedQuantity { get; set; }
    }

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

    public class SaleReturnItem
    {
        public int SaleReturnItemId { get; set; }
        public int SaleReturnId { get; set; }
        public int SaleItemId { get; set; }
        public int ProductId { get; set; }
        public decimal Quantity { get; set; }
        public decimal RefundAmount { get; set; }

        /// <summary>True if the item was put back into sellable stock.</summary>
        public bool Restocked { get; set; }
    }
}

