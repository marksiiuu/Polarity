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
        public async Task<IActionResult> GetSummary(int companyId, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int? utcOffsetMinutes, [FromQuery] int? branchId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new FinanceService(db).GetSummaryAsync(
                from?.ToUniversalTime(), to?.ToUniversalTime(), utcOffsetMinutes ?? 480, branchId));
        }

        [HttpGet("transactions")]
        public async Task<IActionResult> GetTransactions(
            int companyId,
            [FromQuery] DateTime? from,
            [FromQuery] DateTime? to,
            [FromQuery] string? type,
            [FromQuery] string? search,
            [FromQuery] int? branchId = null)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var q = db.FinancialTransactions.AsNoTracking().AsQueryable();
            if (from.HasValue) q = q.Where(x => x.TransactionDate >= from.Value.ToUniversalTime());
            if (to.HasValue) q = q.Where(x => x.TransactionDate < to.Value.ToUniversalTime());
            if (!string.IsNullOrWhiteSpace(type)) q = q.Where(x => x.TransactionType == type);
            if (branchId.HasValue) q = q.Where(x => x.BranchId == branchId.Value);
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
            return Ok(await new FinanceService(db).EnsureDefaultCategoriesAsync());
        }

        [HttpPost("expense-categories")]
        public async Task<IActionResult> CreateExpenseCategory(int companyId, [FromBody] ExpenseCategory cat)
        {
            if (string.IsNullOrWhiteSpace(cat.CategoryName))
                throw new BusinessRuleException("Category name is required.");
            await using var db = await _factory.CreateAsync(companyId);
            var name = cat.CategoryName.Trim();
            if (await db.ExpenseCategories.AnyAsync(c => c.CategoryName == name))
                throw BusinessRuleException.Conflict($"Category '{name}' already exists.");

            string catType = string.Equals(cat.CategoryType, "Income", StringComparison.OrdinalIgnoreCase) ? "Income" : "Expense";
            var entity = new ExpenseCategory
            {
                CategoryName = name,
                CategoryType = catType,
                IsOperating = cat.IsOperating,
                IsSystem = false,
                IsActive = true,
                Description = cat.Description?.Trim()
            };
            db.ExpenseCategories.Add(entity);
            await db.SaveChangesAsync();
            AuditTrailService.Record(db, User.ToActor(), "Financial Category Created", "ExpenseCategory",
                entity.ExpenseCategoryId.ToString(), $"{catType}: {name}", module: "Finance",
                newValues: AuditTrailService.Snapshot(new { entity.CategoryName, entity.CategoryType, entity.IsOperating, entity.Description }));
            await db.SaveChangesAsync();
            return Created($"/tenant/{companyId}/finance/expense-categories/{entity.ExpenseCategoryId}", entity);
        }

        [HttpPut("expense-categories/{id:int}")]
        [Authorize(Policy = Policies.AdminOrAbove)]
        public async Task<IActionResult> UpdateExpenseCategory(int companyId, int id, [FromBody] ExpenseCategory update)
        {
            if (string.IsNullOrWhiteSpace(update.CategoryName))
                throw new BusinessRuleException("Category name is required.");
            await using var db = await _factory.CreateAsync(companyId);
            var entity = await db.ExpenseCategories.FindAsync(id)
                ?? throw BusinessRuleException.NotFound("Financial category not found.");
            string newName = update.CategoryName.Trim();
            if (entity.IsSystem && !string.Equals(entity.CategoryName, newName, StringComparison.Ordinal))
                throw new BusinessRuleException("System default categories cannot be renamed.");
            if (await db.ExpenseCategories.AsNoTracking().AnyAsync(c => c.CategoryName == newName && c.ExpenseCategoryId != id))
                throw BusinessRuleException.Conflict($"Category '{newName}' already exists.");

            string oldName = entity.CategoryName;
            await using var tx = await db.Database.BeginTransactionAsync();
            entity.CategoryName = newName;
            entity.CategoryType = string.Equals(update.CategoryType, "Income", StringComparison.OrdinalIgnoreCase) ? "Income" : "Expense";
            entity.IsOperating = update.IsOperating;
            entity.IsActive = update.IsActive;
            entity.Description = update.Description?.Trim();
            AuditTrailService.Record(db, User.ToActor(), "Financial Category Updated", "ExpenseCategory",
                entity.ExpenseCategoryId.ToString(), $"{entity.CategoryType}: {entity.CategoryName}", module: "Finance");
            await db.SaveChangesAsync();
            if (!string.Equals(oldName, entity.CategoryName, StringComparison.Ordinal))
                await ReferenceSyncService.SyncExpenseCategoryNameAsync(db, entity.ExpenseCategoryId, entity.CategoryName);
            await tx.CommitAsync();
            return Ok(entity);
        }

        [HttpPut("expense-categories/{id:int}/toggle-active")]
        [Authorize(Policy = Policies.AdminOrAbove)]
        public async Task<IActionResult> ToggleExpenseCategoryActive(int companyId, int id)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var entity = await db.ExpenseCategories.FindAsync(id)
                ?? throw BusinessRuleException.NotFound("Financial category not found.");
            if (entity.IsSystem)
                throw new BusinessRuleException("System default categories cannot be deactivated.");
            entity.IsActive = !entity.IsActive;
            AuditTrailService.Record(db, User.ToActor(), entity.IsActive ? "Financial Category Activated" : "Financial Category Deactivated",
                "ExpenseCategory", entity.ExpenseCategoryId.ToString(), entity.CategoryName, module: "Finance");
            await db.SaveChangesAsync();
            return Ok(entity);
        }

        [HttpPost("income")]
        public async Task<IActionResult> RecordIncome(int companyId, [FromBody] RecordIncomeDto req)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var tx = await new FinanceService(db).RecordIncomeAsync(req, User.ToActor());
            return Created($"/tenant/{companyId}/finance/transactions/{tx.FinancialTransactionId}", tx);
        }

        [HttpPost("expenses")]
        public async Task<IActionResult> RecordExpense(int companyId, [FromBody] RecordExpenseDto req, [FromQuery] int? utcOffsetMinutes)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var tx = await new FinanceService(db).RecordExpenseAsync(req, User.ToActor(), utcOffsetMinutes ?? 480);
            return Created($"/tenant/{companyId}/finance/transactions/{tx.FinancialTransactionId}", tx);
        }

        [HttpGet("payables")]
        public async Task<IActionResult> GetPayables(int companyId, [FromQuery] int? branchId = null)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var q = db.AccountsPayable.AsNoTracking().AsQueryable();
            if (branchId.HasValue) q = q.Where(x => x.BranchId == branchId.Value);
            return Ok(await q.OrderByDescending(x => x.IssueDate).ToListAsync());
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
        public async Task<IActionResult> GetReceivables(int companyId, [FromQuery] int? branchId = null)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var q = db.AccountsReceivable.AsNoTracking().AsQueryable();
            if (branchId.HasValue) q = q.Where(x => x.BranchId == branchId.Value);
            return Ok(await q.OrderByDescending(x => x.IssueDate).ToListAsync());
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
        public async Task<IActionResult> GetPayments(int companyId, [FromQuery] int? branchId = null)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var q = db.PaymentRecords.AsNoTracking().AsQueryable();
            if (branchId.HasValue)
            {
                var apIds = await db.AccountsPayable.AsNoTracking()
                    .Where(a => a.BranchId == branchId.Value)
                    .Select(a => a.AccountPayableId)
                    .ToListAsync();
                var arIds = await db.AccountsReceivable.AsNoTracking()
                    .Where(a => a.BranchId == branchId.Value)
                    .Select(a => a.AccountReceivableId)
                    .ToListAsync();
                q = q.Where(p => (p.TargetType == "AP" && apIds.Contains(p.TargetId))
                              || (p.TargetType == "AR" && arIds.Contains(p.TargetId)));
            }
            return Ok(await q.OrderByDescending(x => x.PaymentDate).Take(500).ToListAsync());
        }

        [HttpGet("statements")]
        public async Task<IActionResult> GetStatements(
            int companyId, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int? utcOffsetMinutes, [FromQuery] int? branchId = null)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var startUtc = (from ?? DateTime.Today.AddMonths(-1)).ToUniversalTime();
            var endUtc = (to ?? DateTime.Today.AddDays(1)).ToUniversalTime();
            return Ok(await new FinanceService(db).GetFinancialStatementsAsync(startUtc, endUtc, utcOffsetMinutes ?? 480, branchId));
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
            [FromQuery] int? utcOffsetMinutes,
            [FromQuery] int? branchId = null)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var startUtc = (from ?? new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1)).ToUniversalTime();
            var endUtc = (to ?? new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(1)).ToUniversalTime();
            return Ok(await new FinanceService(db).GetTaxWorkspaceAsync(
                startUtc, endUtc, periodMode, periodKey, periodLabel, utcOffsetMinutes ?? 480, branchId));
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

        [HttpGet("costing/profitability")]
        public async Task<IActionResult> GetProductProfitability(
            int companyId, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int? branchId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new FinanceService(db).GetProductProfitabilityAsync(
                from?.ToUniversalTime(), to?.ToUniversalTime(), branchId));
        }

        [HttpGet("costing/history")]
        public async Task<IActionResult> GetCostHistory(int companyId, [FromQuery] int? productId, [FromQuery] int? branchId = null)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new FinanceService(db).GetCostHistoryAsync(productId, branchId));
        }

        [HttpGet("aging")]
        public async Task<IActionResult> GetAging(int companyId, [FromQuery] string targetType = "AR", [FromQuery] int? branchId = null)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new FinanceService(db).GetAgingAsync(targetType, branchId));
        }

        [HttpGet("branch-profitability")]
        [RequiresModule(ErpModules.Branches)]
        public async Task<IActionResult> GetBranchProfitability(int companyId, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new FinanceService(db).GetBranchProfitabilityAsync(from?.ToUniversalTime(), to?.ToUniversalTime()));
        }

        [HttpGet("branch-allocations")]
        [RequiresModule(ErpModules.Branches)]
        public async Task<IActionResult> GetBranchAllocations(int companyId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new FinanceService(db).GetBranchAllocationsAsync());
        }

        [HttpPut("branch-allocations")]
        [RequiresModule(ErpModules.Branches)]
        [Authorize(Policy = Policies.AdminOrAbove)]
        public async Task<IActionResult> UpdateBranchAllocations(int companyId, [FromBody] UpdateBranchAllocationsDto req)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new FinanceService(db).UpdateBranchAllocationsAsync(req, User.ToActor()));
        }
    }
}

