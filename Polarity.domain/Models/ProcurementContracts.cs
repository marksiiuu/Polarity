namespace Polarity.domain.contracts
{
    public class CreatePurchaseRequestDto
    {
        public DateTime? NeededByDate { get; set; }
        public int? BranchId { get; set; }
        public string? Notes { get; set; }
        public List<PurchaseLineInput> Items { get; set; } = new();
    }

    public class CreatePurchaseOrderDto
    {
        public int SupplierId { get; set; }
        public int? PurchaseRequestId { get; set; }
        public DateTime? ExpectedDeliveryDate { get; set; }
        public int? BranchId { get; set; }
        public string TaxClassification { get; set; } = Polarity.domain.entities.TaxClassifications.Vatable;
        public bool IsTaxInclusive { get; set; }
        public decimal? VatRate { get; set; }
        public string PaymentMethod { get; set; } = Polarity.domain.entities.PaymentMethods.Cash;
        public string? Notes { get; set; }
        public List<PurchaseLineInput> Items { get; set; } = new();
    }

    public class PurchaseLineInput
    {
        public int ProductId { get; set; }
        public decimal Quantity { get; set; }
        public decimal UnitCost { get; set; }
        public decimal AdditionalAcquisitionCost { get; set; }
    }

    public class ApprovePurchaseOrderDto
    {
        public DateTime? RevisedExpectedDeliveryDate { get; set; }
        public bool IsDelayed { get; set; }
        public decimal DelayDiscountPercent { get; set; }
        public string? DelayReason { get; set; }
        public string? AssignedPersonnel { get; set; }
    }

    public class ApprovePurchaseOrderResultDto
    {
        public Polarity.domain.entities.PurchaseOrder Order { get; set; } = new();
        public Polarity.domain.entities.DeliveryOrder Delivery { get; set; } = new();
        public decimal PriceVarianceAmount { get; set; }
        public bool HasPriceChange => PriceVarianceAmount != 0m;
        public bool IsDelayed { get; set; }
        public decimal DelayDiscountAmount { get; set; }
        public string Message { get; set; } = string.Empty;
    }

    public class ReceiveGoodsDto
    {
        public string ClientReference { get; set; } = string.Empty;
        public string? ReceivedBy { get; set; }
        public string? DeliveryNoteNumber { get; set; }
        public string? Notes { get; set; }
        public bool? MarkDelayedOnArrival { get; set; }
        public decimal? DelayDiscountPercent { get; set; }
        public string? DelayReason { get; set; }
        public int? BranchId { get; set; }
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
        public Polarity.domain.entities.DeliveryOrder? Delivery { get; set; }
    }

    public class DeliveryDetailDto
    {
        public Polarity.domain.entities.DeliveryOrder Delivery { get; set; } = new();
        public PurchaseOrderDetailDto? PurchaseOrderDetail { get; set; }
    }

    public class DeliveryReceiveResultDto
    {
        public Polarity.domain.entities.DeliveryOrder Delivery { get; set; } = new();
        public Polarity.domain.entities.GoodsReceipt Receipt { get; set; } = new();
        public Polarity.domain.entities.PurchaseOrder Order { get; set; } = new();
        public string Message { get; set; } = string.Empty;
    }

    public class ReceiveBranchTransferDto
    {
        public string? ReceivedBy { get; set; }
        public string? ProofOfDelivery { get; set; }
        public string? Notes { get; set; }
    }

    public class SupplyBranchFromSupplierDto
    {
        public int SupplierId { get; set; }
        public int ProductId { get; set; }
        public int ToBranchId { get; set; }
        public decimal Quantity { get; set; }
        public decimal UnitCost { get; set; }
        public decimal AdditionalAcquisitionCost { get; set; }
        public string TaxClassification { get; set; } = Polarity.domain.entities.TaxClassifications.Vatable;
        public bool IsTaxInclusive { get; set; }
        public decimal? VatRate { get; set; }
        public bool ReceiveImmediately { get; set; } = true;
        public bool CreatePayable { get; set; } = true;
        public string? PaymentTerms { get; set; }
        public DateTime? ExpectedDeliveryDate { get; set; }
        public string? AssignedPersonnel { get; set; }
        public string? Notes { get; set; }
    }

    public class SupplyBranchResultDto
    {
        public Polarity.domain.entities.PurchaseOrder Order { get; set; } = new();
        public Polarity.domain.entities.DeliveryOrder? Delivery { get; set; }
        public Polarity.domain.entities.GoodsReceipt? Receipt { get; set; }
        public string Message { get; set; } = string.Empty;
    }
}

