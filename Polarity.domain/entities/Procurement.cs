namespace Polarity.domain.entities
{
    public static class PurchaseRequestStatus
    {
        public const string Pending = "Pending";
        public const string Approved = "Approved";
        public const string Rejected = "Rejected";
        public const string Returned = "Returned for Correction";
        public const string Converted = "Converted to PO";
    }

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

    public class PurchaseRequest
    {
        public int PurchaseRequestId { get; set; }
        public string RequestNumber { get; set; } = string.Empty;
        public DateTime RequestDate { get; set; } = DateTime.UtcNow;
        public string RequestedByUserId { get; set; } = string.Empty;
        public string RequestedBy { get; set; } = string.Empty;
        public DateTime? NeededByDate { get; set; }
        public string Status { get; set; } = PurchaseRequestStatus.Pending;
        public string? Notes { get; set; }
        public int? ConvertedPurchaseOrderId { get; set; }
        public int? BranchId { get; set; }
        public DateTime? SubmittedAt { get; set; }
        public DateTime? DueAt { get; set; }
        public string? ApprovedBy { get; set; }
        public DateTime? ApprovedAt { get; set; }
        public string? RejectedBy { get; set; }
        public DateTime? RejectedAt { get; set; }
        public string? RejectionReason { get; set; }
        public string? Remarks { get; set; }
        public List<PurchaseRequestItem> Items { get; set; } = new();
    }

    public class PurchaseRequestItem
    {
        public int PurchaseRequestItemId { get; set; }
        public int PurchaseRequestId { get; set; }
        public int ProductId { get; set; }
        public string ProductCode { get; set; } = string.Empty;
        public string ProductName { get; set; } = string.Empty;
        public decimal Quantity { get; set; }
        public decimal EstimatedUnitCost { get; set; }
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

    public class PurchaseOrderItem
    {
        public int PurchaseOrderItemId { get; set; }
        public int PurchaseOrderId { get; set; }
        public int ProductId { get; set; }
        public string ProductCode { get; set; } = string.Empty;
        public string ProductName { get; set; } = string.Empty;
        public decimal OrderedQuantity { get; set; }
        public decimal ReceivedQuantity { get; set; }
        public decimal BaselineUnitCost { get; set; }
        public decimal UnitCost { get; set; }
        public decimal AdditionalAcquisitionCost { get; set; }
        public decimal LineTotal { get; set; }
    }

    public class GoodsReceipt
    {
        public int GoodsReceiptId { get; set; }
        public string ReceiptNumber { get; set; } = string.Empty;

        /// <summary>Client-generated idempotency key to prevent duplicate receiving.</summary>
        public string? ClientReference { get; set; }

        public int PurchaseOrderId { get; set; }
        public string PoNumber { get; set; } = string.Empty;
        public int SupplierId { get; set; }
        public string SupplierName { get; set; } = string.Empty;
        public int? DeliveryOrderId { get; set; }
        public string? DeliveryNumber { get; set; }

        public DateTime ReceivedDate { get; set; } = DateTime.UtcNow;
        public decimal TotalCost { get; set; }
        public bool IsDelayed { get; set; }
        public decimal DelayDiscountPercent { get; set; }
        public decimal DelayDiscountAmount { get; set; }
        public string TaxClassification { get; set; } = TaxClassifications.Vatable;
        public bool IsTaxInclusive { get; set; }
        public decimal VatRate { get; set; }
        public decimal InputVatAmount { get; set; }
        public string? DeliveryNoteNumber { get; set; }
        public string? Notes { get; set; }

        public string ReceivedByUserId { get; set; } = string.Empty;
        public string ReceivedBy { get; set; } = string.Empty;
        public int? BranchId { get; set; }

        public List<GoodsReceiptItem> Items { get; set; } = new();
    }

    public class GoodsReceiptItem
    {
        public int GoodsReceiptItemId { get; set; }
        public int GoodsReceiptId { get; set; }
        public int PurchaseOrderItemId { get; set; }
        public int ProductId { get; set; }
        public string ProductCode { get; set; } = string.Empty;
        public string ProductName { get; set; } = string.Empty;
        public decimal QuantityReceived { get; set; }
        public decimal UnitCost { get; set; }
        public decimal UnitCostExVat { get; set; }
        public decimal AdditionalAcquisitionCost { get; set; }
        public decimal PreviousAverageCost { get; set; }
        public decimal NewAverageCost { get; set; }
        public decimal LineTotal { get; set; }
    }
}

