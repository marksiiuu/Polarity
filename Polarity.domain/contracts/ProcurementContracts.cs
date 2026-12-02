namespace Polarity.domain.contracts
{
    public class CreatePurchaseRequestDto
    {
        public DateTime? NeededByDate { get; set; }
        public string? Notes { get; set; }
        public List<PurchaseLineInput> Items { get; set; } = new();
    }

    public class CreatePurchaseOrderDto
    {
        public int SupplierId { get; set; }
        public int? PurchaseRequestId { get; set; }
        public DateTime? ExpectedDeliveryDate { get; set; }
        public string? Notes { get; set; }
        public List<PurchaseLineInput> Items { get; set; } = new();
    }

    public class PurchaseLineInput
    {
        public int ProductId { get; set; }
        public decimal Quantity { get; set; }
        public decimal UnitCost { get; set; }
    }

    public class ReceiveGoodsDto
    {
        public string ClientReference { get; set; } = string.Empty;
        public string? DeliveryNoteNumber { get; set; }
        public string? Notes { get; set; }
        public List<ReceiveLineInput> Items { get; set; } = new();
    }

    public class ReceiveLineInput
    {
        public int PurchaseOrderItemId { get; set; }
        public decimal QuantityReceived { get; set; }
    }

    public class PurchaseOrderDetailDto
    {
        public Polarity.domain.entities.PurchaseOrder Order { get; set; } = new();
        public List<Polarity.domain.entities.GoodsReceipt> Receipts { get; set; } = new();
    }
}

