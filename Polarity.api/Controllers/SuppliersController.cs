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
            if (string.IsNullOrWhiteSpace(supplier.SupplierName))
                throw new BusinessRuleException("Supplier name is required.");
            supplier.ContactNumber = ContactValidator.NormalizeOrThrow(supplier.ContactNumber);

            await using var db = await _factory.CreateAsync(companyId);
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            supplier.SupplierCode = await CodeGeneratorService.NextCodeAsync(db, "Supplier", "SUP");
            supplier.SupplierName = supplier.SupplierName.Trim();
            supplier.ContactPerson = supplier.ContactPerson?.Trim();
            supplier.EmailAddress = supplier.EmailAddress?.Trim();
            supplier.Address = supplier.Address?.Trim();
            supplier.TinNumber = string.IsNullOrWhiteSpace(supplier.TinNumber) ? null : supplier.TinNumber.Trim();
            supplier.IsActive = true;
            db.Suppliers.Add(supplier);
            StockLedger.Audit(db, User.ToActor(), "Supplier Created", "Supplier", supplier.SupplierCode, supplier.SupplierName);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Created($"/tenant/{companyId}/suppliers/{supplier.SupplierId}", supplier);
        }

        [HttpPut("{supplierId:int}")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> UpdateSupplier(int companyId, int supplierId, [FromBody] Supplier update)
        {
            if (string.IsNullOrWhiteSpace(update.SupplierName))
                throw new BusinessRuleException("Supplier name is required.");

            await using var db = await _factory.CreateAsync(companyId);
            var entity = await db.Suppliers.FindAsync(supplierId)
                ?? throw BusinessRuleException.NotFound("Supplier not found.");

            entity.SupplierName = update.SupplierName.Trim();
            entity.ContactPerson = update.ContactPerson?.Trim();
            entity.ContactNumber = ContactValidator.NormalizeOrThrow(update.ContactNumber);
            entity.EmailAddress = update.EmailAddress?.Trim();
            entity.Address = update.Address?.Trim();
            entity.IsVatRegistered = update.IsVatRegistered;
            entity.TinNumber = string.IsNullOrWhiteSpace(update.TinNumber) ? null : update.TinNumber.Trim();
            entity.IsActive = update.IsActive;

            StockLedger.Audit(db, User.ToActor(), "Supplier Updated", "Supplier", entity.SupplierCode, entity.SupplierName);
            await db.SaveChangesAsync();
            return Ok(entity);
        }

        [HttpPut("{supplierId:int}/toggle-active")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> ToggleSupplierActive(int companyId, int supplierId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var entity = await db.Suppliers.FindAsync(supplierId)
                ?? throw BusinessRuleException.NotFound("Supplier not found.");

            entity.IsActive = !entity.IsActive;
            StockLedger.Audit(db, User.ToActor(), entity.IsActive ? "Supplier Restored" : "Supplier Archived",
                "Supplier", entity.SupplierCode, entity.SupplierName);
            await db.SaveChangesAsync();
            return Ok(entity);
        }
    }
}

