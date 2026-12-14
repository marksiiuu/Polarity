using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Polarity.api.Security;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.infrastructure.services;

namespace Polarity.api.Controllers
{
    [ApiController]
    [Route("tenant/{companyId:int}/finance")]
    [Authorize(Policy = Policies.TenantAccess)]
    [Authorize(Policy = Policies.ManagerOrAbove)]
    [RequiresModule(ErpModules.Finance)]
    public class FinanceController : ControllerBase
    {
        private readonly ITenantDbContextFactory _factory;

        public FinanceController(ITenantDbContextFactory factory)
        {
            _factory = factory;
        }

        [HttpGet("summary")]
        public async Task<IActionResult> GetSummary(int companyId, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int? utcOffsetMinutes)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new FinanceService(db).GetSummaryAsync(
                from?.ToUniversalTime(), to?.ToUniversalTime(), utcOffsetMinutes ?? 480));
        }

        [HttpGet("transactions")]
        public async Task<IActionResult> GetTransactions(int companyId, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string? type, [FromQuery] string? search)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var q = db.FinancialTransactions.AsNoTracking().AsQueryable();
            if (from.HasValue) q = q.Where(x => x.TransactionDate >= from.Value.ToUniversalTime());
            if (to.HasValue) q = q.Where(x => x.TransactionDate < to.Value.ToUniversalTime());
            if (!string.IsNullOrWhiteSpace(type)) q = q.Where(x => x.TransactionType == type);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var t = search.Trim();
                q = q.Where(x => x.Category.Contains(t) || (x.Reference != null && x.Reference.Contains(t)) ||
                                 (x.Description != null && x.Description.Contains(t)));
            }
            return Ok(await q.OrderByDescending(x => x.TransactionDate).Take(1000).ToListAsync());
        }

        [HttpGet("expense-categories")]
        public async Task<IActionResult> GetExpenseCategories(int companyId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await db.ExpenseCategories.AsNoTracking().OrderBy(c => c.CategoryName).ToListAsync());
        }

        [HttpPost("expense-categories")]
        public async Task<IActionResult> CreateExpenseCategory(int companyId, [FromBody] ExpenseCategory cat)
        {
            if (string.IsNullOrWhiteSpace(cat.CategoryName))
                throw new BusinessRuleException("Category name is required.");
            await using var db = await _factory.CreateAsync(companyId);
            var name = cat.CategoryName.Trim();
            if (await db.ExpenseCategories.AnyAsync(c => c.CategoryName == name))
                throw BusinessRuleException.Conflict($"Expense category '{name}' already exists.");
            var entity = new ExpenseCategory { CategoryName = name, Description = cat.Description?.Trim() };
            db.ExpenseCategories.Add(entity);
            await db.SaveChangesAsync();
            return Created($"/tenant/{companyId}/finance/expense-categories/{entity.ExpenseCategoryId}", entity);
        }

        [HttpPost("expenses")]
        public async Task<IActionResult> RecordExpense(int companyId, [FromBody] RecordExpenseDto req, [FromQuery] int? utcOffsetMinutes)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var tx = await new FinanceService(db).RecordExpenseAsync(req, User.ToActor(), utcOffsetMinutes ?? 480);
            return Created($"/tenant/{companyId}/finance/transactions/{tx.FinancialTransactionId}", tx);
        }

        [HttpGet("payables")]
        public async Task<IActionResult> GetPayables(int companyId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await db.AccountsPayable.AsNoTracking().OrderByDescending(x => x.IssueDate).ToListAsync());
        }

        [HttpPost("payables")]
        public async Task<IActionResult> CreatePayable(int companyId, [FromBody] CreatePayableDto req)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var ap = await new FinanceService(db).CreatePayableAsync(req, User.ToActor());
            return Created($"/tenant/{companyId}/finance/payables/{ap.AccountPayableId}", ap);
        }

        [HttpPost("payables/{id:int}/payments")]
        public async Task<IActionResult> PayPayable(int companyId, int id, [FromBody] RecordPaymentDto req)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new FinanceService(db).RecordPaymentAsync("AP", id, req, User.ToActor()));
        }

        [HttpGet("receivables")]
        public async Task<IActionResult> GetReceivables(int companyId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await db.AccountsReceivable.AsNoTracking().OrderByDescending(x => x.IssueDate).ToListAsync());
        }

        [HttpPost("receivables")]
        public async Task<IActionResult> CreateReceivable(int companyId, [FromBody] CreateReceivableDto req)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var ar = await new FinanceService(db).CreateReceivableAsync(req, User.ToActor());
            return Created($"/tenant/{companyId}/finance/receivables/{ar.AccountReceivableId}", ar);
        }

        [HttpPost("receivables/{id:int}/payments")]
        public async Task<IActionResult> CollectReceivable(int companyId, int id, [FromBody] RecordPaymentDto req)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new FinanceService(db).RecordPaymentAsync("AR", id, req, User.ToActor()));
        }

        [HttpGet("payments")]
        public async Task<IActionResult> GetPayments(int companyId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await db.PaymentRecords.AsNoTracking().OrderByDescending(x => x.PaymentDate).Take(500).ToListAsync());
        }

        [HttpGet("statements")]
        public async Task<IActionResult> GetStatements(int companyId, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int? utcOffsetMinutes)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var startUtc = (from ?? DateTime.Today.AddMonths(-1)).ToUniversalTime();
            var endUtc = (to ?? DateTime.Today.AddDays(1)).ToUniversalTime();
            return Ok(await new FinanceService(db).GetFinancialStatementsAsync(startUtc, endUtc, utcOffsetMinutes ?? 480));
        }

        [HttpGet("tax-settings")]
        public async Task<IActionResult> GetTaxSettings(int companyId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new FinanceService(db).GetTaxSettingsAsync());
        }

        [HttpPut("tax-settings")]
        public async Task<IActionResult> UpdateTaxSettings(int companyId, [FromBody] TaxSettingsDto req)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new FinanceService(db).UpdateTaxSettingsAsync(req.CorporateTaxRatePercent, User.ToActor()));
        }

        [HttpGet("tax/workspace")]
        public async Task<IActionResult> GetTaxWorkspace(
            int companyId,
            [FromQuery] DateTime? from,
            [FromQuery] DateTime? to,
            [FromQuery] string? periodMode,
            [FromQuery] string? periodKey,
            [FromQuery] string? periodLabel,
            [FromQuery] int? utcOffsetMinutes)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var startUtc = (from ?? new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1)).ToUniversalTime();
            var endUtc = (to ?? new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(1)).ToUniversalTime();
            return Ok(await new FinanceService(db).GetTaxWorkspaceAsync(
                startUtc, endUtc, periodMode, periodKey, periodLabel, utcOffsetMinutes ?? 480));
        }

        [HttpGet("tax/configuration")]
        public async Task<IActionResult> GetTaxConfiguration(int companyId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var (active, history) = await new FinanceService(db).GetTaxConfigurationsAsync();
            return Ok(new { active, history });
        }

        [HttpPut("tax/configuration")]
        public async Task<IActionResult> UpdateTaxConfiguration(int companyId, [FromBody] UpdateTaxConfigurationRequest req)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new FinanceService(db).UpdateTaxConfigurationAsync(req, User.ToActor()));
        }

        [HttpPost("tax/adjustments")]
        public async Task<IActionResult> RecordTaxAdjustment(
            int companyId, [FromBody] CreateTaxAdjustmentDto req, [FromQuery] int? utcOffsetMinutes)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var adj = await new FinanceService(db).RecordTaxAdjustmentAsync(req, User.ToActor(), utcOffsetMinutes ?? 480);
            return Created($"/tenant/{companyId}/finance/tax/adjustments/{adj.TaxAdjustmentId}", adj);
        }

        [HttpPost("tax/payments")]
        public async Task<IActionResult> RecordTaxPayment(
            int companyId, [FromBody] CreateTaxPaymentDto req, [FromQuery] int? utcOffsetMinutes)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var payment = await new FinanceService(db).RecordTaxPaymentAsync(req, User.ToActor(), utcOffsetMinutes ?? 480);
            return Created($"/tenant/{companyId}/finance/tax/payments/{payment.TaxPaymentId}", payment);
        }
    }
}

