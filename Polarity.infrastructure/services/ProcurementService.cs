using Microsoft.EntityFrameworkCore;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.infrastructure.data;

namespace Polarity.infrastructure.services
{
    public class ProcurementService
    {
        public const string SourceGoodsReceipt = "GoodsReceipt";
        private readonly TenantErpDbContext _db;

        public ProcurementService(TenantErpDbContext db)
        {
            _db = db;
        }

        // ---------------- Purchase Requests ----------------

        public async Task<PurchaseRequest> CreatePurchaseRequestAsync(CreatePurchaseRequestDto req, Actor actor)
        {
            if (req.Items == null || req.Items.Count == 0)
                throw new BusinessRuleException("Purchase request must contain at least one item.");
            if (req.Items.Any(i => i.Quantity <= 0 || i.UnitCost < 0))
                throw new BusinessRuleException("Quantities must be positive and estimated costs cannot be negative.");

            var lines = req.Items.GroupBy(i => i.ProductId)
                .Select(g => new { ProductId = g.Key, Qty = g.Sum(x => x.Quantity), Cost = g.First().UnitCost })
                .ToList();

            var productIds = lines.Select(l => l.ProductId).ToList();
            var products = await _db.Products.Where(p => productIds.Contains(p.ProductId)).ToDictionaryAsync(p => p.ProductId);

            foreach (var l in lines)
                if (!products.ContainsKey(l.ProductId))
                    throw BusinessRuleException.NotFound($"Product #{l.ProductId} not found.");

            var pr = new PurchaseRequest
            {
                RequestNumber = "TMP-" + Guid.NewGuid().ToString("N")[..20],
                RequestDate = DateTime.UtcNow,
                NeededByDate = req.NeededByDate,
                RequestedByUserId = actor.UserId,
                RequestedBy = actor.Name,
                Status = PurchaseRequestStatus.Pending,
                Notes = req.Notes?.Trim(),
                Items = lines.Select(l =>
                {
                    var p = products[l.ProductId];
                    return new PurchaseRequestItem
                    {
                        ProductId = p.ProductId,
                        ProductCode = p.ProductCode,
                        ProductName = p.ProductName,
                        Quantity = l.Qty,
                        EstimatedUnitCost = l.Cost > 0 ? l.Cost : p.CostPrice
                    };
                }).ToList()
            };

            await using var tx = await _db.Database.BeginTransactionAsync();
            _db.PurchaseRequests.Add(pr);
            await _db.SaveChangesAsync();
            pr.RequestNumber = $"PR-{pr.RequestDate:yyyyMMdd}-{pr.PurchaseRequestId:D5}";
            StockLedger.Audit(_db, actor, "Purchase Request Created", "PurchaseRequest", pr.PurchaseRequestId.ToString(),
                $"{pr.RequestNumber} • {pr.Items.Count} item(s)");
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return pr;
        }

        public async Task<PurchaseRequest> UpdatePrStatusAsync(int prId, string newStatus, Actor actor)
        {
            var pr = await _db.PurchaseRequests.Include(x => x.Items).FirstOrDefaultAsync(x => x.PurchaseRequestId == prId)
                ?? throw BusinessRuleException.NotFound("Purchase request not found.");
            if (pr.Status != PurchaseRequestStatus.Pending)
                throw BusinessRuleException.Conflict($"Purchase request is already '{pr.Status}'.");

            pr.Status = newStatus;
            StockLedger.Audit(_db, actor, $"Purchase Request {newStatus}", "PurchaseRequest", pr.PurchaseRequestId.ToString(), pr.RequestNumber);
            await _db.SaveChangesAsync();
            return pr;
        }

        // ---------------- Purchase Orders ----------------

        public async Task<PurchaseOrder> CreatePurchaseOrderAsync(CreatePurchaseOrderDto req, Actor actor)
        {
            if (req.Items == null || req.Items.Count == 0)
                throw new BusinessRuleException("Purchase order must contain at least one item.");
            if (req.Items.Any(i => i.Quantity <= 0 || i.UnitCost < 0))
                throw new BusinessRuleException("Quantities must be positive and unit costs cannot be negative.");

            var supplier = await _db.Suppliers.FirstOrDefaultAsync(s => s.SupplierId == req.SupplierId)
                ?? throw BusinessRuleException.NotFound("Supplier not found.");
            if (!supplier.IsActive)
                throw new BusinessRuleException($"Supplier '{supplier.SupplierName}' is inactive.");

            var lines = req.Items.GroupBy(i => i.ProductId)
                .Select(g => new { ProductId = g.Key, Qty = g.Sum(x => x.Quantity), Cost = g.First().UnitCost })
                .ToList();

            var productIds = lines.Select(l => l.ProductId).ToList();
            var products = await _db.Products.Where(p => productIds.Contains(p.ProductId)).ToDictionaryAsync(p => p.ProductId);

            foreach (var l in lines)
                if (!products.ContainsKey(l.ProductId))
                    throw BusinessRuleException.NotFound($"Product #{l.ProductId} not found.");

            var items = lines.Select(l =>
            {
                var p = products[l.ProductId];
                decimal cost = Math.Round(l.Cost, 2);
                return new PurchaseOrderItem
                {
                    ProductId = p.ProductId,
                    ProductCode = p.ProductCode,
                    ProductName = p.ProductName,
                    OrderedQuantity = l.Qty,
                    ReceivedQuantity = 0,
                    UnitCost = cost,
                    LineTotal = Math.Round(l.Qty * cost, 2)
                };
            }).ToList();

            var po = new PurchaseOrder
            {
                PoNumber = "TMP-" + Guid.NewGuid().ToString("N")[..20],
                OrderDate = DateTime.UtcNow,
                ExpectedDeliveryDate = req.ExpectedDeliveryDate,
                SupplierId = supplier.SupplierId,
                SupplierName = supplier.SupplierName,
                PurchaseRequestId = req.PurchaseRequestId,
                TotalAmount = items.Sum(i => i.LineTotal),
                Status = PurchaseOrderStatus.PendingApproval,
                CreatedByUserId = actor.UserId,
                CreatedBy = actor.Name,
                Notes = req.Notes?.Trim(),
                Items = items
            };

            await using var tx = await _db.Database.BeginTransactionAsync();
            _db.PurchaseOrders.Add(po);
            await _db.SaveChangesAsync();
            po.PoNumber = $"PO-{po.OrderDate:yyyyMMdd}-{po.PurchaseOrderId:D5}";

            if (req.PurchaseRequestId.HasValue)
            {
                var pr = await _db.PurchaseRequests.FindAsync(req.PurchaseRequestId.Value);
                if (pr != null)
                {
                    pr.Status = PurchaseRequestStatus.Converted;
                    pr.ConvertedPurchaseOrderId = po.PurchaseOrderId;
                }
            }

            StockLedger.Audit(_db, actor, "Purchase Order Created", "PurchaseOrder", po.PurchaseOrderId.ToString(),
                $"{po.PoNumber} • {po.SupplierName} • Total {po.TotalAmount:N2}");
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return po;
        }

        public async Task<PurchaseOrder> ApprovePurchaseOrderAsync(int poId, Actor actor)
        {
            var po = await _db.PurchaseOrders.Include(x => x.Items).FirstOrDefaultAsync(x => x.PurchaseOrderId == poId)
                ?? throw BusinessRuleException.NotFound("Purchase order not found.");

            if (po.Status != PurchaseOrderStatus.PendingApproval)
                throw BusinessRuleException.Conflict($"Only pending purchase orders can be approved (current status: {po.Status}).");

            po.Status = PurchaseOrderStatus.Approved;
            po.ApprovedAt = DateTime.UtcNow;
            po.ApprovedBy = actor.Name;

            StockLedger.Audit(_db, actor, "Purchase Order Approved", "PurchaseOrder", po.PurchaseOrderId.ToString(),
                $"{po.PoNumber} • {po.SupplierName} • Total {po.TotalAmount:N2}");
            await _db.SaveChangesAsync();
            return po;
        }

        public async Task<PurchaseOrder> CancelPurchaseOrderAsync(int poId, string reason, Actor actor)
        {
            if (string.IsNullOrWhiteSpace(reason))
                throw new BusinessRuleException("A reason is required to cancel a purchase order.");

            var po = await _db.PurchaseOrders.Include(x => x.Items).FirstOrDefaultAsync(x => x.PurchaseOrderId == poId)
                ?? throw BusinessRuleException.NotFound("Purchase order not found.");

            if (po.Status == PurchaseOrderStatus.Received || po.Status == PurchaseOrderStatus.PartiallyReceived)
                throw BusinessRuleException.Conflict("Cannot cancel a purchase order that has already received goods.");
            if (po.Status == PurchaseOrderStatus.Cancelled)
                throw BusinessRuleException.Conflict("Purchase order is already cancelled.");

            po.Status = PurchaseOrderStatus.Cancelled;
            StockLedger.Audit(_db, actor, "Purchase Order Cancelled", "PurchaseOrder", po.PurchaseOrderId.ToString(),
                $"{po.PoNumber} • Reason: {reason.Trim()}");
            await _db.SaveChangesAsync();
            return po;
        }

        // ---------------- Goods Receiving (supports partial deliveries) ----------------

        public async Task<(GoodsReceipt Receipt, bool IsDuplicate)> ReceiveGoodsAsync(
            int poId, ReceiveGoodsDto req, Actor actor)
        {
            if (string.IsNullOrWhiteSpace(req.ClientReference) || req.ClientReference.Length > 64)
                throw new BusinessRuleException("A valid client reference is required.");

            var existing = await _db.GoodsReceipts.AsNoTracking().Include(x => x.Items)
                .FirstOrDefaultAsync(x => x.ClientReference == req.ClientReference);
            if (existing != null) return (existing, true);

            if (req.Items == null || req.Items.Count == 0 || req.Items.All(i => i.QuantityReceived <= 0))
                throw new BusinessRuleException("Enter a received quantity greater than 0 for at least one item.");
            if (req.Items.Any(i => i.QuantityReceived < 0))
                throw new BusinessRuleException("Received quantities cannot be negative.");

            await using var tx = await _db.Database.BeginTransactionAsync();
            try
            {
                var po = await _db.PurchaseOrders.Include(x => x.Items).FirstOrDefaultAsync(x => x.PurchaseOrderId == poId)
                    ?? throw BusinessRuleException.NotFound("Purchase order not found.");

                if (po.Status != PurchaseOrderStatus.Approved && po.Status != PurchaseOrderStatus.PartiallyReceived)
                    throw BusinessRuleException.Conflict(
                        $"Goods can only be received for Approved or Partially Received purchase orders (current: {po.Status}).");

                var receipt = new GoodsReceipt
                {
                    ReceiptNumber = "TMP-" + Guid.NewGuid().ToString("N")[..20],
                    ClientReference = req.ClientReference,
                    PurchaseOrderId = po.PurchaseOrderId,
                    PoNumber = po.PoNumber,
                    SupplierId = po.SupplierId,
                    SupplierName = po.SupplierName,
                    ReceivedDate = DateTime.UtcNow,
                    DeliveryNoteNumber = req.DeliveryNoteNumber?.Trim(),
                    Notes = req.Notes?.Trim(),
                    ReceivedByUserId = actor.UserId,
                    ReceivedBy = actor.Name
                };

                foreach (var line in req.Items.Where(i => i.QuantityReceived > 0)
                    .GroupBy(i => i.PurchaseOrderItemId)
                    .Select(g => new { PoItemId = g.Key, Qty = g.Sum(x => x.QuantityReceived) }))
                {
                    var poItem = po.Items.FirstOrDefault(i => i.PurchaseOrderItemId == line.PoItemId)
                        ?? throw new BusinessRuleException($"Line #{line.PoItemId} does not belong to {po.PoNumber}.");

                    decimal remaining = poItem.OrderedQuantity - poItem.ReceivedQuantity;
                    if (line.Qty > remaining)
                        throw BusinessRuleException.Conflict(
                            $"Cannot receive {line.Qty:0.##} of '{poItem.ProductName}'. Remaining on PO: {remaining:0.##}.");

                    poItem.ReceivedQuantity += line.Qty;
                    decimal lineCost = Math.Round(line.Qty * poItem.UnitCost, 2);

                    receipt.Items.Add(new GoodsReceiptItem
                    {
                        PurchaseOrderItemId = poItem.PurchaseOrderItemId,
                        ProductId = poItem.ProductId,
                        ProductCode = poItem.ProductCode,
                        ProductName = poItem.ProductName,
                        QuantityReceived = line.Qty,
                        UnitCost = poItem.UnitCost,
                        LineTotal = lineCost
                    });
                }

                receipt.TotalCost = receipt.Items.Sum(i => i.LineTotal);
                po.Status = po.Items.All(i => i.ReceivedQuantity >= i.OrderedQuantity)
                    ? PurchaseOrderStatus.Received
                    : PurchaseOrderStatus.PartiallyReceived;

                _db.GoodsReceipts.Add(receipt);
                await _db.SaveChangesAsync();

                receipt.ReceiptNumber = $"GR-{receipt.ReceivedDate:yyyyMMdd}-{receipt.GoodsReceiptId:D5}";

                foreach (var ri in receipt.Items)
                {
                    await StockLedger.ChangeStockAsync(
                        _db, ri.ProductId, ri.QuantityReceived, StockMovementTypes.PurchaseReceipt, actor,
                        "GoodsReceipt", receipt.GoodsReceiptId, receipt.ReceiptNumber,
                        $"PO {po.PoNumber} ({po.SupplierName})");

                    // Update product CostPrice to latest purchase cost
                    var prod = await _db.Products.FindAsync(ri.ProductId);
                    if (prod != null && ri.UnitCost > 0)
                        prod.CostPrice = ri.UnitCost;
                }

                // Post purchase expense to financial ledger (idempotent on SourceType+SourceId)
                _db.FinancialTransactions.Add(new FinancialTransaction
                {
                    TransactionDate = receipt.ReceivedDate,
                    TransactionType = FinancialTransactionTypes.Expense,
                    Category = "Inventory Purchases",
                    Amount = receipt.TotalCost,
                    SourceType = SourceGoodsReceipt,
                    SourceId = receipt.GoodsReceiptId,
                    Reference = receipt.ReceiptNumber,
                    Description = $"Goods received for {po.PoNumber} ({po.SupplierName})",
                    CreatedByUserId = actor.UserId,
                    CreatedBy = actor.Name
                });

                StockLedger.Audit(_db, actor, "Goods Received", "PurchaseOrder", po.PurchaseOrderId.ToString(),
                    $"{receipt.ReceiptNumber} for {po.PoNumber} • {receipt.Items.Count} item(s) • Cost {receipt.TotalCost:N2}");

                await _db.SaveChangesAsync();
                await tx.CommitAsync();
                return (receipt, false);
            }
            catch (DbUpdateException)
            {
                await tx.RollbackAsync();
                _db.ChangeTracker.Clear();
                var winner = await _db.GoodsReceipts.AsNoTracking().Include(x => x.Items)
                    .FirstOrDefaultAsync(x => x.ClientReference == req.ClientReference);
                if (winner != null) return (winner, true);
                throw;
            }
            catch
            {
                await tx.RollbackAsync();
                throw;
            }
        }
    }
}
