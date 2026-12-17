namespace Polarity.domain.entities
{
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
}

