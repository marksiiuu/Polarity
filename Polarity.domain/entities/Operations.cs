namespace Polarity.domain.entities
{
    public static class DeliveryStatus
    {
        public const string Pending = "Pending";
        public const string InTransit = "In Transit";
        public const string Delivered = "Delivered";
        public const string Cancelled = "Cancelled";
        public static readonly string[] All = { Pending, InTransit, Delivered, Cancelled };
    }

    public static class DeliveryTypes
    {
        public const string OutboundCustomer = "Outbound Customer";
        public const string InboundProcurement = "Inbound Procurement";
        public const string BranchTransfer = "Branch Transfer";
        public static readonly string[] All = { OutboundCustomer, InboundProcurement, BranchTransfer };
    }

    public class DeliveryOrder
    {
        public int DeliveryOrderId { get; set; }
        public string DeliveryNumber { get; set; } = string.Empty;
        public string DeliveryType { get; set; } = DeliveryTypes.OutboundCustomer;
        public int? SaleId { get; set; }
        public string? SaleNumber { get; set; }
        public int? PurchaseOrderId { get; set; }
        public string? PoNumber { get; set; }
        public int? SupplierId { get; set; }
        public string? SupplierName { get; set; }
        public decimal? ExpectedTotalAmount { get; set; }
        public bool IsDelayed { get; set; }
        public decimal DelayDiscountPercent { get; set; }
        public decimal DelayDiscountAmount { get; set; }
        public int? CustomerId { get; set; }
        public string CustomerName { get; set; } = string.Empty;
        public string? ContactNumber { get; set; }
        public string DeliveryAddress { get; set; } = string.Empty;
        public string? OrderDetails { get; set; }
        public string? AssignedPersonnel { get; set; }
        public string? ReceivedBy { get; set; }
        public int? GoodsReceiptId { get; set; }
        public string? GoodsReceiptNumber { get; set; }
        public DateTime ScheduledDate { get; set; } = DateTime.UtcNow.AddDays(1);
        public DateTime? DeliveredDate { get; set; }
        public string Status { get; set; } = DeliveryStatus.Pending;
        public string? ProofOfDelivery { get; set; }
        public string? Notes { get; set; }
        public int? BranchId { get; set; }
        public int? SourceBranchId { get; set; }
        public int? TargetBranchId { get; set; }
        public int? PurchaseRequestId { get; set; }
        public int? TransferProductId { get; set; }
        public string? TransferProductName { get; set; }
        public decimal? TransferQuantity { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }

    public class Branch
    {
        public int BranchId { get; set; }
        public string BranchCode { get; set; } = string.Empty;
        public string BranchName { get; set; } = string.Empty;
        public string? Address { get; set; }
        public string? ContactNumber { get; set; }
        public string? ManagerName { get; set; }
        public bool IsHeadOffice { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }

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

