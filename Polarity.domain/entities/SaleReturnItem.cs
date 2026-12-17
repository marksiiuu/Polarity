namespace Polarity.domain.entities
{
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

