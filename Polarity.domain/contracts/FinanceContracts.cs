namespace Polarity.domain.contracts
{
    public class FinanceSummaryDto
    {
        public decimal TotalIncome { get; set; }
        public decimal TotalExpenses { get; set; }
        public decimal NetCashFlow => TotalIncome - TotalExpenses;
        public decimal OutstandingPayables { get; set; }
        public decimal OutstandingReceivables { get; set; }
        public List<CashFlowPoint> MonthlyCashFlow { get; set; } = new();
        public List<CategoryTotal> ExpenseBreakdown { get; set; } = new();
    }

    public class CashFlowPoint
    {
        public int Year { get; set; }
        public int Month { get; set; }
        public decimal Income { get; set; }
        public decimal Expense { get; set; }
    }

    public class CategoryTotal
    {
        public string Category { get; set; } = string.Empty;
        public decimal Total { get; set; }
    }

    public class RecordExpenseDto
    {
        public string ClientReference { get; set; } = string.Empty;
        public DateTime TransactionDate { get; set; } = DateTime.UtcNow;
        public string Category { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string PaymentMethod { get; set; } = "Cash";
        public string? Reference { get; set; }
        public string Description { get; set; } = string.Empty;
    }

    public class CreatePayableDto
    {
        public int? SupplierId { get; set; }
        public string SupplierName { get; set; } = string.Empty;
        public DateTime DueDate { get; set; } = DateTime.UtcNow.AddDays(30);
        public decimal TotalAmount { get; set; }
        public string? Notes { get; set; }
    }

    public class CreateReceivableDto
    {
        public int? CustomerId { get; set; }
        public string CustomerName { get; set; } = string.Empty;
        public DateTime DueDate { get; set; } = DateTime.UtcNow.AddDays(30);
        public decimal TotalAmount { get; set; }
        public string? Notes { get; set; }
    }

    public class RecordPaymentDto
    {
        public string ClientReference { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string PaymentMethod { get; set; } = "Cash";
        public string? Reference { get; set; }
        public string? Notes { get; set; }
    }

    public class FinancialStatementsDto
    {
        public DateTime PeriodStart { get; set; }
        public DateTime PeriodEnd { get; set; }
        public decimal TaxRatePercent { get; set; }

        // Income Statement
        public decimal GrossSalesRevenue { get; set; }
        public decimal SalesReturnsAndVoids { get; set; }
        public decimal NetSalesRevenue => GrossSalesRevenue - SalesReturnsAndVoids;
        public decimal OtherIncome { get; set; }
        public decimal TotalRevenue => NetSalesRevenue + OtherIncome;
        public decimal CostOfGoodsSold { get; set; }
        public decimal GrossProfit => TotalRevenue - CostOfGoodsSold;
        public decimal OperatingExpenses { get; set; }
        public decimal PayrollExpenses { get; set; }
        public decimal OperatingIncome => GrossProfit - OperatingExpenses - PayrollExpenses;
        public decimal IncomeTaxExpense { get; set; }
        public decimal NetIncomeAfterTax => OperatingIncome - IncomeTaxExpense;

        // Balance Sheet (as of PeriodEnd)
        public decimal CashAndBankBalance { get; set; }
        public decimal InventoryAssetValue { get; set; }
        public decimal AccountsReceivableBalance { get; set; }
        public decimal TotalAssets => CashAndBankBalance + InventoryAssetValue + AccountsReceivableBalance;
        public decimal AccountsPayableBalance { get; set; }
        public decimal TaxPayableBalance { get; set; }
        public decimal TotalLiabilities => AccountsPayableBalance + TaxPayableBalance;
        public decimal OwnersEquity => TotalAssets - TotalLiabilities;

        // Cash Flow Statement
        public decimal CashFromSalesAndAr { get; set; }
        public decimal CashPaidForExpensesAndAp { get; set; }
        public decimal CashPaidForPayroll { get; set; }
        public decimal CashPaidForInventoryPurchases { get; set; }
        public decimal NetCashFlowPeriod => CashFromSalesAndAr - CashPaidForExpensesAndAp - CashPaidForPayroll - CashPaidForInventoryPurchases;
    }
}

