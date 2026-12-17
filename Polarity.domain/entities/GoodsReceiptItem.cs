namespace Polarity.domain.entities
{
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

