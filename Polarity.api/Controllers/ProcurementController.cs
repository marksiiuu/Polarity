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
    [Route("tenant/{companyId:int}/procurement")]
    [Authorize(Policy = Policies.TenantAccess)]
    [RequiresModule(ErpModules.Procurement)]
    public class ProcurementController : ControllerBase
    {
        private readonly ITenantDbContextFactory _factory;

        public ProcurementController(ITenantDbContextFactory factory)
        {
            _factory = factory;
        }

        [HttpGet("requests")]
        [Authorize(Policy = Policies.AnyRole)]
        public async Task<IActionResult> GetRequests(int companyId, [FromQuery] string? status, [FromQuery] int? branchId = null)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var q = db.PurchaseRequests.AsNoTracking().Include(x => x.Items).AsQueryable();
            if (!string.IsNullOrWhiteSpace(status)) q = q.Where(x => x.Status == status);
            if (branchId.HasValue) q = q.Where(x => x.BranchId == branchId.Value);
            return Ok(await q.OrderByDescending(x => x.RequestDate).Take(500).ToListAsync());
        }

        [HttpPost("requests")]
        [Authorize(Policy = Policies.AnyRole)]
        public async Task<IActionResult> CreateRequest(int companyId, [FromBody] CreatePurchaseRequestDto req)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var pr = await new ProcurementService(db).CreatePurchaseRequestAsync(req, User.ToActor());
            return Created($"/tenant/{companyId}/procurement/requests/{pr.PurchaseRequestId}", pr);
        }

        [HttpPost("requests/{prId:int}/approve")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> ApproveRequest(int companyId, int prId, [FromBody] ApprovalDecisionRequest? req = null)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new ProcurementService(db).UpdatePrStatusAsync(prId, PurchaseRequestStatus.Approved, User.ToActor(), req?.Remarks));
        }

        [HttpPost("requests/{prId:int}/reject")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> RejectRequest(int companyId, int prId, [FromBody] ApprovalDecisionRequest? req = null)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new ProcurementService(db).UpdatePrStatusAsync(prId, PurchaseRequestStatus.Rejected, User.ToActor(), req?.Remarks));
        }

        [HttpPost("requests/{prId:int}/return")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> ReturnRequest(int companyId, int prId, [FromBody] ApprovalDecisionRequest? req = null)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new ProcurementService(db).UpdatePrStatusAsync(prId, PurchaseRequestStatus.Returned, User.ToActor(), req?.Remarks));
        }

        public record FulfillPrFromMainRequest(int? TargetBranchId = null, string? AssignedPersonnel = null, DateTime? ScheduledDate = null, string? Notes = null);

        [HttpPost("requests/{prId:int}/transfer-from-main")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        [RequiresModule(ErpModules.Branches)]
        public async Task<IActionResult> FulfillRequestFromMainBranch(int companyId, int prId, [FromBody] FulfillPrFromMainRequest? req = null)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var deliveries = await new BranchTransferService(db).FulfillPrFromMainBranchAsync(
                prId, req?.TargetBranchId, req?.AssignedPersonnel, req?.ScheduledDate, req?.Notes, User.ToActor());
            return Ok(new
            {
                Deliveries = deliveries,
                Message = $"Dispatched {deliveries.Count} Main Branch transfer delivery(ies): {string.Join(", ", deliveries.Select(d => d.DeliveryNumber))}."
            });
        }

        [HttpGet("orders")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> GetOrders(int companyId, [FromQuery] string? status, [FromQuery] string? search, [FromQuery] int? branchId = null)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var q = db.PurchaseOrders.AsNoTracking().Include(x => x.Items).AsQueryable();
            if (!string.IsNullOrWhiteSpace(status)) q = q.Where(x => x.Status == status);
            if (branchId.HasValue) q = q.Where(x => x.BranchId == branchId.Value);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var t = search.Trim();
                q = q.Where(x => x.PoNumber.Contains(t) || x.SupplierName.Contains(t));
            }
            return Ok(await q.OrderByDescending(x => x.OrderDate).Take(500).ToListAsync());
        }

        [HttpGet("orders/{poId:int}")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> GetOrder(int companyId, int poId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var po = await db.PurchaseOrders.AsNoTracking().Include(x => x.Items).FirstOrDefaultAsync(x => x.PurchaseOrderId == poId);
            if (po == null) return NotFound("Purchase order not found.");

            var receipts = await db.GoodsReceipts.AsNoTracking().Include(x => x.Items)
                .Where(r => r.PurchaseOrderId == poId).OrderByDescending(r => r.ReceivedDate).ToListAsync();
            var delivery = await db.DeliveryOrders.AsNoTracking()
                .FirstOrDefaultAsync(d => d.PurchaseOrderId == poId);
            return Ok(new PurchaseOrderDetailDto { Order = po, Receipts = receipts, Delivery = delivery });
        }

        [HttpPost("orders")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> CreateOrder(int companyId, [FromBody] CreatePurchaseOrderDto req)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var po = await new ProcurementService(db).CreatePurchaseOrderAsync(req, User.ToActor());
            return Created($"/tenant/{companyId}/procurement/orders/{po.PurchaseOrderId}", po);
        }

        [HttpPost("orders/{poId:int}/approve")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> ApproveOrder(int companyId, int poId, [FromBody] ApprovePurchaseOrderDto? req = null)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new ProcurementService(db).ApprovePurchaseOrderAsync(poId, User.ToActor(), req));
        }

        [HttpPost("orders/{poId:int}/dispatch-delivery")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> DispatchDelivery(int companyId, int poId, [FromBody] ApprovePurchaseOrderDto? req = null)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new ProcurementService(db).DispatchDeliveryForApprovedPoAsync(poId, User.ToActor(), req));
        }

        [HttpPost("orders/{poId:int}/cancel")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> CancelOrder(int companyId, int poId, [FromBody] VoidSaleRequest req)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new ProcurementService(db).CancelPurchaseOrderAsync(poId, req.Reason, User.ToActor()));
        }

        [HttpPost("orders/{poId:int}/reject")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> RejectOrder(int companyId, int poId, [FromBody] ApprovalDecisionRequest req)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new ProcurementService(db).DecidePurchaseOrderAsync(poId, "Reject", req.Remarks, User.ToActor()));
        }

        [HttpPost("orders/{poId:int}/return")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> ReturnOrder(int companyId, int poId, [FromBody] ApprovalDecisionRequest req)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new ProcurementService(db).DecidePurchaseOrderAsync(poId, "Return", req.Remarks, User.ToActor()));
        }

        [HttpPost("orders/{poId:int}/receive")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> ReceiveGoods(int companyId, int poId, [FromBody] ReceiveGoodsDto req)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var (receipt, isDup) = await new ProcurementService(db).ReceiveGoodsAsync(poId, req, User.ToActor());
            return isDup ? Ok(receipt) : Created($"/tenant/{companyId}/procurement/receipts/{receipt.GoodsReceiptId}", receipt);
        }

        [HttpGet("receipts")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> GetReceipts(int companyId, [FromQuery] int? branchId = null)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var q = db.GoodsReceipts.AsNoTracking().Include(x => x.Items).AsQueryable();
            if (branchId.HasValue) q = q.Where(r => r.BranchId == branchId.Value);
            return Ok(await q
                .OrderByDescending(r => r.ReceivedDate).Take(500).ToListAsync());
        }
    }
}

