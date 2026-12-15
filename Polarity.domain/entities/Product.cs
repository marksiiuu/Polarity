using System;
using System.Collections.Generic;
using System.Text;

namespace Polarity.domain.entities
{
    public class Product
    {
        public int ProductId { get; set; }

        public string ProductCode { get; set; } = string.Empty;

        public string ProductName { get; set; } = string.Empty;

        public decimal UnitPrice { get; set; }

        public bool IsActive { get; set; } = true;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        // --- POS / catalogue extensions (optional, non-breaking) ---

        /// <summary>Optional product category (FK to ProductCategory).</summary>
        public int? CategoryId { get; set; }

        /// <summary>Optional barcode (EAN/UPC). Unique when present.</summary>
        public string? Barcode { get; set; }

        /// <summary>Purchase cost per unit. Used for valuation and margins (tracks Weighted Average Cost).</summary>
        public decimal CostPrice { get; set; }

        public string CostingMethod { get; set; } = "WeightedAverage";
        public decimal AverageCost { get; set; }
        public decimal LastPurchaseCost { get; set; }
        public DateTime? LastCostUpdatedAt { get; set; }

        /// <summary>Maintained by the product image endpoints. Read-only for clients.</summary>
        public bool HasImage { get; set; }
    }

    /// <summary>Immutable historical purchase cost snapshot per Goods Receipt line item.</summary>
    public class ProductCostHistory
    {
        public long ProductCostHistoryId { get; set; }
        public int ProductId { get; set; }
        public string ProductCode { get; set; } = string.Empty;
        public string ProductName { get; set; } = string.Empty;
        public int SupplierId { get; set; }
        public string SupplierName { get; set; } = string.Empty;
        public int PurchaseOrderId { get; set; }
        public string PoNumber { get; set; } = string.Empty;
        public int GoodsReceiptId { get; set; }
        public string ReceiptNumber { get; set; } = string.Empty;
        public decimal ReceivedQuantity { get; set; }
        public decimal PurchaseUnitCost { get; set; }
        public decimal AdditionalAcquisitionCost { get; set; }
        public decimal UnitCostExVat { get; set; }
        public decimal PreviousAverageCost { get; set; }
        public decimal NewAverageCost { get; set; }
        public decimal SellingPrice { get; set; }
        public int? BranchId { get; set; }
        public DateTime RecordedAt { get; set; } = DateTime.UtcNow;
    }
}
