using Polarity.domain.contracts;
using Polarity.domain.entities;

namespace Polarity.Services
{
    public class FinanceApiService : ApiClientBase
    {
        public Task<FinanceSummaryDto> GetSummaryAsync(DateTime? fromLocal = null, DateTime? toLocal = null, int? branchId = null) =>
            GetAsync<FinanceSummaryDto>(Tenant("finance/summary") + Query(
                ("from", fromLocal?.ToUniversalTime()),
                ("to", toLocal?.ToUniversalTime()),
                ("utcOffsetMinutes", (int)TimeZoneInfo.Local.GetUtcOffset(DateTime.Now).TotalMinutes),
                ("branchId", branchId)));

        public Task<List<FinancialTransaction>> GetTransactionsAsync(DateTime? fromLocal, DateTime? toLocal, string? type, string? search, int? branchId = null) =>
            GetAsync<List<FinancialTransaction>>(Tenant("finance/transactions") + Query(
                ("from", fromLocal?.ToUniversalTime()),
                ("to", toLocal?.ToUniversalTime()),
                ("type", type), ("search", search), ("branchId", branchId)));

        public Task<List<ExpenseCategory>> GetExpenseCategoriesAsync() =>
            GetAsync<List<ExpenseCategory>>(Tenant("finance/expense-categories"));

        public Task<ExpenseCategory> AddExpenseCategoryAsync(string name, string? desc, string categoryType = "Expense", bool isOperating = true) =>
            SendAsync<ExpenseCategory>(HttpMethod.Post, Tenant("finance/expense-categories"),
                new ExpenseCategory { CategoryName = name, CategoryType = categoryType, IsOperating = isOperating, Description = desc });

        public Task<ExpenseCategory> UpdateExpenseCategoryAsync(int id, ExpenseCategory cat) =>
            SendAsync<ExpenseCategory>(HttpMethod.Put, Tenant($"finance/expense-categories/{id}"), cat);

        public Task<ExpenseCategory> ToggleExpenseCategoryActiveAsync(int id) =>
            SendAsync<ExpenseCategory>(HttpMethod.Put, Tenant($"finance/expense-categories/{id}/toggle-active"));

        public Task<FinancialTransaction> RecordIncomeAsync(RecordIncomeDto req) =>
            SendAsync<FinancialTransaction>(HttpMethod.Post, Tenant("finance/income"), req);

        public Task<FinancialTransaction> RecordExpenseAsync(RecordExpenseDto req) =>
            SendAsync<FinancialTransaction>(HttpMethod.Post, Tenant("finance/expenses") + Query(
                ("utcOffsetMinutes", (int)TimeZoneInfo.Local.GetUtcOffset(DateTime.Now).TotalMinutes)), req);

        public Task<List<AccountPayable>> GetPayablesAsync(int? branchId = null) =>
            GetAsync<List<AccountPayable>>(Tenant("finance/payables") + Query(("branchId", branchId)));

        public Task<AccountPayable> CreatePayableAsync(CreatePayableDto req) =>
            SendAsync<AccountPayable>(HttpMethod.Post, Tenant("finance/payables"), req);

        public Task<PaymentRecord> RecordPayablePaymentAsync(int id, RecordPaymentDto req) =>
            SendAsync<PaymentRecord>(HttpMethod.Post, Tenant($"finance/payables/{id}/payments"), req);

        public Task<List<AccountReceivable>> GetReceivablesAsync(int? branchId = null) =>
            GetAsync<List<AccountReceivable>>(Tenant("finance/receivables") + Query(("branchId", branchId)));

        public Task<AccountReceivable> CreateReceivableAsync(CreateReceivableDto req) =>
            SendAsync<AccountReceivable>(HttpMethod.Post, Tenant("finance/receivables"), req);

        public Task<PaymentRecord> RecordReceivablePaymentAsync(int id, RecordPaymentDto req) =>
            SendAsync<PaymentRecord>(HttpMethod.Post, Tenant($"finance/receivables/{id}/payments"), req);

        public Task<List<PaymentRecord>> GetPaymentsAsync(int? branchId = null) =>
            GetAsync<List<PaymentRecord>>(Tenant("finance/payments") + Query(("branchId", branchId)));

        public Task<FinancialStatementsDto> GetStatementsAsync(DateTime? fromLocal = null, DateTime? toLocal = null, int? branchId = null) =>
            GetAsync<FinancialStatementsDto>(Tenant("finance/statements") + Query(
                ("from", fromLocal?.ToUniversalTime()),
                ("to", toLocal?.ToUniversalTime()),
                ("utcOffsetMinutes", (int)TimeZoneInfo.Local.GetUtcOffset(DateTime.Now).TotalMinutes),
                ("branchId", branchId)));

        public Task<TaxSettingsDto> GetTaxSettingsAsync() =>
            GetAsync<TaxSettingsDto>(Tenant("finance/tax-settings"));

        public Task<TaxSettingsDto> UpdateTaxSettingsAsync(decimal corporateTaxRatePercent) =>
            SendAsync<TaxSettingsDto>(HttpMethod.Put, Tenant("finance/tax-settings"),
                new TaxSettingsDto { CorporateTaxRatePercent = corporateTaxRatePercent });

        public Task<TaxWorkspaceDto> GetTaxWorkspaceAsync(
            DateTime fromLocal, DateTime toLocal, string periodMode, string periodKey, string periodLabel, int? branchId = null) =>
            GetAsync<TaxWorkspaceDto>(Tenant("finance/tax/workspace") + Query(
                ("from", fromLocal.ToUniversalTime()),
                ("to", toLocal.ToUniversalTime()),
                ("periodMode", periodMode),
                ("periodKey", periodKey),
                ("periodLabel", periodLabel),
                ("utcOffsetMinutes", (int)TimeZoneInfo.Local.GetUtcOffset(DateTime.Now).TotalMinutes),
                ("branchId", branchId)));

        public Task<TaxConfiguration> UpdateTaxConfigurationAsync(UpdateTaxConfigurationRequest req) =>
            SendAsync<TaxConfiguration>(HttpMethod.Put, Tenant("finance/tax/configuration"), req);

        public Task<TaxAdjustment> RecordTaxAdjustmentAsync(CreateTaxAdjustmentDto req) =>
            SendAsync<TaxAdjustment>(HttpMethod.Post, Tenant("finance/tax/adjustments") + Query(
                ("utcOffsetMinutes", (int)TimeZoneInfo.Local.GetUtcOffset(DateTime.Now).TotalMinutes)), req);

        public Task<TaxPayment> RecordTaxPaymentAsync(CreateTaxPaymentDto req) =>
            SendAsync<TaxPayment>(HttpMethod.Post, Tenant("finance/tax/payments") + Query(
                ("utcOffsetMinutes", (int)TimeZoneInfo.Local.GetUtcOffset(DateTime.Now).TotalMinutes)), req);

        public Task<List<ProductProfitabilityDto>> GetProductProfitabilityAsync(DateTime? fromLocal = null, DateTime? toLocal = null, int? branchId = null) =>
            GetAsync<List<ProductProfitabilityDto>>(Tenant("finance/costing/profitability") + Query(
                ("from", fromLocal?.ToUniversalTime()),
                ("to", toLocal?.ToUniversalTime()),
                ("branchId", branchId)));

        public Task<List<ProductCostHistory>> GetCostHistoryAsync(int? productId = null, int? branchId = null) =>
            GetAsync<List<ProductCostHistory>>(Tenant("finance/costing/history") + Query(("productId", productId), ("branchId", branchId)));

        public Task<ArApAgingSummaryDto> GetAgingAsync(string targetType = "AR", int? branchId = null) =>
            GetAsync<ArApAgingSummaryDto>(Tenant("finance/aging") + Query(("targetType", targetType), ("branchId", branchId)));

        public Task<List<BranchProfitabilityDto>> GetBranchProfitabilityAsync(DateTime? fromLocal = null, DateTime? toLocal = null) =>
            GetAsync<List<BranchProfitabilityDto>>(Tenant("finance/branch-profitability") + Query(
                ("from", fromLocal?.ToUniversalTime()),
                ("to", toLocal?.ToUniversalTime())));

        public Task<List<BranchExpenseAllocationRule>> GetBranchAllocationsAsync() =>
            GetAsync<List<BranchExpenseAllocationRule>>(Tenant("finance/branch-allocations"));

        public Task<List<BranchExpenseAllocationRule>> UpdateBranchAllocationsAsync(UpdateBranchAllocationsDto req) =>
            SendAsync<List<BranchExpenseAllocationRule>>(HttpMethod.Put, Tenant("finance/branch-allocations"), req);
    }
}

