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
    [Route("tenant/{companyId:int}/inventory")]
    [Authorize(Policy = Policies.TenantAccess)]
    public class InventoryController : ControllerBase
    {
        private readonly ITenantDbContextFactory _factory;

        public InventoryController(ITenantDbContextFactory factory)
        {
            _factory = factory;
        }

        [HttpGet]
        [Authorize(Policy = Policies.AnyRole)]
        public async Task<IActionResult> GetInventory(int companyId, [FromQuery] int? branchId = null)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var inventories = await db.Inventories.AsNoTracking()
                .Include(x => x.Product)
                .OrderBy(x => x.InventoryId)
                .ToListAsync();
            if (!branchId.HasValue)
                return Ok(inventories);

            var branchMap = await db.BranchInventories.AsNoTracking()
                .Where(bi => bi.BranchId == branchId.Value)
                .ToDictionaryAsync(bi => bi.ProductId);

            foreach (var inv in inventories)
            {
                if (branchMap.TryGetValue(inv.ProductId, out var bi))
                {
                    inv.QuantityOnHand = bi.QuantityOnHand;
                    if (bi.ReorderLevel > 0) inv.ReorderLevel = bi.ReorderLevel;
                    inv.LastUpdatedAt = bi.LastUpdatedAt;
                }
                else
                {
                    inv.QuantityOnHand = 0m;
                }
            }
            return Ok(inventories);
        }

        [HttpPost]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> CreateInventory(int companyId, [FromBody] Inventory inventory, [FromQuery] int? branchId = null)
        {
            if (inventory.QuantityOnHand < 0 || inventory.ReorderLevel < 0)
                throw new BusinessRuleException("Stock values cannot be negative.");

            await using var db = await _factory.CreateAsync(companyId);
            var product = await db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.ProductId == inventory.ProductId)
                ?? throw BusinessRuleException.NotFound("Product not found.");
            if (await db.Inventories.AnyAsync(i => i.ProductId == inventory.ProductId))
                throw BusinessRuleException.Conflict("An inventory record already exists for this product.");

            decimal initialQty = inventory.QuantityOnHand;
            inventory.InventoryId = 0;
            inventory.Product = null!;
            inventory.QuantityOnHand = 0m;
            inventory.LastUpdatedAt = DateTime.UtcNow;

            var actor = User.ToActor();
            int? effectiveBranchId = branchId ?? actor.BranchId;
            await using var tx = await db.Database.BeginTransactionAsync();
            db.Inventories.Add(inventory);
            await db.SaveChangesAsync();

            if (initialQty != 0)
            {
                await StockLedger.ChangeStockAsync(db, inventory.ProductId, initialQty,
                    StockMovementTypes.InitialStock, actor, notes: "Initial stock setup", branchId: effectiveBranchId);
                inventory.QuantityOnHand = initialQty;
                if (effectiveBranchId.HasValue && inventory.ReorderLevel > 0)
                {
                    var bi = await db.BranchInventories.FirstOrDefaultAsync(x => x.BranchId == effectiveBranchId.Value && x.ProductId == inventory.ProductId);
                    if (bi != null) bi.ReorderLevel = inventory.ReorderLevel;
                }
            }

            AuditTrailService.Record(db, actor, "Inventory Created", "Inventory", inventory.ProductId.ToString(),
                $"{product.ProductCode} • {product.ProductName} • Qty {initialQty:0.##}, Reorder {inventory.ReorderLevel:0.##}",
                module: "Inventory", transactionReference: product.ProductCode,
                newValues: AuditTrailService.Snapshot(new { QuantityOnHand = initialQty, inventory.ReorderLevel, BranchId = effectiveBranchId }),
                branchId: effectiveBranchId);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Created($"/tenant/{companyId}/inventory/{inventory.InventoryId}", inventory);
        }

        [HttpPut("{productId:int}")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> UpdateInventory(int companyId, int productId, [FromBody] Inventory updatedInventory, [FromQuery] int? branchId = null)
        {
            if (updatedInventory.QuantityOnHand < 0 || updatedInventory.ReorderLevel < 0)
                throw new BusinessRuleException("Stock values cannot be negative.");

            await using var db = await _factory.CreateAsync(companyId);
            var inventory = await db.Inventories.FirstOrDefaultAsync(x => x.ProductId == productId);
            if (inventory == null) return NotFound("Inventory record not found.");
            var product = await db.Products.AsNoTracking().FirstOrDefaultAsync(p => p.ProductId == productId);

            var actor = User.ToActor();
            int? effectiveBranchId = branchId ?? actor.BranchId;
            if (effectiveBranchId.HasValue && !await db.Branches.AsNoTracking().AnyAsync(b => b.BranchId == effectiveBranchId.Value))
                effectiveBranchId = null;

            BranchInventory? branchInv = effectiveBranchId.HasValue
                ? await db.BranchInventories.FirstOrDefaultAsync(x => x.BranchId == effectiveBranchId.Value && x.ProductId == productId)
                : null;

            decimal oldQty = effectiveBranchId.HasValue ? (branchInv?.QuantityOnHand ?? 0m) : inventory.QuantityOnHand;
            decimal oldReorder = branchInv != null && branchInv.ReorderLevel > 0 ? branchInv.ReorderLevel : inventory.ReorderLevel;
            decimal difference = updatedInventory.QuantityOnHand - oldQty;

            await using var tx = await db.Database.BeginTransactionAsync();
            if (!effectiveBranchId.HasValue || inventory.ReorderLevel == 0)
                inventory.ReorderLevel = updatedInventory.ReorderLevel;
            inventory.LastUpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();

            decimal afterQty = oldQty;
            if (difference != 0)
            {
                afterQty = await StockLedger.ChangeStockAsync(db, productId, difference,
                    StockMovementTypes.Adjustment, actor, notes: "Edited from inventory management", branchId: effectiveBranchId);
                if (!effectiveBranchId.HasValue)
                    inventory.QuantityOnHand = afterQty;
            }

            if (effectiveBranchId.HasValue)
            {
                branchInv ??= await db.BranchInventories.FirstOrDefaultAsync(x => x.BranchId == effectiveBranchId.Value && x.ProductId == productId);
                if (branchInv != null)
                {
                    branchInv.ReorderLevel = updatedInventory.ReorderLevel;
                    branchInv.LastUpdatedAt = DateTime.UtcNow;
                }
                else if (updatedInventory.ReorderLevel > 0)
                {
                    db.BranchInventories.Add(new BranchInventory
                    {
                        BranchId = effectiveBranchId.Value,
                        ProductId = productId,
                        QuantityOnHand = 0m,
                        ReorderLevel = updatedInventory.ReorderLevel,
                        LastUpdatedAt = DateTime.UtcNow
                    });
                }
            }

            AuditTrailService.Record(db, actor, "Inventory Updated", "Inventory", productId.ToString(),
                $"Qty {updatedInventory.QuantityOnHand:0.##} ({difference:+0.##;-0.##;0}), reorder level {updatedInventory.ReorderLevel:0.##}",
                module: "Inventory", transactionReference: product?.ProductCode,
                oldValues: AuditTrailService.Snapshot(new { QuantityOnHand = oldQty, ReorderLevel = oldReorder, BranchId = effectiveBranchId }),
                newValues: AuditTrailService.Snapshot(new { updatedInventory.QuantityOnHand, updatedInventory.ReorderLevel, BranchId = effectiveBranchId }),
                branchId: effectiveBranchId);

            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Ok(new
            {
                inventory.InventoryId,
                inventory.ProductId,
                QuantityOnHand = updatedInventory.QuantityOnHand,
                updatedInventory.ReorderLevel,
                LastUpdatedAt = DateTime.UtcNow
            });
        }

        [HttpPost("{productId:int}/adjust")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> AdjustStock(int companyId, int productId, [FromBody] StockAdjustmentRequest request)
        {
            if (request.QuantityChange == 0)
                throw new BusinessRuleException("Adjustment quantity cannot be zero.");
            if (string.IsNullOrWhiteSpace(request.Reason))
                throw new BusinessRuleException("A reason is required for stock adjustments.");

            await using var db = await _factory.CreateAsync(companyId);
            var product = await db.Products.FindAsync(productId)
                ?? throw BusinessRuleException.NotFound("Product not found.");

            var actor = User.ToActor();
            int? effectiveBranchId = request.BranchId ?? actor.BranchId;
            await using var tx = await db.Database.BeginTransactionAsync();
            var after = await StockLedger.ChangeStockAsync(db, productId, request.QuantityChange,
                StockMovementTypes.Adjustment, actor, notes: request.Reason.Trim(), branchId: effectiveBranchId);
            AuditTrailService.Record(db, actor, "Stock Adjusted", "Inventory", productId.ToString(),
                $"{product.ProductName}: {request.QuantityChange:+0.##;-0.##} → {after:0.##}. Reason: {request.Reason.Trim()}",
                module: "Inventory", transactionReference: product.ProductCode, branchId: effectiveBranchId);
            await db.SaveChangesAsync();
            await tx.CommitAsync();

            return Ok(new { productId, quantityOnHand = after });
        }

        [HttpGet("movements")]
        [Authorize(Policy = Policies.AnyRole)]
        public async Task<IActionResult> GetMovements(int companyId, [FromQuery] int? productId, [FromQuery] int? take, [FromQuery] int? branchId = null)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var q = db.StockMovements.AsNoTracking().AsQueryable();
            if (productId.HasValue) q = q.Where(m => m.ProductId == productId);
            if (branchId.HasValue) q = q.Where(m => m.BranchId == branchId.Value);

            var list = await (
                from m in q
                join p in db.Products on m.ProductId equals p.ProductId
                orderby m.MovementDate descending
                select new
                {
                    m.StockMovementId, m.MovementDate, m.ProductId, p.ProductCode, p.ProductName,
                    m.MovementType, m.Quantity, m.QuantityAfter, m.ReferenceNumber, m.Notes, m.PerformedBy, m.BranchId
                }).Take(Math.Clamp(take ?? 300, 1, 2000)).ToListAsync();

            return Ok(list);
        }
    }
}

