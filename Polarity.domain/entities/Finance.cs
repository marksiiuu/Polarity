namespace Polarity.domain.entities
{
    public static class BalanceStatus
    {
        public const string Unpaid = "Unpaid";
        public const string Partial = "Partial";
        public const string Paid = "Paid";
        public const string Overdue = "Overdue";
    }

    public class ExpenseCategory
    {
        public int ExpenseCategoryId { get; set; }
        public string CategoryName { get; set; } = string.Empty;
        public string CategoryType { get; set; } = "Expense"; // Income or Expense
        public bool IsOperating { get; set; } = true;
        public bool IsSystem { get; set; }
        public string? Description { get; set; }
        public bool IsActive { get; set; } = true;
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

    public class TaxConfiguration
    {
        public int TaxConfigurationId { get; set; }
        public string VatRegistrationStatus { get; set; } = VatRegistrationStatuses.VatRegistered;
        public decimal VatRatePercent { get; set; } = 12m;
        public decimal CorporateTaxRatePercent { get; set; } = 20m;
        public bool DefaultIsTaxInclusive { get; set; } = true;
        public string DefaultTaxClassification { get; set; } = TaxClassifications.Vatable;
        public string? TinNumber { get; set; }
        public DateTime EffectiveFrom { get; set; } = DateTime.UtcNow;
        public bool IsActive { get; set; } = true;
        public string UpdatedBy { get; set; } = "System";
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public string? Notes { get; set; }
    }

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

    /// <summary>Configurable percentage weight for allocating shared / head-office expenses across branches.</summary>
    public class BranchExpenseAllocationRule
    {
        public int BranchExpenseAllocationRuleId { get; set; }
        public int BranchId { get; set; }
        public string BranchName { get; set; } = string.Empty;
        public decimal AllocationPercent { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}

