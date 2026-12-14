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
        public async Task<IActionResult> GetInventory(int companyId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var inventories = await db.Inventories.AsNoTracking()
                .Include(x => x.Product)
                .OrderBy(x => x.InventoryId)
                .ToListAsync();
            return Ok(inventories);
        }

        [HttpPost]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> CreateInventory(int companyId, [FromBody] Inventory inventory)
        {
            if (inventory.QuantityOnHand < 0 || inventory.ReorderLevel < 0)
                throw new BusinessRuleException("Stock values cannot be negative.");

            await using var db = await _factory.CreateAsync(companyId);
            if (!await db.Products.AnyAsync(p => p.ProductId == inventory.ProductId))
                throw BusinessRuleException.NotFound("Product not found.");
            if (await db.Inventories.AnyAsync(i => i.ProductId == inventory.ProductId))
                throw BusinessRuleException.Conflict("An inventory record already exists for this product.");
            db.Inventories.Add(inventory);

            if (inventory.QuantityOnHand != 0)
            {
                db.StockMovements.Add(new StockMovement
                {
                    ProductId = inventory.ProductId,
                    MovementType = StockMovementTypes.InitialStock,
                    Quantity = inventory.QuantityOnHand,
                    QuantityAfter = inventory.QuantityOnHand,
                    PerformedByUserId = User.ToActor().UserId,
                    PerformedBy = User.ToActor().Name
                });
            }

            await db.SaveChangesAsync();
            return Created($"/tenant/{companyId}/inventory/{inventory.InventoryId}", inventory);
        }

        [HttpPut("{productId:int}")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> UpdateInventory(int companyId, int productId, [FromBody] Inventory updatedInventory)
        {
            if (updatedInventory.QuantityOnHand < 0 || updatedInventory.ReorderLevel < 0)
                throw new BusinessRuleException("Stock values cannot be negative.");

            await using var db = await _factory.CreateAsync(companyId);
            var inventory = await db.Inventories.FirstOrDefaultAsync(x => x.ProductId == productId);
            if (inventory == null) return NotFound("Inventory record not found.");

            decimal difference = updatedInventory.QuantityOnHand - inventory.QuantityOnHand;
            inventory.QuantityOnHand = updatedInventory.QuantityOnHand;
            inventory.ReorderLevel = updatedInventory.ReorderLevel;
            inventory.LastUpdatedAt = DateTime.UtcNow;

            var actor = User.ToActor();
            if (difference != 0)
            {
                db.StockMovements.Add(new StockMovement
                {
                    ProductId = productId,
                    MovementType = StockMovementTypes.Adjustment,
                    Quantity = difference,
                    QuantityAfter = inventory.QuantityOnHand,
                    Notes = "Edited from product form",
                    PerformedByUserId = actor.UserId,
                    PerformedBy = actor.Name
                });
            }
            StockLedger.Audit(db, actor, "Inventory Updated", "Inventory", productId.ToString(),
                $"Qty {inventory.QuantityOnHand:0.##} ({difference:+0.##;-0.##;0}), reorder level {inventory.ReorderLevel:0.##}");

            await db.SaveChangesAsync();
            return Ok(inventory);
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
            await using var tx = await db.Database.BeginTransactionAsync();
            var after = await StockLedger.ChangeStockAsync(db, productId, request.QuantityChange,
                StockMovementTypes.Adjustment, actor, notes: request.Reason.Trim());
            StockLedger.Audit(db, actor, "Stock Adjusted", "Inventory", productId.ToString(),
                $"{product.ProductName}: {request.QuantityChange:+0.##;-0.##} → {after:0.##}. Reason: {request.Reason.Trim()}");
            await db.SaveChangesAsync();
            await tx.CommitAsync();

            return Ok(new { productId, quantityOnHand = after });
        }

        [HttpGet("movements")]
        [Authorize(Policy = Policies.AnyRole)]
        public async Task<IActionResult> GetMovements(int companyId, [FromQuery] int? productId, [FromQuery] int? take)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var q = db.StockMovements.AsNoTracking().AsQueryable();
            if (productId.HasValue) q = q.Where(m => m.ProductId == productId);

            var list = await (
                from m in q
                join p in db.Products on m.ProductId equals p.ProductId
                orderby m.MovementDate descending
                select new
                {
                    m.StockMovementId, m.MovementDate, m.ProductId, p.ProductCode, p.ProductName,
                    m.MovementType, m.Quantity, m.QuantityAfter, m.ReferenceNumber, m.Notes, m.PerformedBy
                }).Take(Math.Clamp(take ?? 300, 1, 2000)).ToListAsync();

            return Ok(list);
        }
    }
}

