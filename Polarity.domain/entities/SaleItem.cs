namespace Polarity.domain.entities
{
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
}

