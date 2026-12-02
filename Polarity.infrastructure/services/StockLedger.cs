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
            string? notes = null)
        {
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
                PerformedBy = actor.Name
            });

            return after;
        }

        public static void Audit(
            TenantErpDbContext db,
            Actor actor,
            string action,
            string entityType,
            string? entityId,
            string? details)
        {
            db.AuditLogs.Add(new AuditLog
            {
                Timestamp = DateTime.UtcNow,
                UserId = actor.UserId,
                UserName = actor.Name,
                Action = action,
                EntityType = entityType,
                EntityId = entityId,
                Details = details?.Length > 2000 ? details[..2000] : details
            });
        }
    }
}

