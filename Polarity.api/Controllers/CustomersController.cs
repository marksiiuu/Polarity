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
            return Ok(customers);
        }

        [HttpPost]
        [Authorize(Policy = Policies.AnyRole)]
        public async Task<IActionResult> CreateCustomer(int companyId, [FromBody] Customer customer)
        {
            if (string.IsNullOrWhiteSpace(customer.CustomerName))
                throw new BusinessRuleException("Customer name is required.");
            customer.ContactNumber = ContactValidator.NormalizeOrThrow(customer.ContactNumber);

            await using var db = await _factory.CreateAsync(companyId);
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            customer.CustomerCode = await CodeGeneratorService.NextCodeAsync(db, "Customer", "CUS");
            customer.CustomerName = customer.CustomerName.Trim();
            customer.EmailAddress = customer.EmailAddress?.Trim();
            customer.Address = customer.Address?.Trim();
            customer.IsActive = true;
            db.Customers.Add(customer);
            StockLedger.Audit(db, User.ToActor(), "Customer Created", "Customer", customer.CustomerCode, customer.CustomerName);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Created($"/tenant/{companyId}/customers/{customer.CustomerId}", customer);
        }

        [HttpPut("{customerId:int}")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> UpdateCustomer(int companyId, int customerId, [FromBody] Customer update)
        {
            if (string.IsNullOrWhiteSpace(update.CustomerName))
                throw new BusinessRuleException("Customer name is required.");

            await using var db = await _factory.CreateAsync(companyId);
            var entity = await db.Customers.FindAsync(customerId)
                ?? throw BusinessRuleException.NotFound("Customer not found.");

            entity.CustomerName = update.CustomerName.Trim();
            entity.ContactNumber = ContactValidator.NormalizeOrThrow(update.ContactNumber);
            entity.EmailAddress = update.EmailAddress?.Trim();
            entity.Address = update.Address?.Trim();
            entity.IsActive = update.IsActive;

            StockLedger.Audit(db, User.ToActor(), "Customer Updated", "Customer", entity.CustomerCode, entity.CustomerName);
            await db.SaveChangesAsync();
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

