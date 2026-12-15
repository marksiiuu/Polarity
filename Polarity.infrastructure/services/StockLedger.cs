using Microsoft.EntityFrameworkCore;
using Polarity.domain.entities;
using Polarity.infrastructure.data;

namespace Polarity.infrastructure.services
{
    /// <summary>
    /// Stock helpers shared by POS, inventory adjustments and (later) procurement.
    /// Every quantity change goes through here so a StockMovement is always written.
    /// Callers own the surrounding database transaction and SaveChanges.
    /// </summary>
    public static class StockLedger
    {
        /// <summary>
        /// Atomically changes stock. For negative changes the update only succeeds
        /// if enough stock exists (checked in the UPDATE statement itself, so two
        /// concurrent sales cannot oversell). Returns the new quantity.
        /// </summary>
        public static async Task<decimal> ChangeStockAsync(
            TenantErpDbContext db,
            int productId,
            decimal change,
            string movementType,
            Actor actor,
            string? referenceType = null,
            int? referenceId = null,
            string? referenceNumber = null,
            string? notes = null,
            decimal? unitCost = null,
            decimal? costAfter = null,
            int? branchId = null)
        {
            int? effectiveBranchId = branchId ?? actor.BranchId;
            var inventoryId = await db.Inventories
                .Where(x => x.ProductId == productId)
                .OrderBy(x => x.InventoryId)
                .Select(x => (int?)x.InventoryId)
                .FirstOrDefaultAsync();

            if (inventoryId == null)
            {
                if (change < 0)
                    throw new BusinessRuleException(
                        $"Product #{productId} has no inventory record.");

                var created = new Inventory
                {
                    ProductId = productId,
                    QuantityOnHand = 0,
                    ReorderLevel = 0,
                    LastUpdatedAt = DateTime.UtcNow
                };
                db.Inventories.Add(created);
                await db.SaveChangesAsync();
                inventoryId = created.InventoryId;
            }

            var now = DateTime.UtcNow;

            if (effectiveBranchId.HasValue && await db.Branches.AsNoTracking().AnyAsync(b => b.BranchId == effectiveBranchId.Value))
            {
                var branchInv = await db.BranchInventories
                    .FirstOrDefaultAsync(x => x.BranchId == effectiveBranchId.Value && x.ProductId == productId);

                if (change < 0)
                {
                    decimal needed = -change;
                    if (branchInv != null)
                    {
                        if (branchInv.QuantityOnHand < needed)
                        {
                            var prodName = await db.Products.Where(p => p.ProductId == productId)
                                .Select(p => p.ProductName).FirstOrDefaultAsync() ?? $"Product #{productId}";
                            throw BusinessRuleException.Conflict(
                                $"Insufficient stock in selected branch for '{prodName}'. Branch available: {branchInv.QuantityOnHand:0.##}, requested: {needed:0.##}.");
                        }
                        branchInv.QuantityOnHand -= needed;
                        branchInv.LastUpdatedAt = now;
                    }
                    else
                    {
                        bool branchTrackedElsewhere = await db.BranchInventories.AsNoTracking()
                            .AnyAsync(x => x.ProductId == productId && x.QuantityOnHand > 0);
                        if (branchTrackedElsewhere)
                        {
                            var prodName = await db.Products.Where(p => p.ProductId == productId)
                                .Select(p => p.ProductName).FirstOrDefaultAsync() ?? $"Product #{productId}";
                            throw BusinessRuleException.Conflict(
                                $"Insufficient stock in selected branch for '{prodName}'. Branch available: 0, requested: {needed:0.##}.");
                        }
                    }
                }
                else if (change > 0)
                {
                    if (branchInv == null)
                    {
                        db.BranchInventories.Add(new BranchInventory
                        {
                            BranchId = effectiveBranchId.Value,
                            ProductId = productId,
                            QuantityOnHand = change,
                            ReorderLevel = 0,
                            AverageCost = costAfter ?? unitCost ?? 0m,
                            LastUpdatedAt = now
                        });
                    }
                    else
                    {
                        branchInv.QuantityOnHand += change;
                        if (costAfter.HasValue)
                            branchInv.AverageCost = costAfter.Value;
                        branchInv.LastUpdatedAt = now;
                    }
                }
            }

            int affected;

            if (change < 0)
            {
                decimal needed = -change;
                affected = await db.Inventories
                    .Where(x => x.InventoryId == inventoryId && x.QuantityOnHand >= needed)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.QuantityOnHand, x => x.QuantityOnHand - needed)
                        .SetProperty(x => x.LastUpdatedAt, now));
            }
            else
            {
                affected = await db.Inventories
                    .Where(x => x.InventoryId == inventoryId)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(x => x.QuantityOnHand, x => x.QuantityOnHand + change)
                        .SetProperty(x => x.LastUpdatedAt, now));
            }

            if (affected == 0)
            {
                var available = await db.Inventories
                    .Where(x => x.InventoryId == inventoryId)
                    .Select(x => x.QuantityOnHand)
                    .FirstAsync();

                var name = await db.Products
                    .Where(x => x.ProductId == productId)
                    .Select(x => x.ProductName)
                    .FirstOrDefaultAsync() ?? $"Product #{productId}";

                throw BusinessRuleException.Conflict(
                    $"Insufficient stock for '{name}'. Available: {available:0.##}, requested: {-change:0.##}.");
            }

            var after = await db.Inventories
                .Where(x => x.InventoryId == inventoryId)
                .Select(x => x.QuantityOnHand)
                .FirstAsync();

            var prodCostInfo = await db.Products.AsNoTracking()
                .Where(x => x.ProductId == productId)
                .Select(x => new { x.AverageCost, x.CostPrice })
                .FirstOrDefaultAsync();
            decimal? effectiveUnitCost = unitCost ?? (prodCostInfo == null ? null : (prodCostInfo.AverageCost > 0 ? prodCostInfo.AverageCost : prodCostInfo.CostPrice));
            decimal? effectiveCostAfter = costAfter ?? (prodCostInfo == null ? null : (prodCostInfo.AverageCost > 0 ? prodCostInfo.AverageCost : prodCostInfo.CostPrice));
            decimal? effectiveTotalCost = effectiveUnitCost.HasValue
                ? Math.Round(Math.Abs(change) * effectiveUnitCost.Value, 2, MidpointRounding.AwayFromZero)
                : null;

            db.StockMovements.Add(new StockMovement
            {
                ProductId = productId,
                MovementDate = now,
                MovementType = movementType,
                Quantity = change,
                QuantityAfter = after,
                ReferenceType = referenceType,
                ReferenceId = referenceId,
                ReferenceNumber = referenceNumber,
                Notes = notes,
                PerformedByUserId = actor.UserId,
                PerformedBy = actor.Name,
                BranchId = effectiveBranchId,
                UnitCost = effectiveUnitCost,
                TotalCost = effectiveTotalCost,
                CostAfter = effectiveCostAfter
            });

            return after;
        }

        public static void Audit(
            TenantErpDbContext db,
            Actor actor,
            string action,
            string entityType,
            string? entityId,
            string? details,
            string? module = null,
            string? transactionReference = null,
            string? oldValues = null,
            string? newValues = null,
            string? reason = null,
            int? branchId = null) =>
            AuditTrailService.Record(
                db, actor, action, entityType, entityId, details,
                module, transactionReference, oldValues, newValues, reason, branchId);
    }
}

