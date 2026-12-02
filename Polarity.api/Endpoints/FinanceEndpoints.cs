using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Polarity.api.Security;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.infrastructure.services;

namespace Polarity.api.Endpoints
{
    public static class FinanceEndpoints
    {
        public static void MapFinanceEndpoints(this IEndpointRouteBuilder app)
        {
            var tenant = app.MapGroup("/tenant/{companyId:int}/finance");

            tenant.MapGet("/summary", async (
                int companyId, DateTime? from, DateTime? to, int? utcOffsetMinutes, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                return Results.Ok(await new FinanceService(db).GetSummaryAsync(
                    from?.ToUniversalTime(), to?.ToUniversalTime(), utcOffsetMinutes ?? 480));
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);

            tenant.MapGet("/transactions", async (
                int companyId, DateTime? from, DateTime? to, string? type, string? search, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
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
                return Results.Ok(await q.OrderByDescending(x => x.TransactionDate).Take(1000).ToListAsync());
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);

            tenant.MapGet("/expense-categories", async (int companyId, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                return Results.Ok(await db.ExpenseCategories.AsNoTracking().OrderBy(c => c.CategoryName).ToListAsync());
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);

            tenant.MapPost("/expense-categories", async (
                int companyId, ExpenseCategory cat, ITenantDbContextFactory factory) =>
            {
                if (string.IsNullOrWhiteSpace(cat.CategoryName))
                    throw new BusinessRuleException("Category name is required.");
                await using var db = await factory.CreateAsync(companyId);
                var name = cat.CategoryName.Trim();
                if (await db.ExpenseCategories.AnyAsync(c => c.CategoryName == name))
                    throw BusinessRuleException.Conflict($"Expense category '{name}' already exists.");
                var entity = new ExpenseCategory { CategoryName = name, Description = cat.Description?.Trim() };
                db.ExpenseCategories.Add(entity);
                await db.SaveChangesAsync();
                return Results.Created($"/tenant/{companyId}/finance/expense-categories/{entity.ExpenseCategoryId}", entity);
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);

            tenant.MapPost("/expenses", async (
                int companyId, RecordExpenseDto req, ClaimsPrincipal user, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                var tx = await new FinanceService(db).RecordExpenseAsync(req, user.ToActor());
                return Results.Created($"/tenant/{companyId}/finance/transactions/{tx.FinancialTransactionId}", tx);
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);

            tenant.MapGet("/payables", async (int companyId, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                return Results.Ok(await db.AccountsPayable.AsNoTracking().OrderByDescending(x => x.IssueDate).ToListAsync());
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);

            tenant.MapPost("/payables", async (
                int companyId, CreatePayableDto req, ClaimsPrincipal user, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                var ap = await new FinanceService(db).CreatePayableAsync(req, user.ToActor());
                return Results.Created($"/tenant/{companyId}/finance/payables/{ap.AccountPayableId}", ap);
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);

            tenant.MapPost("/payables/{id:int}/payments", async (
                int companyId, int id, RecordPaymentDto req, ClaimsPrincipal user, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                return Results.Ok(await new FinanceService(db).RecordPaymentAsync("AP", id, req, user.ToActor()));
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);

            tenant.MapGet("/receivables", async (int companyId, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                return Results.Ok(await db.AccountsReceivable.AsNoTracking().OrderByDescending(x => x.IssueDate).ToListAsync());
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);

            tenant.MapPost("/receivables", async (
                int companyId, CreateReceivableDto req, ClaimsPrincipal user, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                var ar = await new FinanceService(db).CreateReceivableAsync(req, user.ToActor());
                return Results.Created($"/tenant/{companyId}/finance/receivables/{ar.AccountReceivableId}", ar);
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);

            tenant.MapPost("/receivables/{id:int}/payments", async (
                int companyId, int id, RecordPaymentDto req, ClaimsPrincipal user, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                return Results.Ok(await new FinanceService(db).RecordPaymentAsync("AR", id, req, user.ToActor()));
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);

            tenant.MapGet("/payments", async (int companyId, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                return Results.Ok(await db.PaymentRecords.AsNoTracking().OrderByDescending(x => x.PaymentDate).Take(500).ToListAsync());
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);
        }
    }
}

