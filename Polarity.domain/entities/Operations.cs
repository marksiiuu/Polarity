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

    public class DeliveryOrder
    {
        public int DeliveryOrderId { get; set; }
        public string DeliveryNumber { get; set; } = string.Empty;
        public int? SaleId { get; set; }
        public string? SaleNumber { get; set; }
        public int? CustomerId { get; set; }
        public string CustomerName { get; set; } = string.Empty;
        public string? ContactNumber { get; set; }
        public string DeliveryAddress { get; set; } = string.Empty;
        public string? OrderDetails { get; set; }
        public string? AssignedPersonnel { get; set; }
        public DateTime ScheduledDate { get; set; } = DateTime.UtcNow.AddDays(1);
        public DateTime? DeliveredDate { get; set; }
        public string Status { get; set; } = DeliveryStatus.Pending;
        public string? ProofOfDelivery { get; set; }
        public string? Notes { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }

    public class Branch
    {
        public int BranchId { get; set; }
        public string BranchCode { get; set; } = string.Empty;
        public string BranchName { get; set; } = string.Empty;
        public string? Address { get; set; }
        public string? ContactNumber { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}

