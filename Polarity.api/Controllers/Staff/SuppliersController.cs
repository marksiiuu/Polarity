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
            var now = DateTime.UtcNow;
            var openAps = await db.AccountsPayable.AsNoTracking()
                .Where(a => a.SupplierId != null && a.Status != BalanceStatus.Paid && a.TotalAmount > a.PaidAmount)
                .Select(a => new
                {
                    SupplierId = a.SupplierId!.Value,
                    Balance = a.TotalAmount - a.PaidAmount,
                    IsOverdue = a.Status == BalanceStatus.Overdue || a.DueDate < now
                })
                .ToListAsync();

            var apLookup = openAps
                .GroupBy(x => x.SupplierId)
                .ToDictionary(g => g.Key, g => new
                {
                    OpenBalance = g.Sum(x => x.Balance),
                    OverdueBalance = g.Where(x => x.IsOverdue).Sum(x => x.Balance),
                    OverdueCount = g.Count(x => x.IsOverdue)
                });

            foreach (var s in suppliers)
            {
                if (apLookup.TryGetValue(s.SupplierId, out var ap))
                {
                    s.OpenApBalance = ap.OpenBalance;
                    s.OverdueApBalance = ap.OverdueBalance;
                    s.OverdueApCount = ap.OverdueCount;
                }
            }

            return Ok(suppliers);
        }

        [HttpPost]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> CreateSupplier(int companyId, [FromBody] Supplier supplier)
        {
            if (string.IsNullOrWhiteSpace(supplier.SupplierName))
                throw new BusinessRuleException("Supplier name is required.");
            if (supplier.CreditLimit < 0 || supplier.PaymentTermsDays < 0)
                throw new BusinessRuleException("Credit limit and payment terms cannot be negative.");
            supplier.ContactNumber = ContactValidator.NormalizeOrThrow(supplier.ContactNumber);
            supplier.CreditLimit = Math.Round(supplier.CreditLimit, 2);
            supplier.PaymentTermsDays = supplier.PaymentTermsDays > 0 ? supplier.PaymentTermsDays : 30;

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
                newValues: AuditTrailService.Snapshot(new { supplier.SupplierCode, supplier.SupplierName, supplier.IsVatRegistered, supplier.TinNumber, supplier.CreditLimit, supplier.PaymentTermsDays, supplier.CreditHold }));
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

            string oldName = entity.SupplierName;
            var oldSnap = AuditTrailService.Snapshot(new { entity.SupplierName, entity.ContactPerson, entity.ContactNumber, entity.EmailAddress, entity.IsVatRegistered, entity.TinNumber, entity.CreditLimit, entity.PaymentTermsDays, entity.CreditHold, entity.IsActive });

            await using var tx = await db.Database.BeginTransactionAsync();
            entity.SupplierName = update.SupplierName.Trim();
            entity.ContactPerson = update.ContactPerson?.Trim();
            entity.ContactNumber = ContactValidator.NormalizeOrThrow(update.ContactNumber);
            entity.EmailAddress = update.EmailAddress?.Trim();
            entity.Address = update.Address?.Trim();
            entity.IsVatRegistered = update.IsVatRegistered;
            entity.TinNumber = string.IsNullOrWhiteSpace(update.TinNumber) ? null : update.TinNumber.Trim();
            entity.CreditLimit = Math.Round(update.CreditLimit, 2);
            entity.PaymentTermsDays = update.PaymentTermsDays > 0 ? update.PaymentTermsDays : 30;
            entity.CreditHold = update.CreditHold;
            entity.IsActive = update.IsActive;

            AuditTrailService.Record(db, User.ToActor(), "Supplier Updated", "Supplier", entity.SupplierCode, entity.SupplierName,
                module: "Suppliers", transactionReference: entity.SupplierCode,
                oldValues: oldSnap,
                newValues: AuditTrailService.Snapshot(new { entity.SupplierName, entity.ContactPerson, entity.ContactNumber, entity.EmailAddress, entity.IsVatRegistered, entity.TinNumber, entity.CreditLimit, entity.PaymentTermsDays, entity.CreditHold, entity.IsActive }));
            await db.SaveChangesAsync();
            if (!string.Equals(oldName, entity.SupplierName, StringComparison.Ordinal))
                await ReferenceSyncService.SyncSupplierNameAsync(db, entity.SupplierId, entity.SupplierName);
            await tx.CommitAsync();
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

