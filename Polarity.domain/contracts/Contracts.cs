using Polarity.domain.entities;

namespace Polarity.domain.contracts
{
    // ---------------- POS ----------------

    public class CreateSaleRequest
    {
        /// <summary>Client-generated GUID. Re-sending the same value returns the original sale.</summary>
        public string ClientReference { get; set; } = string.Empty;

        public int? CustomerId { get; set; }
        public string? CustomerName { get; set; }

        public List<CreateSaleItemRequest> Items { get; set; } = new();

        /// <summary>Whole-order discount in currency.</summary>
        public decimal DiscountAmount { get; set; }

        /// <summary>Tax rate in percent (e.g. 12 for 12% VAT).</summary>
        public decimal TaxRate { get; set; }

        /// <summary>True when item prices already include VAT; tax is extracted instead of added on top.</summary>
        public bool IsTaxInclusive { get; set; }

        /// <summary>VAT classification: VATable, VAT-Exempt, or Zero-Rated.</summary>
        public string TaxClassification { get; set; } = TaxClassifications.Vatable;

        public string PaymentMethod { get; set; } = PaymentMethods.Cash;
        public string? PaymentReference { get; set; }
        public decimal AmountReceived { get; set; }
        public string? Notes { get; set; }
    }

    public class CreateSaleItemRequest
    {
        public int ProductId { get; set; }
        public decimal Quantity { get; set; }
    }

    public class VoidSaleRequest
    {
        public string Reason { get; set; } = string.Empty;
    }

    public class CreateReturnRequest
    {
        public string Reason { get; set; } = string.Empty;
        public List<CreateReturnItemRequest> Items { get; set; } = new();
    }

    public class CreateReturnItemRequest
    {
        public int SaleItemId { get; set; }
        public decimal Quantity { get; set; }

        /// <summary>False for damaged goods that should not return to sellable stock.</summary>
        public bool Restock { get; set; } = true;
    }

    public class SaleSummaryDto
    {
        public int SaleId { get; set; }
        public string SaleNumber { get; set; } = string.Empty;
        public DateTime SaleDate { get; set; }
        public string? CustomerName { get; set; }
        public int ItemCount { get; set; }
        public decimal Total { get; set; }
        public decimal RefundedAmount { get; set; }
        public string PaymentMethod { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string CashierName { get; set; } = string.Empty;
        public string TaxClassification { get; set; } = TaxClassifications.Vatable;
        public decimal TaxAmount { get; set; }
        public bool IsTaxInclusive { get; set; }
    }

    public class SaleDetailDto
    {
        public Sale Sale { get; set; } = new();
        public List<SaleReturn> Returns { get; set; } = new();
    }

    public class PosProductDto
    {
        public int ProductId { get; set; }
        public string ProductCode { get; set; } = string.Empty;
        public string ProductName { get; set; } = string.Empty;
        public string? Barcode { get; set; }
        public int? CategoryId { get; set; }
        public string? CategoryName { get; set; }
        public decimal UnitPrice { get; set; }
        public decimal QuantityOnHand { get; set; }
        public bool HasImage { get; set; }
    }

    // ---------------- Inventory ----------------

    public class StockAdjustmentRequest
    {
        /// <summary>Signed change: positive adds stock, negative removes stock.</summary>
        public decimal QuantityChange { get; set; }
        public string Reason { get; set; } = string.Empty;
    }

    // ---------------- Dashboard ----------------

    public class DashboardDto
    {
        public decimal TotalSalesToday { get; set; }
        public int TransactionsToday { get; set; }
        public decimal TotalRevenue { get; set; }
        public decimal RevenueThisMonth { get; set; }
        public int TotalSalesCount { get; set; }
        public int TotalProducts { get; set; }
        public int ActiveProducts { get; set; }
        public int LowStockItems { get; set; }
        public decimal InventoryValue { get; set; }

        /// <summary>Null until the corresponding module exists in this tenant.</summary>
        public int? TotalEmployees { get; set; }
        public int? PendingOrders { get; set; }
        public int? PendingDeliveries { get; set; }
        public int? PendingLeaves { get; set; }
        public int? PresentToday { get; set; }
        public decimal? MonthlyExpenses { get; set; }
        public decimal? LatestPayrollTotal { get; set; }
        public int? ActiveBranches { get; set; }

        public List<MonthlySalesPoint> MonthlySales { get; set; } = new();
        public List<TopProductPoint> TopProducts { get; set; } = new();
        public List<PaymentMethodPoint> PaymentBreakdown { get; set; } = new();
        public List<SaleSummaryDto> RecentTransactions { get; set; } = new();
        public List<ActivityDto> RecentActivities { get; set; } = new();
        public List<LowStockDto> LowStock { get; set; } = new();
    }

    public class MonthlySalesPoint
    {
        public int Year { get; set; }
        public int Month { get; set; }
        public decimal Total { get; set; }
        public int Count { get; set; }
    }

    public class TopProductPoint
    {
        public string ProductName { get; set; } = string.Empty;
        public decimal Quantity { get; set; }
        public decimal Revenue { get; set; }
    }

    public class PaymentMethodPoint
    {
        public string PaymentMethod { get; set; } = string.Empty;
        public decimal Total { get; set; }
        public int Count { get; set; }
    }

    public class ActivityDto
    {
        public DateTime Timestamp { get; set; }
        public string Action { get; set; } = string.Empty;
        public string? Details { get; set; }
        public string? UserName { get; set; }
    }

    public class LowStockDto
    {
        public int ProductId { get; set; }
        public string ProductCode { get; set; } = string.Empty;
        public string ProductName { get; set; } = string.Empty;
        public decimal QuantityOnHand { get; set; }
        public decimal ReorderLevel { get; set; }
    }
}

