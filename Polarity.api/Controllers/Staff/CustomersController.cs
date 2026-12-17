using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Polarity.api.Security;
using Polarity.domain.entities;
using Polarity.infrastructure.services;

namespace Polarity.api.Controllers
{
    [ApiController]
    [Route("tenant/{companyId:int}/customers")]
    [Authorize(Policy = Policies.TenantAccess)]
    public class CustomersController : ControllerBase
    {
        private readonly ITenantDbContextFactory _factory;

        public CustomersController(ITenantDbContextFactory factory)
        {
            _factory = factory;
        }

        [HttpGet]
        [Authorize(Policy = Policies.AnyRole)]
        public async Task<IActionResult> GetCustomers(int companyId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var customers = await db.Customers.AsNoTracking().OrderBy(x => x.CustomerId).ToListAsync();
            var now = DateTime.UtcNow;
            var openArs = await db.AccountsReceivable.AsNoTracking()
                .Where(a => a.CustomerId != null && a.Status != BalanceStatus.Paid && a.TotalAmount > a.PaidAmount)
                .Select(a => new
                {
                    CustomerId = a.CustomerId!.Value,
                    Balance = a.TotalAmount - a.PaidAmount,
                    IsOverdue = a.Status == BalanceStatus.Overdue || a.DueDate < now
                })
                .ToListAsync();

            var arLookup = openArs
                .GroupBy(x => x.CustomerId)
                .ToDictionary(g => g.Key, g => new
                {
                    OpenBalance = g.Sum(x => x.Balance),
                    OverdueBalance = g.Where(x => x.IsOverdue).Sum(x => x.Balance),
                    OverdueCount = g.Count(x => x.IsOverdue)
                });

            foreach (var c in customers)
            {
                if (arLookup.TryGetValue(c.CustomerId, out var ar))
                {
                    c.OpenArBalance = ar.OpenBalance;
                    c.OverdueArBalance = ar.OverdueBalance;
                    c.OverdueArCount = ar.OverdueCount;
                }
            }

            return Ok(customers);
        }

        [HttpPost]
        [Authorize(Policy = Policies.AnyRole)]
        public async Task<IActionResult> CreateCustomer(int companyId, [FromBody] Customer customer)
        {
            customer.CustomerName = PersonNameValidator.NormalizeOrThrow(customer.CustomerName, "Customer full name");
            if (customer.CreditLimit < 0 || customer.PaymentTermsDays < 0)
                throw new BusinessRuleException("Credit limit and payment terms cannot be negative.");
            customer.ContactNumber = ContactValidator.NormalizeOrThrow(customer.ContactNumber);
            customer.CreditLimit = Math.Round(customer.CreditLimit, 2);
            customer.PaymentTermsDays = customer.PaymentTermsDays > 0 ? customer.PaymentTermsDays : 30;

            await using var db = await _factory.CreateAsync(companyId);
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            customer.CustomerId = 0;
            customer.CustomerCode = await CodeGeneratorService.NextCodeAsync(db, "Customer", "CUS");
            customer.EmailAddress = customer.EmailAddress?.Trim();
            customer.Address = customer.Address?.Trim();
            customer.IsActive = true;
            db.Customers.Add(customer);
            AuditTrailService.Record(db, User.ToActor(), "Customer Created", "Customer", customer.CustomerCode, customer.CustomerName,
                module: "Customers", transactionReference: customer.CustomerCode,
                newValues: AuditTrailService.Snapshot(new { customer.CustomerCode, customer.CustomerName, customer.ContactNumber }));
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Created($"/tenant/{companyId}/customers/{customer.CustomerId}", customer);
        }

        [HttpPut("{customerId:int}")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> UpdateCustomer(int companyId, int customerId, [FromBody] Customer update)
        {
            string cleanName = PersonNameValidator.NormalizeOrThrow(update.CustomerName, "Customer full name");
            if (update.CreditLimit < 0 || update.PaymentTermsDays < 0)
                throw new BusinessRuleException("Credit limit and payment terms cannot be negative.");

            await using var db = await _factory.CreateAsync(companyId);
            var entity = await db.Customers.FindAsync(customerId)
                ?? throw BusinessRuleException.NotFound("Customer not found.");

            string oldName = entity.CustomerName;
            var oldSnap = AuditTrailService.Snapshot(new { entity.CustomerName, entity.ContactNumber, entity.EmailAddress, entity.CreditLimit, entity.PaymentTermsDays, entity.CreditHold, entity.IsActive });

            await using var tx = await db.Database.BeginTransactionAsync();
            entity.CustomerName = cleanName;
            entity.ContactNumber = ContactValidator.NormalizeOrThrow(update.ContactNumber);
            entity.EmailAddress = update.EmailAddress?.Trim();
            entity.Address = update.Address?.Trim();
            entity.CreditLimit = Math.Round(update.CreditLimit, 2);
            entity.PaymentTermsDays = update.PaymentTermsDays > 0 ? update.PaymentTermsDays : 30;
            entity.CreditHold = update.CreditHold;
            entity.IsActive = update.IsActive;

            AuditTrailService.Record(db, User.ToActor(), "Customer Updated", "Customer", entity.CustomerCode, entity.CustomerName,
                module: "Customers", transactionReference: entity.CustomerCode,
                oldValues: oldSnap,
                newValues: AuditTrailService.Snapshot(new { entity.CustomerName, entity.ContactNumber, entity.EmailAddress, entity.CreditLimit, entity.PaymentTermsDays, entity.CreditHold, entity.IsActive }));
            await db.SaveChangesAsync();
            if (!string.Equals(oldName, entity.CustomerName, StringComparison.Ordinal))
                await ReferenceSyncService.SyncCustomerNameAsync(db, entity.CustomerId, entity.CustomerName);
            await tx.CommitAsync();
            return Ok(entity);
        }

        [HttpPut("{customerId:int}/toggle-active")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> ToggleCustomerActive(int companyId, int customerId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var entity = await db.Customers.FindAsync(customerId)
                ?? throw BusinessRuleException.NotFound("Customer not found.");

            entity.IsActive = !entity.IsActive;
            StockLedger.Audit(db, User.ToActor(), entity.IsActive ? "Customer Restored" : "Customer Archived",
                "Customer", entity.CustomerCode, entity.CustomerName);
            await db.SaveChangesAsync();
            return Ok(entity);
        }
    }
}

