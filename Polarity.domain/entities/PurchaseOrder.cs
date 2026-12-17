namespace Polarity.domain.entities
{
    public static class PurchaseOrderStatus
    {
        public const string PendingApproval = "Pending";
        public const string Approved = "Approved";
        public const string PartiallyReceived = "Partially Received";
        public const string Received = "Received";
        public const string Cancelled = "Cancelled";
        public const string Rejected = "Rejected";
        public const string Returned = "Returned for Correction";
    }

    public class PurchaseOrder
    {
        public int PurchaseOrderId { get; set; }
        public string PoNumber { get; set; } = string.Empty;
        public DateTime OrderDate { get; set; } = DateTime.UtcNow;
        public DateTime? ExpectedDeliveryDate { get; set; }

        public int SupplierId { get; set; }
        public string SupplierName { get; set; } = string.Empty;
        public int? PurchaseRequestId { get; set; }

        public decimal TotalAmount { get; set; }
        public decimal BaselineTotalAmount { get; set; }
        public decimal PriceVarianceAmount { get; set; }
        public bool IsDelayed { get; set; }
        public decimal DelayDiscountPercent { get; set; }
        public decimal DelayDiscountAmount { get; set; }
        public string? DelayReason { get; set; }
        public int? LinkedDeliveryOrderId { get; set; }
        public string? LinkedDeliveryNumber { get; set; }
        public string TaxClassification { get; set; } = TaxClassifications.Vatable;
        public bool IsTaxInclusive { get; set; }
        public decimal VatRate { get; set; }
        public decimal InputVatAmount { get; set; }
        public string PaymentMethod { get; set; } = PaymentMethods.Cash;
        public string Status { get; set; } = PurchaseOrderStatus.PendingApproval;

        public string CreatedByUserId { get; set; } = string.Empty;
        public string CreatedBy { get; set; } = string.Empty;

        public DateTime? ApprovedAt { get; set; }
        public string? ApprovedBy { get; set; }
        public int? BranchId { get; set; }
        public DateTime? SubmittedAt { get; set; }
        public DateTime? DueAt { get; set; }
        public string? RejectionReason { get; set; }
        public string? Notes { get; set; }

        public List<PurchaseOrderItem> Items { get; set; } = new();
    }
}

