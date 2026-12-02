using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Polarity.api.Security;
using Polarity.domain.entities;
using Polarity.infrastructure.services;

namespace Polarity.api.Controllers
{
    [ApiController]
    [Route("tenant/{companyId:int}/suppliers")]
    [Authorize(Policy = Policies.TenantAccess)]
    [RequiresModule(ErpModules.Suppliers)]
    public class SuppliersController : ControllerBase
    {
        private readonly ITenantDbContextFactory _factory;

        public SuppliersController(ITenantDbContextFactory factory)
        {
            _factory = factory;
        }

        [HttpGet]
        public async Task<IActionResult> GetSuppliers(int companyId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var suppliers = await db.Suppliers.AsNoTracking().OrderBy(x => x.SupplierId).ToListAsync();
            return Ok(suppliers);
        }

        [HttpPost]
        public async Task<IActionResult> CreateSupplier(int companyId, [FromBody] Supplier supplier)
        {
            await using var db = await _factory.CreateAsync(companyId);
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            if (string.IsNullOrWhiteSpace(supplier.SupplierCode) ||
                supplier.SupplierCode.Equals("AUTO", StringComparison.OrdinalIgnoreCase))
            {
                supplier.SupplierCode = await CodeGeneratorService.NextCodeAsync(db, "Supplier", "SUP");
            }
            db.Suppliers.Add(supplier);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Created($"/tenant/{companyId}/suppliers/{supplier.SupplierId}", supplier);
        }
    }
}

