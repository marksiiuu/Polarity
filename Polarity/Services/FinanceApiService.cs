using Polarity.domain.contracts;
using Polarity.domain.entities;

namespace Polarity.Services
{
    public class FinanceApiService : ApiClientBase
    {
        public Task<FinanceSummaryDto> GetSummaryAsync(DateTime? fromLocal = null, DateTime? toLocal = null) =>
            GetAsync<FinanceSummaryDto>(Tenant("finance/summary") + Query(
                ("from", fromLocal?.ToUniversalTime()),
                ("to", toLocal?.ToUniversalTime()),
                ("utcOffsetMinutes", (int)TimeZoneInfo.Local.GetUtcOffset(DateTime.Now).TotalMinutes)));

        public Task<List<FinancialTransaction>> GetTransactionsAsync(DateTime? fromLocal, DateTime? toLocal, string? type, string? search) =>
            GetAsync<List<FinancialTransaction>>(Tenant("finance/transactions") + Query(
                ("from", fromLocal?.ToUniversalTime()),
                ("to", toLocal?.ToUniversalTime()),
                ("type", type), ("search", search)));

        public Task<List<ExpenseCategory>> GetExpenseCategoriesAsync() =>
            GetAsync<List<ExpenseCategory>>(Tenant("finance/expense-categories"));

        public Task<ExpenseCategory> AddExpenseCategoryAsync(string name, string? desc) =>
            SendAsync<ExpenseCategory>(HttpMethod.Post, Tenant("finance/expense-categories"),
                new ExpenseCategory { CategoryName = name, Description = desc });

        public Task<FinancialTransaction> RecordExpenseAsync(RecordExpenseDto req) =>
            SendAsync<FinancialTransaction>(HttpMethod.Post, Tenant("finance/expenses") + Query(
                ("utcOffsetMinutes", (int)TimeZoneInfo.Local.GetUtcOffset(DateTime.Now).TotalMinutes)), req);

        public Task<List<AccountPayable>> GetPayablesAsync() =>
            GetAsync<List<AccountPayable>>(Tenant("finance/payables"));

        public Task<AccountPayable> CreatePayableAsync(CreatePayableDto req) =>
            SendAsync<AccountPayable>(HttpMethod.Post, Tenant("finance/payables"), req);

        public Task<PaymentRecord> RecordPayablePaymentAsync(int id, RecordPaymentDto req) =>
            SendAsync<PaymentRecord>(HttpMethod.Post, Tenant($"finance/payables/{id}/payments"), req);

        public Task<List<AccountReceivable>> GetReceivablesAsync() =>
            GetAsync<List<AccountReceivable>>(Tenant("finance/receivables"));

        public Task<AccountReceivable> CreateReceivableAsync(CreateReceivableDto req) =>
            SendAsync<AccountReceivable>(HttpMethod.Post, Tenant("finance/receivables"), req);

        public Task<PaymentRecord> RecordReceivablePaymentAsync(int id, RecordPaymentDto req) =>
            SendAsync<PaymentRecord>(HttpMethod.Post, Tenant($"finance/receivables/{id}/payments"), req);

        public Task<List<PaymentRecord>> GetPaymentsAsync() =>
            GetAsync<List<PaymentRecord>>(Tenant("finance/payments"));

        public Task<FinancialStatementsDto> GetStatementsAsync(DateTime? fromLocal = null, DateTime? toLocal = null) =>
            GetAsync<FinancialStatementsDto>(Tenant("finance/statements") + Query(
                ("from", fromLocal?.ToUniversalTime()),
                ("to", toLocal?.ToUniversalTime()),
                ("utcOffsetMinutes", (int)TimeZoneInfo.Local.GetUtcOffset(DateTime.Now).TotalMinutes)));

        public Task<TaxSettingsDto> GetTaxSettingsAsync() =>
            GetAsync<TaxSettingsDto>(Tenant("finance/tax-settings"));

        public Task<TaxSettingsDto> UpdateTaxSettingsAsync(decimal corporateTaxRatePercent) =>
            SendAsync<TaxSettingsDto>(HttpMethod.Put, Tenant("finance/tax-settings"),
                new TaxSettingsDto { CorporateTaxRatePercent = corporateTaxRatePercent });

        public Task<TaxWorkspaceDto> GetTaxWorkspaceAsync(
            DateTime fromLocal, DateTime toLocal, string periodMode, string periodKey, string periodLabel) =>
            GetAsync<TaxWorkspaceDto>(Tenant("finance/tax/workspace") + Query(
                ("from", fromLocal.ToUniversalTime()),
                ("to", toLocal.ToUniversalTime()),
                ("periodMode", periodMode),
                ("periodKey", periodKey),
                ("periodLabel", periodLabel),
                ("utcOffsetMinutes", (int)TimeZoneInfo.Local.GetUtcOffset(DateTime.Now).TotalMinutes)));

        public Task<TaxConfiguration> UpdateTaxConfigurationAsync(UpdateTaxConfigurationRequest req) =>
            SendAsync<TaxConfiguration>(HttpMethod.Put, Tenant("finance/tax/configuration"), req);

        public Task<TaxAdjustment> RecordTaxAdjustmentAsync(CreateTaxAdjustmentDto req) =>
            SendAsync<TaxAdjustment>(HttpMethod.Post, Tenant("finance/tax/adjustments") + Query(
                ("utcOffsetMinutes", (int)TimeZoneInfo.Local.GetUtcOffset(DateTime.Now).TotalMinutes)), req);

        public Task<TaxPayment> RecordTaxPaymentAsync(CreateTaxPaymentDto req) =>
            SendAsync<TaxPayment>(HttpMethod.Post, Tenant("finance/tax/payments") + Query(
                ("utcOffsetMinutes", (int)TimeZoneInfo.Local.GetUtcOffset(DateTime.Now).TotalMinutes)), req);
    }
}

