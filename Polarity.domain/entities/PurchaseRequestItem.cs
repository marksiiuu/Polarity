namespace Polarity.domain.entities
{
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
}

