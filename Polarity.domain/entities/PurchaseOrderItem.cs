namespace Polarity.domain.entities
{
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
}

