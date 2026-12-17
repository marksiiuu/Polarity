using Microsoft.EntityFrameworkCore;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.infrastructure.data;

namespace Polarity.infrastructure.services
{
    public record BranchSourceStockInfo(
        decimal AvailableQuantity,
        decimal OnHandQuantity,
        decimal ReservedOutQuantity,
        decimal ReorderLevel,
        decimal UnallocatedWarehouseQuantity);

    /// <summary>
    /// Shared backend service for Main Branch enforcement, branch stock availability,
    /// instant/delivery-backed branch stock transfers, and fulfilling branch PRs from Main Branch stock.
    /// </summary>
    public class BranchTransferService
    {
        private readonly TenantErpDbContext _db;

        public BranchTransferService(TenantErpDbContext db)
        {
            _db = db;
        }

        public async Task<Branch?> GetMainBranchAsync(bool activeOnly = true)
        {
            var q = _db.Branches.AsNoTracking().AsQueryable();
            if (activeOnly) q = q.Where(b => b.IsActive);
            var list = await q.OrderBy(b => b.BranchId).ToListAsync();
            return list.FirstOrDefault(b => b.IsHeadOffice)
                ?? list.FirstOrDefault(b => b.BranchId == 1 || b.BranchCode.Equals("BR-0001", StringComparison.OrdinalIgnoreCase))
                ?? list.FirstOrDefault();
        }

        public async Task EnsureSingleMainBranchOnSaveAsync(Branch target, bool isCreate)
        {
            var others = await _db.Branches.Where(b => b.BranchId != target.BranchId).ToListAsync();
            if (isCreate && others.Count == 0)
            {
                target.IsHeadOffice = true;
                return;
            }

            if (target.IsHeadOffice)
            {
                foreach (var other in others.Where(o => o.IsHeadOffice))
                    other.IsHeadOffice = false;
                return;
            }

            bool anotherActiveMain = others.Any(o => o.IsHeadOffice && o.IsActive);
            if (!anotherActiveMain)
            {
                var fallback = others
                    .Where(o => o.IsActive)
                    .OrderBy(o => o.BranchId == 1 ? 0 : 1)
                    .ThenBy(o => o.BranchId)
                    .FirstOrDefault();

                if (fallback != null)
                    fallback.IsHeadOffice = true;
                else if (target.IsActive)
                    target.IsHeadOffice = true;
            }
        }

        public async Task<decimal> GetAvailableSourceStockAsync(int fromBranchId, int productId, int? excludeDeliveryId = null)
        {
            var info = await GetSourceStockDetailsAsync(fromBranchId, productId, excludeDeliveryId);
            return info.AvailableQuantity;
        }

        public async Task<BranchSourceStockInfo> GetSourceStockDetailsAsync(int fromBranchId, int productId, int? excludeDeliveryId = null)
        {
            if (productId <= 0)
                return new BranchSourceStockInfo(0m, 0m, 0m, 0m, 0m);

            decimal reservedOut = await _db.DeliveryOrders.AsNoTracking()
                .Where(d => d.DeliveryType == DeliveryTypes.BranchTransfer
                            && (d.Status == DeliveryStatus.Pending || d.Status == DeliveryStatus.InTransit)
                            && d.TransferProductId == productId
                            && (!excludeDeliveryId.HasValue || d.DeliveryOrderId != excludeDeliveryId.Value)
                            && (fromBranchId <= 0 ? (d.SourceBranchId == null || d.SourceBranchId == 0) : d.SourceBranchId == fromBranchId))
                .SumAsync(d => d.TransferQuantity ?? 0m);

            decimal globalQty = await _db.Inventories.AsNoTracking()
                .Where(i => i.ProductId == productId)
                .Select(i => (decimal?)i.QuantityOnHand)
                .FirstOrDefaultAsync() ?? 0m;
            decimal globalReorder = await _db.Inventories.AsNoTracking()
                .Where(i => i.ProductId == productId)
                .Select(i => (decimal?)i.ReorderLevel)
                .FirstOrDefaultAsync() ?? 0m;
            decimal allocated = await _db.BranchInventories.AsNoTracking()
                .Where(bi => bi.ProductId == productId)
                .SumAsync(bi => (decimal?)bi.QuantityOnHand) ?? 0m;

            decimal reservedUnallocated = fromBranchId <= 0
                ? reservedOut
                : await _db.DeliveryOrders.AsNoTracking()
                    .Where(d => d.DeliveryType == DeliveryTypes.BranchTransfer
                                && (d.Status == DeliveryStatus.Pending || d.Status == DeliveryStatus.InTransit)
                                && d.TransferProductId == productId
                                && (!excludeDeliveryId.HasValue || d.DeliveryOrderId != excludeDeliveryId.Value)
                                && (d.SourceBranchId == null || d.SourceBranchId == 0))
                    .SumAsync(d => d.TransferQuantity ?? 0m);

            decimal unallocatedAvail = Math.Max(0m, globalQty - allocated - reservedUnallocated);

            if (fromBranchId <= 0)
            {
                decimal whOnHand = Math.Max(0m, globalQty - allocated);
                return new BranchSourceStockInfo(
                    AvailableQuantity: Math.Max(0m, whOnHand - reservedOut),
                    OnHandQuantity: whOnHand,
                    ReservedOutQuantity: reservedOut,
                    ReorderLevel: globalReorder,
                    UnallocatedWarehouseQuantity: unallocatedAvail);
            }

            var src = await _db.BranchInventories.AsNoTracking()
                .FirstOrDefaultAsync(x => x.BranchId == fromBranchId && x.ProductId == productId);
            if (src != null)
            {
                decimal effReorder = src.ReorderLevel > 0 ? src.ReorderLevel : globalReorder;
                return new BranchSourceStockInfo(
                    AvailableQuantity: Math.Max(0m, src.QuantityOnHand - reservedOut),
                    OnHandQuantity: src.QuantityOnHand,
                    ReservedOutQuantity: reservedOut,
                    ReorderLevel: effReorder,
                    UnallocatedWarehouseQuantity: unallocatedAvail);
            }

            bool anyTracked = await _db.BranchInventories.AsNoTracking().AnyAsync(x => x.ProductId == productId);
            if (!anyTracked)
            {
                return new BranchSourceStockInfo(
                    AvailableQuantity: Math.Max(0m, globalQty - reservedOut),
                    OnHandQuantity: globalQty,
                    ReservedOutQuantity: reservedOut,
                    ReorderLevel: globalReorder,
                    UnallocatedWarehouseQuantity: unallocatedAvail);
            }

            return new BranchSourceStockInfo(
                AvailableQuantity: 0m,
                OnHandQuantity: 0m,
                ReservedOutQuantity: reservedOut,
                ReorderLevel: globalReorder,
                UnallocatedWarehouseQuantity: unallocatedAvail);
        }

        public async Task<object> ExecuteInstantTransferAsync(
            int fromBranchId,
            int toBranchId,
            int productId,
            decimal quantity,
            string? notes,
            Actor actor,
            string? referenceOverride = null)
        {
            await using var tx = await _db.Database.BeginTransactionAsync();
            try
            {
                var result = await ExecuteTransferCoreAsync(
                    fromBranchId, toBranchId, productId, quantity, notes, actor, referenceOverride, excludeDeliveryId: null);
                await _db.SaveChangesAsync();
                await tx.CommitAsync();
                return result;
            }
            catch
            {
                try { await tx.RollbackAsync(); } catch { }
                _db.ChangeTracker.Clear();
                throw;
            }
        }

        public async Task<DeliveryOrder> DispatchTransferDeliveryAsync(
            int fromBranchId,
            int toBranchId,
            int productId,
            decimal quantity,
            string? assignedPersonnel,
            DateTime? scheduledDate,
            string? notes,
            Actor actor,
            int? purchaseRequestId = null)
        {
            await using var tx = await _db.Database.BeginTransactionAsync();
            try
            {
                var delivery = await CreateTransferDeliveryCoreAsync(
                    fromBranchId, toBranchId, productId, quantity, assignedPersonnel, scheduledDate, notes, actor, purchaseRequestId);
                await _db.SaveChangesAsync();
                await tx.CommitAsync();
                return delivery;
            }
            catch
            {
                try { await tx.RollbackAsync(); } catch { }
                _db.ChangeTracker.Clear();
                throw;
            }
        }

        public async Task<List<DeliveryOrder>> FulfillPrFromMainBranchAsync(
            int prId,
            int? overrideTargetBranchId,
            string? assignedPersonnel,
            DateTime? scheduledDate,
            string? notes,
            Actor actor)
        {
            var pr = await _db.PurchaseRequests.Include(x => x.Items)
                .FirstOrDefaultAsync(x => x.PurchaseRequestId == prId)
                ?? throw BusinessRuleException.NotFound("Purchase request not found.");

            if (pr.Status != PurchaseRequestStatus.Approved)
                throw BusinessRuleException.Conflict($"Purchase request {pr.RequestNumber} must be Approved before fulfillment (current: {pr.Status}).");

            if (pr.Items.Count == 0)
                throw new BusinessRuleException($"Purchase request {pr.RequestNumber} has no line items to fulfill.");

            int targetBranchId = overrideTargetBranchId ?? pr.BranchId ?? actor.BranchId ?? 0;
            if (targetBranchId <= 0)
                throw new BusinessRuleException("Select a target branch for the purchase request delivery.");

            var mainBranch = await GetMainBranchAsync(activeOnly: true)
                ?? throw BusinessRuleException.NotFound("No active Main Branch is configured.");

            if (mainBranch.BranchId == targetBranchId)
                throw new BusinessRuleException("Target branch is already the Main Branch. Create a supplier Purchase Order instead.");

            var deliveries = new List<DeliveryOrder>();
            await using var tx = await _db.Database.BeginTransactionAsync();
            try
            {
                foreach (var item in pr.Items)
                {
                    var del = await CreateTransferDeliveryCoreAsync(
                        mainBranch.BranchId,
                        targetBranchId,
                        item.ProductId,
                        item.Quantity,
                        assignedPersonnel,
                        scheduledDate ?? pr.NeededByDate,
                        string.IsNullOrWhiteSpace(notes) ? $"Fulfilling {pr.RequestNumber}" : notes,
                        actor,
                        pr.PurchaseRequestId);
                    deliveries.Add(del);
                }

                pr.Status = PurchaseRequestStatus.Converted;
                pr.Remarks = $"Fulfilled from {mainBranch.BranchCode} via Delivery: {string.Join(", ", deliveries.Select(d => d.DeliveryNumber))}";
                AuditTrailService.Record(_db, actor, "Purchase Request Fulfilled from Main Branch", "PurchaseRequest",
                    pr.PurchaseRequestId.ToString(),
                    $"{pr.RequestNumber} -> {deliveries.Count} branch transfer delivery(ies)",
                    module: "Procurement", transactionReference: pr.RequestNumber, branchId: targetBranchId);

                await _db.SaveChangesAsync();
                await tx.CommitAsync();
                return deliveries;
            }
            catch
            {
                try { await tx.RollbackAsync(); } catch { }
                _db.ChangeTracker.Clear();
                throw;
            }
        }

        public async Task<DeliveryOrder> ReceiveTransferDeliveryAsync(int deliveryId, ReceiveBranchTransferDto req, Actor actor)
        {
            var delivery = await _db.DeliveryOrders.FirstOrDefaultAsync(d => d.DeliveryOrderId == deliveryId)
                ?? throw BusinessRuleException.NotFound("Delivery order not found.");

            if (delivery.DeliveryType != DeliveryTypes.BranchTransfer)
                throw new BusinessRuleException("Only Branch Transfer deliveries can be received with this action.");
            if (delivery.Status is DeliveryStatus.Delivered or DeliveryStatus.Cancelled)
                throw BusinessRuleException.Conflict($"Delivery {delivery.DeliveryNumber} is already '{delivery.Status}'.");
            if (!delivery.TargetBranchId.HasValue || !delivery.TransferProductId.HasValue || !delivery.TransferQuantity.HasValue || delivery.TransferQuantity.Value <= 0)
                throw new BusinessRuleException("Delivery order is missing transfer branch/product details.");

            string receiver = string.IsNullOrWhiteSpace(req.ReceivedBy) ? actor.Name : req.ReceivedBy.Trim();

            await using var tx = await _db.Database.BeginTransactionAsync();
            try
            {
                await ExecuteTransferCoreAsync(
                    delivery.SourceBranchId ?? 0,
                    delivery.TargetBranchId.Value,
                    delivery.TransferProductId.Value,
                    delivery.TransferQuantity.Value,
                    string.IsNullOrWhiteSpace(req.Notes) ? delivery.Notes : req.Notes,
                    actor,
                    delivery.DeliveryNumber,
                    excludeDeliveryId: delivery.DeliveryOrderId);

                delivery.Status = DeliveryStatus.Delivered;
                delivery.DeliveredDate = DateTime.UtcNow;
                delivery.ReceivedBy = receiver;
                delivery.ProofOfDelivery = string.IsNullOrWhiteSpace(req.ProofOfDelivery)
                    ? $"Received at branch by {receiver}"
                    : req.ProofOfDelivery.Trim();
                if (!string.IsNullOrWhiteSpace(req.Notes))
                    delivery.Notes = string.IsNullOrWhiteSpace(delivery.Notes) ? req.Notes.Trim() : $"{delivery.Notes} | {req.Notes.Trim()}";

                AuditTrailService.Record(_db, actor, "Branch Transfer Received", "DeliveryOrder", delivery.DeliveryOrderId.ToString(),
                    $"{delivery.DeliveryNumber} • {delivery.TransferProductName} x{delivery.TransferQuantity:0.##} received by {receiver}",
                    module: "Deliveries", transactionReference: delivery.DeliveryNumber, branchId: delivery.TargetBranchId);

                await _db.SaveChangesAsync();
                await tx.CommitAsync();
                return delivery;
            }
            catch
            {
                try { await tx.RollbackAsync(); } catch { }
                _db.ChangeTracker.Clear();
                throw;
            }
        }

        private async Task<DeliveryOrder> CreateTransferDeliveryCoreAsync(
            int fromBranchId,
            int toBranchId,
            int productId,
            decimal quantity,
            string? assignedPersonnel,
            DateTime? scheduledDate,
            string? notes,
            Actor actor,
            int? purchaseRequestId)
        {
            if (fromBranchId > 0 && fromBranchId == toBranchId)
                throw new BusinessRuleException("Source and destination branches must be different.");
            if (quantity <= 0)
                throw new BusinessRuleException("Transfer quantity must be greater than zero.");

            var toBranch = await _db.Branches.FindAsync(toBranchId)
                ?? throw BusinessRuleException.NotFound("Destination branch not found.");
            if (!toBranch.IsActive)
                throw new BusinessRuleException($"Destination branch '{toBranch.BranchName}' is inactive.");

            Branch? fromBranch = null;
            if (fromBranchId > 0)
            {
                fromBranch = await _db.Branches.FindAsync(fromBranchId)
                    ?? throw BusinessRuleException.NotFound("Source branch not found.");
                if (!fromBranch.IsActive)
                    throw new BusinessRuleException($"Source branch '{fromBranch.BranchName}' is inactive.");
            }

            var prod = await _db.Products.FindAsync(productId)
                ?? throw BusinessRuleException.NotFound("Product not found.");
            if (!prod.IsActive)
                throw new BusinessRuleException($"Cannot move stock for inactive product '{prod.ProductName}'. Activate the product first.");

            var stockInfo = await GetSourceStockDetailsAsync(fromBranchId, productId);
            string fromLabel = fromBranch == null
                ? "Unallocated / Main Warehouse"
                : $"{fromBranch.BranchCode} — {fromBranch.BranchName}" + (fromBranch.IsHeadOffice ? " (Main Branch)" : "");
            if (stockInfo.AvailableQuantity < quantity)
            {
                string reservedHint = stockInfo.ReservedOutQuantity > 0
                    ? $", Reserved in pending/in-transit deliveries: {stockInfo.ReservedOutQuantity:0.##}"
                    : "";
                string unallocHint = fromBranch != null && stockInfo.AvailableQuantity == 0m && stockInfo.UnallocatedWarehouseQuantity > 0m
                    ? $" ({stockInfo.UnallocatedWarehouseQuantity:0.##} unallocated units exist in the Warehouse pool.)"
                    : "";
                throw BusinessRuleException.Conflict(
                    $"Cannot move stock: '{prod.ProductName}' at '{fromLabel}' is too low / out of stock (Available: {stockInfo.AvailableQuantity:0.##}, Requested: {quantity:0.##}{reservedHint}).{unallocHint}");
            }

            decimal unitCost = prod.AverageCost > 0 ? prod.AverageCost : prod.CostPrice;
            var now = DateTime.UtcNow;
            var delivery = new DeliveryOrder
            {
                DeliveryNumber = "TMP-" + Guid.NewGuid().ToString("N")[..18],
                DeliveryType = DeliveryTypes.BranchTransfer,
                PurchaseRequestId = purchaseRequestId,
                SourceBranchId = fromBranchId <= 0 ? null : fromBranchId,
                TargetBranchId = toBranchId,
                BranchId = toBranchId,
                TransferProductId = prod.ProductId,
                TransferProductName = $"{prod.ProductCode} — {prod.ProductName}",
                TransferQuantity = quantity,
                SupplierName = fromLabel,
                ExpectedTotalAmount = Math.Round(unitCost * quantity, 2, MidpointRounding.AwayFromZero),
                CustomerName = $"{toBranch.BranchCode} — {toBranch.BranchName}",
                ContactNumber = toBranch.ContactNumber,
                DeliveryAddress = string.IsNullOrWhiteSpace(toBranch.Address) ? toBranch.BranchName : toBranch.Address!,
                OrderDetails = $"{prod.ProductCode} — {prod.ProductName} x{quantity:0.##}",
                AssignedPersonnel = string.IsNullOrWhiteSpace(assignedPersonnel) ? null : assignedPersonnel.Trim(),
                ScheduledDate = (scheduledDate ?? now.AddDays(1)).ToUniversalTime(),
                Status = DeliveryStatus.Pending,
                Notes = string.IsNullOrWhiteSpace(notes)
                    ? $"Restock transfer: {fromLabel} -> {toBranch.BranchCode}"
                    : notes.Trim(),
                CreatedAt = now
            };

            _db.DeliveryOrders.Add(delivery);
            await _db.SaveChangesAsync();
            delivery.DeliveryNumber = $"DEL-{delivery.CreatedAt:yyyyMMdd}-{delivery.DeliveryOrderId:D5}";

            AuditTrailService.Record(_db, actor, "Branch Transfer Delivery Dispatched", "DeliveryOrder", delivery.DeliveryOrderId.ToString(),
                $"{delivery.DeliveryNumber} • {prod.ProductName} x{quantity:0.##}: {fromLabel} -> {toBranch.BranchName}",
                module: "Branches", transactionReference: delivery.DeliveryNumber, branchId: toBranch.BranchId);

            return delivery;
        }

        private async Task<object> ExecuteTransferCoreAsync(
            int fromBranchId,
            int toBranchId,
            int productId,
            decimal quantity,
            string? notes,
            Actor actor,
            string? referenceOverride,
            int? excludeDeliveryId)
        {
            if (fromBranchId > 0 && fromBranchId == toBranchId)
                throw new BusinessRuleException("Source and destination branches must be different.");
            if (quantity <= 0)
                throw new BusinessRuleException("Transfer quantity must be greater than zero.");

            var toBranch = await _db.Branches.FindAsync(toBranchId)
                ?? throw BusinessRuleException.NotFound("Destination branch not found.");
            if (!toBranch.IsActive)
                throw new BusinessRuleException("Destination branch must be active to transfer stock.");

            Branch? fromBranch = null;
            if (fromBranchId > 0)
            {
                fromBranch = await _db.Branches.FindAsync(fromBranchId)
                    ?? throw BusinessRuleException.NotFound("Source branch not found.");
                if (!fromBranch.IsActive)
                    throw new BusinessRuleException("Source branch must be active to transfer stock.");
            }

            var prod = await _db.Products.FindAsync(productId)
                ?? throw BusinessRuleException.NotFound("Product not found.");
            if (!prod.IsActive)
                throw new BusinessRuleException($"Cannot move stock for inactive product '{prod.ProductName}'. Activate the product first.");

            decimal reservedElsewhere = await _db.DeliveryOrders.AsNoTracking()
                .Where(d => d.DeliveryType == DeliveryTypes.BranchTransfer
                            && (d.Status == DeliveryStatus.Pending || d.Status == DeliveryStatus.InTransit)
                            && d.TransferProductId == productId
                            && (!excludeDeliveryId.HasValue || d.DeliveryOrderId != excludeDeliveryId.Value)
                            && (fromBranchId <= 0 ? (d.SourceBranchId == null || d.SourceBranchId == 0) : d.SourceBranchId == fromBranchId))
                .SumAsync(d => d.TransferQuantity ?? 0m);

            decimal? sourceAfter = null;
            string fromLabel;
            var now = DateTime.UtcNow;
            decimal unitCost = prod.AverageCost > 0 ? prod.AverageCost : prod.CostPrice;
            string refNo = !string.IsNullOrWhiteSpace(referenceOverride)
                ? referenceOverride.Trim()
                : (fromBranch == null ? $"WH->{toBranch.BranchCode}" : $"{fromBranch.BranchCode}->{toBranch.BranchCode}");

            if (fromBranch == null)
            {
                fromLabel = "Unallocated Warehouse";
                decimal globalQty = await _db.Inventories.AsNoTracking()
                    .Where(i => i.ProductId == productId)
                    .Select(i => (decimal?)i.QuantityOnHand)
                    .FirstOrDefaultAsync() ?? 0m;
                decimal allocated = await _db.BranchInventories.AsNoTracking()
                    .Where(bi => bi.ProductId == productId)
                    .SumAsync(bi => (decimal?)bi.QuantityOnHand) ?? 0m;
                decimal unallocated = Math.Max(0m, globalQty - allocated - reservedElsewhere);
                if (unallocated < quantity)
                {
                    string reservedHint = reservedElsewhere > 0 ? $", Reserved: {reservedElsewhere:0.##}" : "";
                    throw BusinessRuleException.Conflict(
                        $"Cannot move stock: '{prod.ProductName}' in '{fromLabel}' is too low / out of stock (Available: {unallocated:0.##}, Requested: {quantity:0.##}{reservedHint}).");
                }
                sourceAfter = Math.Max(0m, globalQty - allocated - quantity);
            }
            else
            {
                fromLabel = fromBranch.BranchName;
                var src = await _db.BranchInventories.FirstOrDefaultAsync(x => x.BranchId == fromBranch.BranchId && x.ProductId == productId);
                decimal availableSrc = src?.QuantityOnHand ?? 0m;
                if (src == null)
                {
                    bool anyTracked = await _db.BranchInventories.AsNoTracking().AnyAsync(x => x.ProductId == productId);
                    if (!anyTracked)
                    {
                        decimal globalQty = await _db.Inventories.Where(i => i.ProductId == productId)
                            .Select(i => (decimal?)i.QuantityOnHand).FirstOrDefaultAsync() ?? 0m;
                        decimal availPool = Math.Max(0m, globalQty - reservedElsewhere);
                        if (availPool < quantity)
                            throw BusinessRuleException.Conflict(
                                $"Cannot move stock: '{prod.ProductName}' is too low / out of stock (Available: {availPool:0.##}, Requested: {quantity:0.##}).");
                        src = new BranchInventory
                        {
                            BranchId = fromBranch.BranchId,
                            ProductId = productId,
                            QuantityOnHand = globalQty,
                            AverageCost = unitCost,
                            LastUpdatedAt = now
                        };
                        _db.BranchInventories.Add(src);
                        availableSrc = globalQty;
                    }
                }

                decimal availAtSource = Math.Max(0m, availableSrc - reservedElsewhere);
                if (src == null || availAtSource < quantity)
                {
                    string reservedHint = reservedElsewhere > 0 ? $", Reserved: {reservedElsewhere:0.##}" : "";
                    throw BusinessRuleException.Conflict(
                        $"Cannot move stock: '{prod.ProductName}' at '{fromBranch.BranchName}' is too low / out of stock (Available: {availAtSource:0.##}, Requested: {quantity:0.##}{reservedHint}).");
                }

                src.QuantityOnHand -= quantity;
                src.LastUpdatedAt = now;
                sourceAfter = src.QuantityOnHand;

                _db.StockMovements.Add(new StockMovement
                {
                    ProductId = prod.ProductId,
                    MovementDate = now,
                    MovementType = StockMovementTypes.BranchTransferOut,
                    Quantity = -quantity,
                    QuantityAfter = src.QuantityOnHand,
                    ReferenceType = "BranchTransfer",
                    ReferenceNumber = refNo,
                    Notes = $"{fromLabel} -> {toBranch.BranchName}. {notes}".Trim(),
                    PerformedByUserId = actor.UserId,
                    PerformedBy = actor.Name,
                    BranchId = fromBranch.BranchId,
                    UnitCost = unitCost,
                    TotalCost = Math.Round(quantity * unitCost, 2, MidpointRounding.AwayFromZero),
                    CostAfter = unitCost
                });
            }

            var dst = await _db.BranchInventories.FirstOrDefaultAsync(x => x.BranchId == toBranch.BranchId && x.ProductId == productId);
            if (dst == null)
            {
                dst = new BranchInventory
                {
                    BranchId = toBranch.BranchId,
                    ProductId = productId,
                    QuantityOnHand = quantity,
                    AverageCost = unitCost,
                    LastUpdatedAt = now
                };
                _db.BranchInventories.Add(dst);
            }
            else
            {
                dst.QuantityOnHand += quantity;
                dst.AverageCost = unitCost;
                dst.LastUpdatedAt = now;
            }

            _db.StockMovements.Add(new StockMovement
            {
                ProductId = prod.ProductId,
                MovementDate = now,
                MovementType = StockMovementTypes.BranchTransferIn,
                Quantity = quantity,
                QuantityAfter = dst.QuantityOnHand,
                ReferenceType = "BranchTransfer",
                ReferenceNumber = refNo,
                Notes = $"{fromLabel} -> {toBranch.BranchName}. {notes}".Trim(),
                PerformedByUserId = actor.UserId,
                PerformedBy = actor.Name,
                BranchId = toBranch.BranchId,
                UnitCost = unitCost,
                TotalCost = Math.Round(quantity * unitCost, 2, MidpointRounding.AwayFromZero),
                CostAfter = unitCost
            });

            AuditTrailService.Record(_db, actor, "Branch Stock Transferred", "BranchInventory", prod.ProductCode,
                $"{prod.ProductName} x{quantity:0.##}: {fromLabel} -> {toBranch.BranchName}",
                module: "Branches", transactionReference: refNo, branchId: toBranch.BranchId);

            return new
            {
                FromBranch = fromLabel,
                ToBranch = toBranch.BranchName,
                prod.ProductName,
                Quantity = quantity,
                SourceAfter = sourceAfter ?? 0m,
                DestAfter = dst.QuantityOnHand
            };
        }
    }
}

