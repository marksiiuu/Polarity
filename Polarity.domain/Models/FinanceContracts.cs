namespace Polarity.domain.contracts
{
    public class FinanceSummaryDto
    {
        public decimal TotalIncome { get; set; }
        public decimal TotalExpenses { get; set; }
        public decimal NetCashFlow => CashInflow - CashOutflow;
        public decimal TotalRevenue { get; set; }
        public decimal CostOfGoodsSold { get; set; }
        public decimal GrossProfit => TotalRevenue - CostOfGoodsSold;
        public decimal NetProfit { get; set; }
        public decimal CashInflow { get; set; }
        public decimal CashOutflow { get; set; }
        public decimal OutstandingPayables { get; set; }
        public decimal OutstandingReceivables { get; set; }
        public List<CashFlowPoint> MonthlyCashFlow { get; set; } = new();
        public List<CategoryTotal> ExpenseBreakdown { get; set; } = new();
        public List<CategoryTotal> IncomeBreakdown { get; set; } = new();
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
        public int? BranchId { get; set; }
        public bool IsSharedOverhead { get; set; }

        /// <summary>Optional billing month tag (yyyy-MM) for monthly Tax / VAT payments.</summary>
        public string? TaxPeriod { get; set; }
    }

    public class RecordIncomeDto
    {
        public string ClientReference { get; set; } = string.Empty;
        public DateTime TransactionDate { get; set; } = DateTime.UtcNow;
        public string Category { get; set; } = "Service Revenue"; // Sales Revenue, Service Revenue, Other Income, Interest Income
        public decimal Amount { get; set; }
        public string PaymentMethod { get; set; } = "Cash";
        public string? Reference { get; set; }
        public string Description { get; set; } = string.Empty;
        public int? BranchId { get; set; }
    }

    public class CreatePayableDto
    {
        public int? SupplierId { get; set; }
        public string SupplierName { get; set; } = string.Empty;
        public DateTime DueDate { get; set; } = DateTime.UtcNow.AddDays(30);
        public string? PaymentTerms { get; set; }
        public int? BranchId { get; set; }
        public decimal TotalAmount { get; set; }
        public string? Notes { get; set; }
    }

    public class CreateReceivableDto
    {
        public int? CustomerId { get; set; }
        public string CustomerName { get; set; } = string.Empty;
        public DateTime DueDate { get; set; } = DateTime.UtcNow.AddDays(30);
        public string? PaymentTerms { get; set; }
        public int? BranchId { get; set; }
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

    public class TaxSettingsDto
    {
        public decimal CorporateTaxRatePercent { get; set; } = 20m;
    }

    public class FinancialStatementsDto
    {
        public DateTime PeriodStart { get; set; }
        public DateTime PeriodEnd { get; set; }
        public string PeriodLabel { get; set; } = string.Empty;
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

        // Tax Summary & Balance Sheet (as of PeriodEnd)
        public decimal OutputVatCollected { get; set; }
        public decimal EligibleInputVat { get; set; }
        public decimal TaxAdjustments { get; set; }
        public decimal VatPaid { get; set; }
        public decimal VatPayableBalance => Math.Max(0m, Math.Max(0m, OutputVatCollected - EligibleInputVat + TaxAdjustments) - VatPaid);
        public decimal IncomeTaxPaid { get; set; }
        public decimal CashAndBankBalance { get; set; }
        public decimal InventoryAssetValue { get; set; }
        public decimal AccountsReceivableBalance { get; set; }
        public decimal TotalAssets => CashAndBankBalance + InventoryAssetValue + AccountsReceivableBalance;
        public decimal AccountsPayableBalance { get; set; }
        public decimal TaxPayableBalance { get; set; }
        public decimal TotalLiabilities => AccountsPayableBalance + VatPayableBalance + TaxPayableBalance;
        public decimal OwnersEquity => TotalAssets - TotalLiabilities;

        // Cash Flow Statement
        public decimal CashFromSalesAndAr { get; set; }
        public decimal CashPaidForExpensesAndAp { get; set; }
        public decimal CashPaidForPayroll { get; set; }
        public decimal CashPaidForInventoryPurchases { get; set; }
        public decimal CashPaidForTaxes { get; set; }
        public decimal NetCashFlowPeriod => CashFromSalesAndAr - CashPaidForExpensesAndAp - CashPaidForPayroll - CashPaidForInventoryPurchases - CashPaidForTaxes;
    }

    public class UpdateTaxConfigurationRequest
    {
        public string VatRegistrationStatus { get; set; } = Polarity.domain.entities.VatRegistrationStatuses.VatRegistered;
        public decimal VatRatePercent { get; set; } = 12m;
        public decimal CorporateTaxRatePercent { get; set; } = 20m;
        public bool DefaultIsTaxInclusive { get; set; } = true;
        public string DefaultTaxClassification { get; set; } = Polarity.domain.entities.TaxClassifications.Vatable;
        public string? TinNumber { get; set; }
        public DateTime EffectiveFrom { get; set; } = DateTime.UtcNow;
        public string? Notes { get; set; }
    }

    public class TaxSummaryDto
    {
        public DateTime PeriodStart { get; set; }
        public DateTime PeriodEnd { get; set; }
        public string PeriodMode { get; set; } = "Monthly";
        public string PeriodKey { get; set; } = string.Empty;
        public string PeriodLabel { get; set; } = string.Empty;

        public string VatRegistrationStatus { get; set; } = Polarity.domain.entities.VatRegistrationStatuses.VatRegistered;
        public decimal EffectiveVatRatePercent { get; set; }
        public decimal CorporateTaxRatePercent { get; set; }
        public bool DefaultIsTaxInclusive { get; set; }
        public string DefaultTaxClassification { get; set; } = Polarity.domain.entities.TaxClassifications.Vatable;

        public decimal TotalVatableSales { get; set; }
        public decimal OutputVat { get; set; }
        public decimal TotalVatablePurchases { get; set; }
        public decimal EligibleInputVat { get; set; }
        public decimal NonCreditablePurchases { get; set; }
        public decimal VatExemptSales { get; set; }
        public decimal ZeroRatedSales { get; set; }
        public decimal TaxAdjustments { get; set; }

        public decimal RawNetVat => OutputVat - EligibleInputVat + TaxAdjustments;
        public decimal NetVatPayable => Math.Max(0m, RawNetVat);
        public decimal AvailableVatCredit => RawNetVat < 0m ? Math.Abs(RawNetVat) : 0m;

        public decimal VatPaid { get; set; }
        public decimal RemainingVatPayable => Math.Max(0m, NetVatPayable - VatPaid);

        public decimal OperatingIncome { get; set; }
        public decimal CorporateTaxExpense { get; set; }
        public decimal CorporateTaxPaid { get; set; }
        public decimal RemainingCorporateTaxPayable => Math.Max(0m, CorporateTaxExpense - CorporateTaxPaid);
    }

    public class TaxTransactionItemDto
    {
        public DateTime Date { get; set; }
        public string SourceModule { get; set; } = string.Empty;
        public string DocumentNumber { get; set; } = string.Empty;
        public string PartyName { get; set; } = string.Empty;
        public string PartyVatStatus { get; set; } = string.Empty;
        public string TaxClassification { get; set; } = string.Empty;
        public string PricingMode { get; set; } = string.Empty;
        public decimal EffectiveRatePercent { get; set; }
        public decimal NetAmount { get; set; }
        public decimal VatAmount { get; set; }
        public decimal GrossAmount { get; set; }
        public string Status { get; set; } = string.Empty;
    }

    public class CreateTaxAdjustmentDto
    {
        public string TaxPeriod { get; set; } = string.Empty;
        public DateTime AdjustmentDate { get; set; } = DateTime.UtcNow;
        public string AdjustmentType { get; set; } = string.Empty;
        public decimal SignedAmount { get; set; }
        public string Reason { get; set; } = string.Empty;
        public string? Reference { get; set; }
    }

    public class CreateTaxPaymentDto
    {
        public string ClientReference { get; set; } = string.Empty;
        public string TaxType { get; set; } = string.Empty;
        public string TaxPeriod { get; set; } = string.Empty;
        public decimal AmountPaid { get; set; }
        public DateTime PaymentDate { get; set; } = DateTime.UtcNow;
        public string PaymentMethod { get; set; } = "Cash";
        public string? BirReferenceNumber { get; set; }
        public string? SupportingDocument { get; set; }
        public string? Notes { get; set; }
    }

    public class TaxWorkspaceDto
    {
        public TaxSummaryDto Summary { get; set; } = new();
        public List<TaxTransactionItemDto> Transactions { get; set; } = new();
        public List<Polarity.domain.entities.TaxAdjustment> Adjustments { get; set; } = new();
        public List<Polarity.domain.entities.TaxPayment> Payments { get; set; } = new();
        public Polarity.domain.entities.TaxConfiguration ActiveConfiguration { get; set; } = new();
        public List<Polarity.domain.entities.TaxConfiguration> ConfigurationHistory { get; set; } = new();
    }

    // ---------------- Product Costing, Aging & Branch Profitability ----------------

    public class ProductProfitabilityDto
    {
        public int ProductId { get; set; }
        public string ProductCode { get; set; } = string.Empty;
        public string ProductName { get; set; } = string.Empty;
        public string CostingMethod { get; set; } = "WeightedAverage";
        public decimal CurrentInventoryCost { get; set; }
        public decimal LastPurchaseCost { get; set; }
        public decimal SellingPrice { get; set; }
        public decimal QuantityOnHand { get; set; }
        public decimal UnitsSold { get; set; }
        public decimal TotalSalesRevenue { get; set; }
        public decimal TotalCogs { get; set; }
        public decimal GrossProfit => TotalSalesRevenue - TotalCogs;
        public decimal ProfitPerUnit => SellingPrice - CurrentInventoryCost;
        public decimal ProfitMarginPercent => SellingPrice > 0 ? Math.Round(ProfitPerUnit * 100m / SellingPrice, 2) : 0m;
        public decimal MarkupPercent => CurrentInventoryCost > 0 ? Math.Round(ProfitPerUnit * 100m / CurrentInventoryCost, 2) : 0m;
    }

    public class AgingItemDto
    {
        public int Id { get; set; }
        public string TargetType { get; set; } = "AR"; // AR or AP
        public string ReferenceNumber { get; set; } = string.Empty;
        public string PartyName { get; set; } = string.Empty;
        public DateTime IssueDate { get; set; }
        public DateTime DueDate { get; set; }
        public string? PaymentTerms { get; set; }
        public decimal TotalAmount { get; set; }
        public decimal PaidAmount { get; set; }
        public decimal Balance => Math.Max(0m, TotalAmount - PaidAmount);
        public int DaysOverdue { get; set; }
        public string AgingBucket { get; set; } = "Current";
        public string Status { get; set; } = string.Empty;
    }

    public class ArApAgingSummaryDto
    {
        public decimal Current { get; set; }
        public decimal Days1To30 { get; set; }
        public decimal Days31To60 { get; set; }
        public decimal Days61To90 { get; set; }
        public decimal Days90Plus { get; set; }
        public decimal TotalOutstanding => Current + Days1To30 + Days31To60 + Days61To90 + Days90Plus;
        public int OverdueCount { get; set; }
        public List<AgingItemDto> Items { get; set; } = new();
    }

    public class BranchProfitabilityDto
    {
        public int? BranchId { get; set; }
        public string BranchCode { get; set; } = string.Empty;
        public string BranchName { get; set; } = string.Empty;
        public decimal SalesRevenue { get; set; }
        public decimal OtherIncome { get; set; }
        public decimal TotalRevenue => SalesRevenue + OtherIncome;
        public decimal CostOfGoodsSold { get; set; }
        public decimal GrossProfit => TotalRevenue - CostOfGoodsSold;
        public decimal OperatingExpenses { get; set; }
        public decimal PayrollExpenses { get; set; }
        public decimal AllocatedSharedExpenses { get; set; }
        public decimal TotalExpenses => OperatingExpenses + PayrollExpenses + AllocatedSharedExpenses;
        public decimal NetProfit => GrossProfit - TotalExpenses;
        public decimal ProfitMarginPercent => TotalRevenue > 0 ? Math.Round(NetProfit * 100m / TotalRevenue, 2) : 0m;
        public int SalesCount { get; set; }
    }

    public class UpdateBranchAllocationsDto
    {
        public List<BranchAllocationWeightInput> Rules { get; set; } = new();
    }

    public class BranchAllocationWeightInput
    {
        public int BranchId { get; set; }
        public decimal AllocationPercent { get; set; }
    }

    // ---------------- Payroll Release & Statutory Contributions ----------------

    public class ReleasePayrollDto
    {
        public string PaymentMethod { get; set; } = "Bank Transfer";
        public string ReleaseReference { get; set; } = string.Empty;
        public DateTime? ReleaseDate { get; set; }
        public string? Notes { get; set; }
    }

    public class CreateEmployeeLoanDto
    {
        public int EmployeeId { get; set; }
        public string LoanType { get; set; } = "Cash Advance";
        public decimal PrincipalAmount { get; set; }
        public decimal InstallmentAmount { get; set; }
        public DateTime? GrantedDate { get; set; }
        public string? Notes { get; set; }
    }
}

