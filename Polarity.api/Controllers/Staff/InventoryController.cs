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
            }
            if (effectiveBranchId.HasValue && inventory.ReorderLevel > 0)
            {
                var bi = await db.BranchInventories.FirstOrDefaultAsync(x => x.BranchId == effectiveBranchId.Value && x.ProductId == inventory.ProductId);
                if (bi != null)
                {
                    bi.ReorderLevel = inventory.ReorderLevel;
                }
                else
                {
                    db.BranchInventories.Add(new BranchInventory
                    {
                        BranchId = effectiveBranchId.Value,
                        ProductId = inventory.ProductId,
                        QuantityOnHand = initialQty,
                        ReorderLevel = inventory.ReorderLevel,
                        LastUpdatedAt = DateTime.UtcNow
                    });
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
            if (request.QuantityChange == 0 && !request.ReorderLevel.HasValue)
                throw new BusinessRuleException("Specify a non-zero quantity adjustment or a new low stock threshold.");
            if (request.ReorderLevel.HasValue && request.ReorderLevel.Value < 0)
                throw new BusinessRuleException("Low stock threshold cannot be negative.");
            if (string.IsNullOrWhiteSpace(request.Reason))
                throw new BusinessRuleException("A reason is required for stock adjustments.");

            await using var db = await _factory.CreateAsync(companyId);
            var product = await db.Products.FindAsync(productId)
                ?? throw BusinessRuleException.NotFound("Product not found.");

            var actor = User.ToActor();
            int? effectiveBranchId = request.BranchId ?? actor.BranchId;
            if (effectiveBranchId.HasValue && !await db.Branches.AsNoTracking().AnyAsync(b => b.BranchId == effectiveBranchId.Value))
                effectiveBranchId = null;

            await using var tx = await db.Database.BeginTransactionAsync();

            var globalInv = await db.Inventories.FirstOrDefaultAsync(i => i.ProductId == productId);
            decimal after = globalInv?.QuantityOnHand ?? 0m;
            if (request.QuantityChange != 0)
            {
                after = await StockLedger.ChangeStockAsync(db, productId, request.QuantityChange,
                    StockMovementTypes.Adjustment, actor, notes: request.Reason.Trim(), branchId: effectiveBranchId);
            }
            else if (effectiveBranchId.HasValue)
            {
                var curBi = await db.BranchInventories.AsNoTracking()
                    .FirstOrDefaultAsync(b => b.BranchId == effectiveBranchId.Value && b.ProductId == productId);
                after = curBi?.QuantityOnHand ?? 0m;
            }

            decimal? newReorder = request.ReorderLevel.HasValue ? Math.Round(request.ReorderLevel.Value, 2) : null;
            decimal oldReorder = globalInv?.ReorderLevel ?? 0m;
            if (newReorder.HasValue)
            {
                if (effectiveBranchId.HasValue)
                {
                    var bi = await db.BranchInventories.FirstOrDefaultAsync(x => x.BranchId == effectiveBranchId.Value && x.ProductId == productId);
                    if (bi != null)
                    {
                        oldReorder = bi.ReorderLevel > 0 ? bi.ReorderLevel : oldReorder;
                        bi.ReorderLevel = newReorder.Value;
                        bi.LastUpdatedAt = DateTime.UtcNow;
                    }
                    else
                    {
                        db.BranchInventories.Add(new BranchInventory
                        {
                            BranchId = effectiveBranchId.Value,
                            ProductId = productId,
                            QuantityOnHand = 0m,
                            ReorderLevel = newReorder.Value,
                            LastUpdatedAt = DateTime.UtcNow
                        });
                    }
                    if (globalInv != null && globalInv.ReorderLevel == 0m)
                        globalInv.ReorderLevel = newReorder.Value;
                }
                else if (globalInv != null)
                {
                    globalInv.ReorderLevel = newReorder.Value;
                    globalInv.LastUpdatedAt = DateTime.UtcNow;
                }
                else
                {
                    db.Inventories.Add(new Inventory
                    {
                        ProductId = productId,
                        QuantityOnHand = 0m,
                        ReorderLevel = newReorder.Value,
                        LastUpdatedAt = DateTime.UtcNow
                    });
                }
            }

            string actionLabel = request.QuantityChange != 0 ? "Stock Adjusted" : "Low Stock Threshold Updated";
            string qtyPart = request.QuantityChange != 0 ? $"Qty {request.QuantityChange:+0.##;-0.##} -> {after:0.##}" : $"Qty unchanged ({after:0.##})";
            string threshPart = newReorder.HasValue ? $" | Threshold: {oldReorder:0.##} -> {newReorder.Value:0.##}" : "";
            AuditTrailService.Record(db, actor, actionLabel, "Inventory", productId.ToString(),
                $"{product.ProductName}: {qtyPart}{threshPart}. Reason: {request.Reason.Trim()}",
                module: "Inventory",
                transactionReference: product.ProductCode,
                oldValues: AuditTrailService.Snapshot(new { ReorderLevel = oldReorder, BranchId = effectiveBranchId }),
                newValues: AuditTrailService.Snapshot(new { QuantityChange = request.QuantityChange, QuantityAfter = after, ReorderLevel = newReorder ?? oldReorder, BranchId = effectiveBranchId }),
                reason: request.Reason.Trim(),
                branchId: effectiveBranchId);
            await db.SaveChangesAsync();
            await tx.CommitAsync();

            return Ok(new { productId, quantityOnHand = after, reorderLevel = newReorder ?? oldReorder });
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

        [HttpGet("thresholds/default")]
        [Authorize(Policy = Policies.AnyRole)]
        public async Task<IActionResult> GetDefaultThreshold(int companyId, [FromQuery] int? branchId = null)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var scopeEntityId = branchId.HasValue ? branchId.Value.ToString() : "ALL";

            var recentLogs = await db.AuditLogs.AsNoTracking()
                .Where(a => a.Action == "Low Stock Thresholds Updated" && a.EntityId == scopeEntityId)
                .OrderByDescending(a => a.AuditLogId)
                .Take(5)
                .Select(a => a.NewValues)
                .ToListAsync();

            foreach (var raw in recentLogs)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                try
                {
                    using var doc = System.Text.Json.JsonDocument.Parse(raw);
                    if (doc.RootElement.TryGetProperty("ApplyToAllValue", out var valProp)
                        && valProp.ValueKind == System.Text.Json.JsonValueKind.Number
                        && valProp.TryGetDecimal(out var savedDefault)
                        && savedDefault >= 0m)
                    {
                        return Ok(new { defaultThreshold = savedDefault });
                    }
                }
                catch
                {
                    // Fall back cleanly if legacy audit payload is non-JSON.
                }
            }

            List<decimal> levels = branchId.HasValue
                ? await db.BranchInventories.AsNoTracking()
                    .Where(bi => bi.BranchId == branchId.Value && bi.ReorderLevel > 0m)
                    .Select(bi => bi.ReorderLevel)
                    .ToListAsync()
                : await db.Inventories.AsNoTracking()
                    .Where(i => i.ReorderLevel > 0m)
                    .Select(i => i.ReorderLevel)
                    .ToListAsync();

            decimal resolved = levels.Count > 0
                ? levels.GroupBy(x => x).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).First().Key
                : 10m;

            return Ok(new { defaultThreshold = resolved });
        }

        [HttpPut("thresholds")]
        [Authorize(Policy = Policies.AdminOrAbove)]
        public async Task<IActionResult> UpdateThresholds(
            int companyId,
            [FromBody] BulkThresholdUpdateRequest request,
            [FromQuery] int? branchId = null)
        {
            if (request == null)
                return BadRequest("Request body is required.");

            int? effectiveBranchId = branchId ?? request.BranchId;

            if (request.ApplyToAllValue.HasValue)
            {
                if (request.ApplyToAllValue.Value < 0m)
                    return BadRequest("Low stock threshold cannot be negative.");
            }
            else
            {
                if (request.Items == null || request.Items.Count == 0)
                    return BadRequest("Provide either ApplyToAllValue or at least one product threshold item.");
                if (request.Items.Any(i => i.ReorderLevel < 0m))
                    return BadRequest("Low stock threshold cannot be negative.");
                if (request.Items.GroupBy(i => i.ProductId).Any(g => g.Count() > 1))
                    return BadRequest("Duplicate products in threshold update request.");
            }

            await using var db = await _factory.CreateAsync(companyId);

            if (effectiveBranchId.HasValue)
            {
                bool branchExists = await db.Branches.AsNoTracking().AnyAsync(b => b.BranchId == effectiveBranchId.Value);
                if (!branchExists)
                    return NotFound($"Branch #{effectiveBranchId.Value} not found.");
            }

            await using var tx = await db.Database.BeginTransactionAsync();

            var invMap = await db.Inventories.ToDictionaryAsync(i => i.ProductId);
            var biMap = effectiveBranchId.HasValue
                ? await db.BranchInventories.Where(b => b.BranchId == effectiveBranchId.Value).ToDictionaryAsync(b => b.ProductId)
                : new Dictionary<int, BranchInventory>();

            var targetUpdates = new List<(Product Product, decimal TargetLevel)>();

            if (request.ApplyToAllValue.HasValue)
            {
                decimal target = decimal.Round(request.ApplyToAllValue.Value, 2);
                var products = await db.Products.AsNoTracking().Where(p => p.IsActive).OrderBy(p => p.ProductId).ToListAsync();
                foreach (var p in products)
                {
                    decimal currentEffective = ResolveEffectiveReorderLevel(p.ProductId, effectiveBranchId, invMap, biMap);
                    if (request.OnlyWhenZero && currentEffective > 0m)
                        continue;
                    targetUpdates.Add((p, target));
                }
            }
            else
            {
                var requestedIds = request.Items.Select(i => i.ProductId).ToList();
                var productsMap = await db.Products.AsNoTracking()
                    .Where(p => requestedIds.Contains(p.ProductId))
                    .ToDictionaryAsync(p => p.ProductId);

                if (productsMap.Count != requestedIds.Count)
                    return BadRequest("One or more referenced products do not exist.");

                foreach (var item in request.Items)
                    targetUpdates.Add((productsMap[item.ProductId], decimal.Round(item.ReorderLevel, 2)));
            }

            int updatedCount = 0;
            var changedSamples = new List<string>();
            var now = DateTime.UtcNow;

            foreach (var (product, targetLevel) in targetUpdates)
            {
                if (effectiveBranchId.HasValue)
                {
                    if (biMap.TryGetValue(product.ProductId, out var bi))
                    {
                        if (bi.ReorderLevel != targetLevel)
                        {
                            if (changedSamples.Count < 10)
                                changedSamples.Add($"{product.ProductCode}: {bi.ReorderLevel:N2}->{targetLevel:N2}");
                            bi.ReorderLevel = targetLevel;
                            bi.LastUpdatedAt = now;
                            updatedCount++;
                        }
                    }
                    else
                    {
                        decimal currentGlobal = invMap.TryGetValue(product.ProductId, out var gInv) ? gInv.ReorderLevel : 0m;
                        db.BranchInventories.Add(new BranchInventory
                        {
                            BranchId = effectiveBranchId.Value,
                            ProductId = product.ProductId,
                            QuantityOnHand = 0m,
                            ReorderLevel = targetLevel,
                            AverageCost = product.AverageCost > 0m ? product.AverageCost : product.CostPrice,
                            LastUpdatedAt = now
                        });
                        if (currentGlobal != targetLevel && changedSamples.Count < 10)
                            changedSamples.Add($"{product.ProductCode}: {currentGlobal:N2}->{targetLevel:N2}");
                        updatedCount++;
                    }
                }
                else
                {
                    if (invMap.TryGetValue(product.ProductId, out var inv))
                    {
                        if (inv.ReorderLevel != targetLevel)
                        {
                            if (changedSamples.Count < 10)
                                changedSamples.Add($"{product.ProductCode}: {inv.ReorderLevel:N2}->{targetLevel:N2}");
                            inv.ReorderLevel = targetLevel;
                            inv.LastUpdatedAt = now;
                            updatedCount++;
                        }
                    }
                    else
                    {
                        db.Inventories.Add(new Inventory
                        {
                            ProductId = product.ProductId,
                            QuantityOnHand = 0m,
                            ReorderLevel = targetLevel,
                            LastUpdatedAt = now
                        });
                        if (changedSamples.Count < 10)
                            changedSamples.Add($"{product.ProductCode}: 0.00->{targetLevel:N2}");
                        updatedCount++;
                    }
                }
            }

            if (updatedCount > 0 || request.ApplyToAllValue.HasValue)
            {
                string scope = effectiveBranchId.HasValue ? $"Branch #{effectiveBranchId.Value}" : "Global Inventory";
                string sampleText = changedSamples.Count > 0 ? $" Sample: {string.Join(", ", changedSamples)}" : string.Empty;
                string summary = updatedCount > 0
                    ? $"Updated {updatedCount} product low stock threshold(s) in {scope}.{sampleText}"
                    : $"Set default low stock threshold to {request.ApplyToAllValue:0.##} in {scope} (all matching products already at target).";
                AuditTrailService.Record(
                    db,
                    User.ToActor(),
                    "Low Stock Thresholds Updated",
                    effectiveBranchId.HasValue ? "BranchInventory" : "Inventory",
                    effectiveBranchId?.ToString() ?? "ALL",
                    summary,
                    module: "Settings",
                    transactionReference: effectiveBranchId.HasValue ? $"BR-{effectiveBranchId.Value}-THRESH" : "GLOBAL-THRESH",
                    newValues: AuditTrailService.Snapshot(new
                    {
                        Scope = scope,
                        UpdatedCount = updatedCount,
                        ApplyToAllValue = request.ApplyToAllValue,
                        OnlyWhenZero = request.OnlyWhenZero,
                        Samples = changedSamples
                    }),
                    branchId: effectiveBranchId);
            }

            await db.SaveChangesAsync();
            await tx.CommitAsync();

            return Ok(new { updatedCount, branchId = effectiveBranchId });
        }

        private static decimal ResolveEffectiveReorderLevel(
            int productId,
            int? branchId,
            Dictionary<int, Inventory> invMap,
            Dictionary<int, BranchInventory> biMap)
        {
            decimal globalLevel = invMap.TryGetValue(productId, out var inv) ? inv.ReorderLevel : 0m;
            if (!branchId.HasValue) return globalLevel;
            return biMap.TryGetValue(productId, out var bi) && bi.ReorderLevel > 0m ? bi.ReorderLevel : globalLevel;
        }
    }
}

