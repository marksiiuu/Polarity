namespace Polarity.domain.entities
{
    /// <summary>Immutable historical purchase cost snapshot per Goods Receipt line item.</summary>
    public class ProductCostHistory
    {
        public long ProductCostHistoryId { get; set; }
        public int ProductId { get; set; }
        public string ProductCode { get; set; } = string.Empty;
        public string ProductName { get; set; } = string.Empty;
        public int SupplierId { get; set; }
        public string SupplierName { get; set; } = string.Empty;
        public int PurchaseOrderId { get; set; }
        public string PoNumber { get; set; } = string.Empty;
        public int GoodsReceiptId { get; set; }
        public string ReceiptNumber { get; set; } = string.Empty;
        public decimal ReceivedQuantity { get; set; }
        public decimal PurchaseUnitCost { get; set; }
        public decimal AdditionalAcquisitionCost { get; set; }
        public decimal UnitCostExVat { get; set; }
        public decimal PreviousAverageCost { get; set; }
        public decimal NewAverageCost { get; set; }
        public decimal SellingPrice { get; set; }
        public int? BranchId { get; set; }
        public DateTime RecordedAt { get; set; } = DateTime.UtcNow;
    }
}

