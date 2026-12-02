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
        public async Task<IActionResult> GetCustomers(int companyId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var customers = await db.Customers.AsNoTracking().OrderBy(x => x.CustomerId).ToListAsync();
            return Ok(customers);
        }

        [HttpPost]
        public async Task<IActionResult> CreateCustomer(int companyId, [FromBody] Customer customer)
        {
            await using var db = await _factory.CreateAsync(companyId);
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            if (string.IsNullOrWhiteSpace(customer.CustomerCode) ||
                customer.CustomerCode.Equals("AUTO", StringComparison.OrdinalIgnoreCase))
            {
                customer.CustomerCode = await CodeGeneratorService.NextCodeAsync(db, "Customer", "CUS");
            }
            db.Customers.Add(customer);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Created($"/tenant/{companyId}/customers/{customer.CustomerId}", customer);
        }
    }
}

