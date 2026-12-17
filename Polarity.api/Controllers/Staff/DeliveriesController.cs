using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Polarity.api.Security;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.infrastructure.services;

namespace Polarity.api.Controllers
{
    public record UpdateDeliveryStatusRequest(string Status, string? ProofOfDelivery, string? AssignedPersonnel);

    [ApiController]
    [Route("tenant/{companyId:int}/deliveries")]
    [Authorize(Policy = Policies.TenantAccess)]
    [Authorize(Policy = Policies.AnyRole)]
    [RequiresModule(ErpModules.Deliveries)]
    public class DeliveriesController : ControllerBase
    {
        private readonly ITenantDbContextFactory _factory;

        public DeliveriesController(ITenantDbContextFactory factory)
        {
            _factory = factory;
        }

        [HttpGet]
        public async Task<IActionResult> GetDeliveries(
            int companyId,
            [FromQuery] string? status,
            [FromQuery] string? search,
            [FromQuery] string? deliveryType = null,
            [FromQuery] int? branchId = null)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var q = db.DeliveryOrders.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(status)) q = q.Where(d => d.Status == status);
            if (!string.IsNullOrWhiteSpace(deliveryType)) q = q.Where(d => d.DeliveryType == deliveryType);
            if (branchId.HasValue)
                q = q.Where(d => d.BranchId == branchId.Value || d.SourceBranchId == branchId.Value || d.TargetBranchId == branchId.Value);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var t = search.Trim();
                q = q.Where(d => d.DeliveryNumber.Contains(t) || d.CustomerName.Contains(t) ||
                                 (d.SupplierName != null && d.SupplierName.Contains(t)) ||
                                 (d.PoNumber != null && d.PoNumber.Contains(t)) ||
                                 (d.AssignedPersonnel != null && d.AssignedPersonnel.Contains(t)) ||
                                 (d.ReceivedBy != null && d.ReceivedBy.Contains(t)) ||
                                 (d.SaleNumber != null && d.SaleNumber.Contains(t)));
            }
            return Ok(await q.OrderByDescending(d => d.CreatedAt).Take(500).ToListAsync());
        }

        [HttpGet("{deliveryId:int}")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        [RequiresModule(ErpModules.Procurement)]
        public async Task<IActionResult> GetDeliveryDetail(int companyId, int deliveryId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var delivery = await db.DeliveryOrders.AsNoTracking()
                .FirstOrDefaultAsync(d => d.DeliveryOrderId == deliveryId)
                ?? throw BusinessRuleException.NotFound("Delivery order not found.");

            PurchaseOrderDetailDto? poDetail = null;
            if (delivery.PurchaseOrderId.HasValue)
            {
                var po = await db.PurchaseOrders.AsNoTracking().Include(x => x.Items)
                    .FirstOrDefaultAsync(p => p.PurchaseOrderId == delivery.PurchaseOrderId.Value);
                if (po != null)
                {
                    var receipts = await db.GoodsReceipts.AsNoTracking().Include(x => x.Items)
                        .Where(r => r.PurchaseOrderId == po.PurchaseOrderId)
                        .OrderByDescending(r => r.ReceivedDate)
                        .ToListAsync();
                    poDetail = new PurchaseOrderDetailDto { Order = po, Receipts = receipts, Delivery = delivery };
                }
            }
            return Ok(new DeliveryDetailDto { Delivery = delivery, PurchaseOrderDetail = poDetail });
        }

        [HttpPost("{deliveryId:int}/receive-po")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        [RequiresModule(ErpModules.Procurement)]
        public async Task<IActionResult> ReceivePurchaseOrderDelivery(
            int companyId, int deliveryId, [FromBody] ReceiveGoodsDto req)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var res = await new ProcurementService(db).ReceiveFromDeliveryAsync(deliveryId, req, User.ToActor());
            return Ok(res);
        }

        [HttpPost("{deliveryId:int}/receive-transfer")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        [RequiresModule(ErpModules.Branches)]
        public async Task<IActionResult> ReceiveBranchTransferDelivery(
            int companyId, int deliveryId, [FromBody] ReceiveBranchTransferDto? req = null)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var res = await new BranchTransferService(db).ReceiveTransferDeliveryAsync(deliveryId, req ?? new ReceiveBranchTransferDto(), User.ToActor());
            return Ok(res);
        }

        [HttpPost]
        public async Task<IActionResult> CreateDelivery(int companyId, [FromBody] DeliveryOrder req)
        {
            if (string.IsNullOrWhiteSpace(req.DeliveryAddress))
                throw new BusinessRuleException("Delivery address is required.");

            await using var db = await _factory.CreateAsync(companyId);
            var actor = User.ToActor();

            int? saleId = ReferenceSyncService.NormalizePositiveId(req.SaleId);
            string? saleNumber = req.SaleNumber?.Trim();
            int? saleCustomerId = null;
            int? saleBranchId = null;
            if (saleId.HasValue)
            {
                var sale = await db.Sales.AsNoTracking().FirstOrDefaultAsync(s => s.SaleId == saleId.Value)
                    ?? throw BusinessRuleException.NotFound($"Sale #{saleId.Value} was not found.");
                saleNumber = sale.SaleNumber;
                saleCustomerId = sale.CustomerId;
                saleBranchId = sale.BranchId;
            }

            int? customerId = ReferenceSyncService.NormalizePositiveId(req.CustomerId ?? saleCustomerId);
            string customerName = req.CustomerName?.Trim() ?? string.Empty;
            if (customerId.HasValue)
            {
                var customer = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.CustomerId == customerId.Value)
                    ?? throw BusinessRuleException.NotFound($"Customer #{customerId.Value} was not found.");
                customerName = customer.CustomerName;
            }
            if (string.IsNullOrWhiteSpace(customerName))
                throw new BusinessRuleException("Customer name is required.");

            int? effectiveBranchId = await ReferenceSyncService.ResolveEffectiveBranchIdAsync(db, req.BranchId ?? saleBranchId, actor.BranchId);

            var entity = new DeliveryOrder
            {
                DeliveryNumber = "TMP-" + Guid.NewGuid().ToString("N")[..18],
                DeliveryType = DeliveryTypes.OutboundCustomer,
                SaleId = saleId,
                SaleNumber = saleNumber,
                CustomerId = customerId,
                CustomerName = customerName,
                ContactNumber = ContactValidator.NormalizeOrThrow(req.ContactNumber),
                DeliveryAddress = req.DeliveryAddress.Trim(),
                OrderDetails = req.OrderDetails?.Trim(),
                AssignedPersonnel = req.AssignedPersonnel?.Trim(),
                ScheduledDate = req.ScheduledDate.ToUniversalTime(),
                Status = DeliveryStatus.Pending,
                Notes = req.Notes?.Trim(),
                BranchId = effectiveBranchId,
                CreatedAt = DateTime.UtcNow
            };

            await using var tx = await db.Database.BeginTransactionAsync();
            db.DeliveryOrders.Add(entity);
            await db.SaveChangesAsync();
            entity.DeliveryNumber = $"DEL-{entity.CreatedAt:yyyyMMdd}-{entity.DeliveryOrderId:D5}";
            AuditTrailService.Record(db, actor, "Delivery Created", "DeliveryOrder", entity.DeliveryOrderId.ToString(),
                $"{entity.DeliveryNumber} • {entity.CustomerName}",
                module: "Deliveries", transactionReference: entity.DeliveryNumber,
                newValues: AuditTrailService.Snapshot(new { entity.DeliveryNumber, entity.CustomerName, entity.Status }));
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Created($"/tenant/{companyId}/deliveries/{entity.DeliveryOrderId}", entity);
        }

        [HttpPut("{deliveryId:int}/status")]
        public async Task<IActionResult> UpdateStatus(int companyId, int deliveryId, [FromBody] UpdateDeliveryStatusRequest req)
        {
            if (!DeliveryStatus.All.Contains(req.Status))
                throw new BusinessRuleException("Invalid delivery status.");

            await using var db = await _factory.CreateAsync(companyId);
            var entity = await db.DeliveryOrders.FindAsync(deliveryId)
                ?? throw BusinessRuleException.NotFound("Delivery order not found.");

            if (entity.Status is DeliveryStatus.Delivered or DeliveryStatus.Cancelled)
                throw BusinessRuleException.Conflict($"Cannot modify delivery that is already '{entity.Status}'.");
            if (entity.DeliveryType == DeliveryTypes.InboundProcurement && req.Status == DeliveryStatus.Delivered)
                throw new BusinessRuleException("Inbound PO deliveries must be completed via Receive Goods so inventory and costs are recorded.");
            if (entity.DeliveryType == DeliveryTypes.BranchTransfer && req.Status == DeliveryStatus.Delivered)
                throw new BusinessRuleException("Branch Transfer deliveries must be completed via Receive Transfer so source and target branch stock update.");

            string prevStatus = entity.Status;
            entity.Status = req.Status;
            if (!string.IsNullOrWhiteSpace(req.AssignedPersonnel))
                entity.AssignedPersonnel = req.AssignedPersonnel.Trim();
            if (!string.IsNullOrWhiteSpace(req.ProofOfDelivery))
                entity.ProofOfDelivery = req.ProofOfDelivery.Trim();
            if (req.Status == DeliveryStatus.Delivered)
                entity.DeliveredDate = DateTime.UtcNow;

            var actor = User.ToActor();
            AuditTrailService.Record(db, actor, $"Delivery {req.Status}", "DeliveryOrder", deliveryId.ToString(),
                $"{entity.DeliveryNumber} • {entity.CustomerName}",
                module: "Deliveries", transactionReference: entity.DeliveryNumber,
                oldValues: AuditTrailService.Snapshot(new { Status = prevStatus }),
                newValues: AuditTrailService.Snapshot(new { entity.Status, entity.AssignedPersonnel }));
            await db.SaveChangesAsync();
            return Ok(entity);
        }
    }
}

