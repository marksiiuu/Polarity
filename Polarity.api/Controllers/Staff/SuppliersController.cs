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
        [Authorize(Policy = Policies.AnyRole)]
        public async Task<IActionResult> GetSuppliers(int companyId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var suppliers = await db.Suppliers.AsNoTracking().OrderBy(x => x.SupplierId).ToListAsync();
            return Ok(suppliers);
        }

        [HttpPost]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> CreateSupplier(int companyId, [FromBody] Supplier supplier)
        {
            if (string.IsNullOrWhiteSpace(supplier.SupplierName))
                throw new BusinessRuleException("Supplier name is required.");
            supplier.ContactNumber = ContactValidator.NormalizeOrThrow(supplier.ContactNumber);

            await using var db = await _factory.CreateAsync(companyId);
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            supplier.SupplierId = 0;
            supplier.SupplierCode = await CodeGeneratorService.NextCodeAsync(db, "Supplier", "SUP");
            supplier.SupplierName = supplier.SupplierName.Trim();
            supplier.ContactPerson = supplier.ContactPerson?.Trim();
            supplier.EmailAddress = supplier.EmailAddress?.Trim();
            supplier.Address = supplier.Address?.Trim();
            supplier.TinNumber = string.IsNullOrWhiteSpace(supplier.TinNumber) ? null : supplier.TinNumber.Trim();
            supplier.IsActive = true;
            db.Suppliers.Add(supplier);
            AuditTrailService.Record(db, User.ToActor(), "Supplier Created", "Supplier", supplier.SupplierCode, supplier.SupplierName,
                module: "Suppliers", transactionReference: supplier.SupplierCode,
                newValues: AuditTrailService.Snapshot(new { supplier.SupplierCode, supplier.SupplierName, supplier.IsVatRegistered, supplier.TinNumber }));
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
            if (update.CreditLimit < 0 || update.PaymentTermsDays < 0)
                throw new BusinessRuleException("Credit limit and payment terms cannot be negative.");

            await using var db = await _factory.CreateAsync(companyId);
            var entity = await db.Suppliers.FindAsync(supplierId)
                ?? throw BusinessRuleException.NotFound("Supplier not found.");

            var oldSnap = AuditTrailService.Snapshot(new { entity.SupplierName, entity.ContactPerson, entity.ContactNumber, entity.EmailAddress, entity.IsVatRegistered, entity.TinNumber, entity.CreditLimit, entity.PaymentTermsDays, entity.IsActive });
            entity.SupplierName = update.SupplierName.Trim();
            entity.ContactPerson = update.ContactPerson?.Trim();
            entity.ContactNumber = ContactValidator.NormalizeOrThrow(update.ContactNumber);
            entity.EmailAddress = update.EmailAddress?.Trim();
            entity.Address = update.Address?.Trim();
            entity.IsVatRegistered = update.IsVatRegistered;
            entity.TinNumber = string.IsNullOrWhiteSpace(update.TinNumber) ? null : update.TinNumber.Trim();
            entity.CreditLimit = Math.Round(update.CreditLimit, 2);
            entity.PaymentTermsDays = update.PaymentTermsDays > 0 ? update.PaymentTermsDays : 30;
            entity.IsActive = update.IsActive;

            AuditTrailService.Record(db, User.ToActor(), "Supplier Updated", "Supplier", entity.SupplierCode, entity.SupplierName,
                module: "Suppliers", transactionReference: entity.SupplierCode,
                oldValues: oldSnap,
                newValues: AuditTrailService.Snapshot(new { entity.SupplierName, entity.ContactPerson, entity.ContactNumber, entity.EmailAddress, entity.IsVatRegistered, entity.TinNumber, entity.CreditLimit, entity.PaymentTermsDays, entity.IsActive }));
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

