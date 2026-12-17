namespace Polarity.domain.entities
{
    public class BranchInventory
    {
        public int BranchInventoryId { get; set; }
        public int BranchId { get; set; }
        public int ProductId { get; set; }
        public decimal QuantityOnHand { get; set; }
        public decimal ReorderLevel { get; set; }
        public decimal AverageCost { get; set; }
        public DateTime LastUpdatedAt { get; set; } = DateTime.UtcNow;
    }
}

