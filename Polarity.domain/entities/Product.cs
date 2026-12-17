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
}
