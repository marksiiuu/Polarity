using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Polarity.api.Security;
using Polarity.domain.entities;
using Polarity.infrastructure.services;

namespace Polarity.api.Controllers
{
    public record TransferBranchStockRequest(
        int FromBranchId,
        int ToBranchId,
        int ProductId,
        decimal Quantity,
        string? Notes,
        bool ViaDelivery = false,
        string? AssignedPersonnel = null,
        DateTime? ScheduledDate = null,
        int? PurchaseRequestId = null);

    [ApiController]
    [Route("tenant/{companyId:int}/branches")]
    [Authorize(Policy = Policies.TenantAccess)]
    [RequiresModule(ErpModules.Branches)]
    public class BranchesController : ControllerBase
    {
        private readonly ITenantDbContextFactory _factory;
        private readonly TenantModuleService _moduleService;

        public BranchesController(ITenantDbContextFactory factory, TenantModuleService moduleService)
        {
            _factory = factory;
            _moduleService = moduleService;
        }

        [HttpGet]
        [Authorize(Policy = Policies.AnyRole)]
        public async Task<IActionResult> GetBranches(int companyId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await db.Branches.AsNoTracking()
                .OrderByDescending(b => b.IsHeadOffice)
                .ThenBy(b => b.BranchId)
                .ToListAsync());
        }

        [HttpPost]
        [Authorize(Policy = Policies.AdminOrAbove)]
        public async Task<IActionResult> CreateBranch(int companyId, [FromBody] Branch branch)
        {
            if (string.IsNullOrWhiteSpace(branch.BranchName))
                throw new BusinessRuleException("Branch name is required.");

            await using var db = await _factory.CreateAsync(companyId);
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var entity = new Branch
            {
                BranchCode = await CodeGeneratorService.NextCodeAsync(db, "Branch", "BR"),
                BranchName = branch.BranchName.Trim(),
                Address = branch.Address?.Trim(),
                ContactNumber = ContactValidator.NormalizeOrThrow(branch.ContactNumber),
                ManagerName = branch.ManagerName?.Trim(),
                IsHeadOffice = branch.IsHeadOffice,
                IsActive = true
            };
            await new BranchTransferService(db).EnsureSingleMainBranchOnSaveAsync(entity, isCreate: true);
            db.Branches.Add(entity);
            await db.SaveChangesAsync();
            AuditTrailService.Record(db, User.ToActor(), "Branch Created", "Branch", entity.BranchCode, entity.BranchName,
                module: "Branches", transactionReference: entity.BranchCode, branchId: entity.BranchId);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Created($"/tenant/{companyId}/branches/{entity.BranchId}", entity);
        }

        [HttpPut("{branchId:int}")]
        [Authorize(Policy = Policies.AdminOrAbove)]
        public async Task<IActionResult> UpdateBranch(int companyId, int branchId, [FromBody] Branch update)
        {
            if (string.IsNullOrWhiteSpace(update.BranchName))
                throw new BusinessRuleException("Branch name is required.");

            await using var db = await _factory.CreateAsync(companyId);
            var entity = await db.Branches.FindAsync(branchId)
                ?? throw BusinessRuleException.NotFound("Branch not found.");
            string oldName = entity.BranchName;
            var oldSnap = AuditTrailService.Snapshot(new { entity.BranchName, entity.Address, entity.ContactNumber, entity.ManagerName, entity.IsHeadOffice, entity.IsActive });

            await using var tx = await db.Database.BeginTransactionAsync();
            entity.BranchName = update.BranchName.Trim();
            entity.Address = update.Address?.Trim();
            entity.ContactNumber = ContactValidator.NormalizeOrThrow(update.ContactNumber);
            entity.ManagerName = update.ManagerName?.Trim();
            entity.IsHeadOffice = update.IsHeadOffice;
            entity.IsActive = update.IsActive;
            await new BranchTransferService(db).EnsureSingleMainBranchOnSaveAsync(entity, isCreate: false);
            AuditTrailService.Record(db, User.ToActor(), "Branch Updated", "Branch", branchId.ToString(), entity.BranchName,
                module: "Branches", transactionReference: entity.BranchCode, oldValues: oldSnap,
                newValues: AuditTrailService.Snapshot(new { entity.BranchName, entity.Address, entity.ContactNumber, entity.ManagerName, entity.IsHeadOffice, entity.IsActive }),
                branchId: branchId);
            await db.SaveChangesAsync();
            if (!string.Equals(oldName, entity.BranchName, StringComparison.Ordinal))
                await ReferenceSyncService.SyncBranchNameAsync(db, entity);
            await tx.CommitAsync();
            return Ok(entity);
        }

        [HttpPut("{branchId:int}/toggle-active")]
        [Authorize(Policy = Policies.AdminOrAbove)]
        public async Task<IActionResult> ToggleBranchActive(int companyId, int branchId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var entity = await db.Branches.FindAsync(branchId)
                ?? throw BusinessRuleException.NotFound("Branch not found.");

            if (entity.IsActive && entity.IsHeadOffice)
                throw new BusinessRuleException("Cannot deactivate the Main Branch (Head Office). Assign another active Main Branch first.");

            var oldActive = entity.IsActive;
            entity.IsActive = !entity.IsActive;
            string action = entity.IsActive ? "Branch Reactivated" : "Branch Archived";
            AuditTrailService.Record(
                db, User.ToActor(), action, "Branch", branchId.ToString(), entity.BranchName,
                module: "Branches", transactionReference: entity.BranchCode,
                oldValues: AuditTrailService.Snapshot(new { IsActive = oldActive }),
                newValues: AuditTrailService.Snapshot(new { entity.IsActive }),
                branchId: branchId);
            await db.SaveChangesAsync();
            return Ok(entity);
        }

        [HttpDelete("{branchId:int}")]
        [Authorize(Policy = Policies.AdminOrAbove)]
        public async Task<IActionResult> DeleteBranch(int companyId, int branchId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var entity = await db.Branches.FindAsync(branchId)
                ?? throw BusinessRuleException.NotFound("Branch not found.");

            if (entity.IsHeadOffice)
                throw new BusinessRuleException("Cannot delete the Main Branch (Head Office). Reassign another active Main Branch first.");

            bool hasRefs =
                await db.Sales.AsNoTracking().AnyAsync(s => s.BranchId == branchId) ||
                await db.Employees.AsNoTracking().AnyAsync(e => e.BranchId == branchId) ||
                await db.Departments.AsNoTracking().AnyAsync(d => d.BranchId == branchId) ||
                await db.PurchaseOrders.AsNoTracking().AnyAsync(p => p.BranchId == branchId) ||
                await db.PurchaseRequests.AsNoTracking().AnyAsync(p => p.BranchId == branchId) ||
                await db.GoodsReceipts.AsNoTracking().AnyAsync(g => g.BranchId == branchId) ||
                await db.AccountsPayable.AsNoTracking().AnyAsync(a => a.BranchId == branchId) ||
                await db.AccountsReceivable.AsNoTracking().AnyAsync(a => a.BranchId == branchId) ||
                await db.LeaveRequests.AsNoTracking().AnyAsync(l => l.BranchId == branchId) ||
                await db.ApprovalRequests.AsNoTracking().AnyAsync(a => a.BranchId == branchId) ||
                await db.ProductCostHistories.AsNoTracking().AnyAsync(c => c.BranchId == branchId) ||
                await db.DeliveryOrders.AsNoTracking().AnyAsync(d => d.BranchId == branchId || d.SourceBranchId == branchId || d.TargetBranchId == branchId) ||
                await db.PayrollPeriods.AsNoTracking().AnyAsync(p => p.BranchId == branchId) ||
                await db.FinancialTransactions.AsNoTracking().AnyAsync(f => f.BranchId == branchId) ||
                await db.StockMovements.AsNoTracking().AnyAsync(m => m.BranchId == branchId) ||
                await db.BranchInventories.AsNoTracking().AnyAsync(bi => bi.BranchId == branchId && bi.QuantityOnHand > 0m);

            if (hasRefs)
                throw new BusinessRuleException($"Cannot delete branch '{entity.BranchName}' because it has linked transactions, employees, or stock history. Archive/deactivate it instead.");

            var zeroStock = await db.BranchInventories.Where(bi => bi.BranchId == branchId).ToListAsync();
            if (zeroStock.Count > 0)
                db.BranchInventories.RemoveRange(zeroStock);

            string oldSnap = AuditTrailService.Snapshot(new { entity.BranchCode, entity.BranchName, entity.Address, entity.ManagerName }) ?? entity.BranchName;
            db.Branches.Remove(entity);
            AuditTrailService.Record(
                db, User.ToActor(), "Branch Deleted", "Branch", branchId.ToString(), entity.BranchName,
                module: "Branches", transactionReference: entity.BranchCode, oldValues: oldSnap, branchId: null);
            await db.SaveChangesAsync();
            return NoContent();
        }

        [HttpGet("stock")]
        [Authorize(Policy = Policies.AnyRole)]
        public async Task<IActionResult> GetBranchStock(int companyId, [FromQuery] int? branchId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var q =
                from bi in db.BranchInventories.AsNoTracking()
                join b in db.Branches.AsNoTracking() on bi.BranchId equals b.BranchId
                join p in db.Products.AsNoTracking() on bi.ProductId equals p.ProductId
                select new
                {
                    bi.BranchInventoryId,
                    bi.BranchId,
                    b.BranchCode,
                    b.BranchName,
                    bi.ProductId,
                    p.ProductCode,
                    p.ProductName,
                    bi.QuantityOnHand,
                    bi.ReorderLevel,
                    AverageCost = bi.AverageCost > 0 ? bi.AverageCost : (p.AverageCost > 0 ? p.AverageCost : p.CostPrice),
                    p.UnitPrice,
                    bi.LastUpdatedAt
                };
            if (branchId.HasValue) q = q.Where(x => x.BranchId == branchId.Value);
            return Ok(await q.OrderBy(x => x.BranchName).ThenBy(x => x.ProductName).ToListAsync());
        }

        [HttpGet("available-stock")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> GetAvailableSourceStock(int companyId, [FromQuery] int fromBranchId, [FromQuery] int productId)
        {
            if (productId <= 0)
                throw new BusinessRuleException("A valid product must be selected to check available stock.");
            await using var db = await _factory.CreateAsync(companyId);
            var info = await new BranchTransferService(db).GetSourceStockDetailsAsync(fromBranchId, productId);
            return Ok(new
            {
                FromBranchId = fromBranchId,
                ProductId = productId,
                info.AvailableQuantity,
                info.OnHandQuantity,
                info.ReservedOutQuantity,
                info.ReorderLevel,
                info.UnallocatedWarehouseQuantity
            });
        }

        [HttpPost("transfer-stock")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> TransferStock(int companyId, [FromBody] TransferBranchStockRequest? req)
        {
            if (req == null)
                throw new BusinessRuleException("Transfer request payload is required.");

            await using var db = await _factory.CreateAsync(companyId);
            var svc = new BranchTransferService(db);
            var actor = User.ToActor();

            if (req.ViaDelivery)
            {
                var delivery = await svc.DispatchTransferDeliveryAsync(
                    req.FromBranchId,
                    req.ToBranchId,
                    req.ProductId,
                    req.Quantity,
                    req.AssignedPersonnel,
                    req.ScheduledDate,
                    req.Notes,
                    actor,
                    req.PurchaseRequestId);
                return Ok(new
                {
                    ViaDelivery = true,
                    delivery.DeliveryOrderId,
                    delivery.DeliveryNumber,
                    Message = $"Dispatched Branch Transfer delivery {delivery.DeliveryNumber} ({delivery.TransferProductName} x{delivery.TransferQuantity:0.##}) to {delivery.CustomerName}."
                });
            }

            return Ok(await svc.ExecuteInstantTransferAsync(
                req.FromBranchId, req.ToBranchId, req.ProductId, req.Quantity, req.Notes, actor));
        }

        [HttpPost("supply-from-supplier")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        [RequiresModule(ErpModules.Procurement)]
        public async Task<IActionResult> SupplyFromSupplier(int companyId, [FromBody] Polarity.domain.contracts.SupplyBranchFromSupplierDto req)
        {
            if (req.Quantity <= 0)
                throw new BusinessRuleException("Supply quantity must be greater than zero.");
            if (req.UnitCost < 0 || req.AdditionalAcquisitionCost < 0)
                throw new BusinessRuleException("Costs cannot be negative.");

            await using var db = await _factory.CreateAsync(companyId);
            var toBranch = await db.Branches.AsNoTracking().FirstOrDefaultAsync(b => b.BranchId == req.ToBranchId)
                ?? throw BusinessRuleException.NotFound("Target branch not found.");
            if (!toBranch.IsActive)
                throw new BusinessRuleException($"Target branch '{toBranch.BranchName}' is inactive.");

            var actor = User.ToActor();
            var proc = new ProcurementService(db);

            var po = await proc.CreatePurchaseOrderAsync(new Polarity.domain.contracts.CreatePurchaseOrderDto
            {
                SupplierId = req.SupplierId,
                BranchId = toBranch.BranchId,
                ExpectedDeliveryDate = req.ExpectedDeliveryDate ?? DateTime.UtcNow.AddDays(req.ReceiveImmediately ? 0 : 3),
                TaxClassification = req.TaxClassification,
                IsTaxInclusive = req.IsTaxInclusive,
                VatRate = req.VatRate,
                PaymentMethod = req.CreatePayable ? PaymentMethods.Credit : PaymentMethods.Cash,
                Notes = string.IsNullOrWhiteSpace(req.Notes)
                    ? $"Direct branch supply for {toBranch.BranchCode} — {toBranch.BranchName}"
                    : req.Notes.Trim(),
                Items = new List<Polarity.domain.contracts.PurchaseLineInput>
                {
                    new()
                    {
                        ProductId = req.ProductId,
                        Quantity = req.Quantity,
                        UnitCost = req.UnitCost,
                        AdditionalAcquisitionCost = req.AdditionalAcquisitionCost
                    }
                }
            }, actor);

            var appr = await proc.ApprovePurchaseOrderAsync(po.PurchaseOrderId, actor, new Polarity.domain.contracts.ApprovePurchaseOrderDto
            {
                RevisedExpectedDeliveryDate = req.ExpectedDeliveryDate ?? DateTime.UtcNow.AddDays(req.ReceiveImmediately ? 0 : 3),
                AssignedPersonnel = req.AssignedPersonnel
            });

            GoodsReceipt? receipt = null;
            if (req.ReceiveImmediately && po.Items.Count > 0)
            {
                var (gr, _) = await proc.ReceiveGoodsAsync(po.PurchaseOrderId, new Polarity.domain.contracts.ReceiveGoodsDto
                {
                    ClientReference = $"BRSUP-{po.PurchaseOrderId}-{Guid.NewGuid():N}"[..36],
                    ReceivedBy = actor.Name,
                    BranchId = toBranch.BranchId,
                    Notes = $"Received at {toBranch.BranchCode} — {toBranch.BranchName}",
                    Items = po.Items.Select(i => new Polarity.domain.contracts.ReceiveLineInput
                    {
                        PurchaseOrderItemId = i.PurchaseOrderItemId,
                        QuantityReceived = i.OrderedQuantity
                    }).ToList()
                }, actor);
                receipt = gr;

                if (req.CreatePayable && !string.IsNullOrWhiteSpace(req.PaymentTerms))
                {
                    var autoAp = await db.AccountsPayable.FirstOrDefaultAsync(a => a.GoodsReceiptId == gr.GoodsReceiptId);
                    if (autoAp != null)
                    {
                        autoAp.PaymentTerms = req.PaymentTerms.Trim();
                        await db.SaveChangesAsync();
                    }
                }
            }

            string summaryMsg = receipt != null
                ? $"Supplied x{req.Quantity:0.##} into {toBranch.BranchCode} — {toBranch.BranchName} (PO {po.PoNumber}, Receipt {receipt.ReceiptNumber})."
                : $"Approved PO {po.PoNumber} and scheduled inbound delivery {appr.Delivery.DeliveryNumber} for {toBranch.BranchCode} — {toBranch.BranchName}.";

            return Ok(new Polarity.domain.contracts.SupplyBranchResultDto
            {
                Order = appr.Order,
                Delivery = appr.Delivery,
                Receipt = receipt,
                Message = summaryMsg
            });
        }

        [HttpGet("summary")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> GetBranchOperationalSummary(int companyId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var branches = await db.Branches.AsNoTracking().OrderBy(b => b.BranchCode).ToListAsync();
            var sales = await db.Sales.AsNoTracking().Where(s => s.Status != SaleStatus.Voided && s.BranchId != null)
                .GroupBy(s => s.BranchId!.Value)
                .Select(g => new { BranchId = g.Key, Count = g.Count(), Total = g.Sum(x => x.Total - x.RefundedAmount) })
                .ToDictionaryAsync(x => x.BranchId);
            var emps = await db.Employees.AsNoTracking().Where(e => e.IsActive && e.BranchId != null)
                .GroupBy(e => e.BranchId!.Value)
                .Select(g => new { BranchId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.BranchId);
            var stock = await db.BranchInventories.AsNoTracking()
                .GroupBy(i => i.BranchId)
                .Select(g => new { BranchId = g.Key, Units = g.Sum(x => x.QuantityOnHand) })
                .ToDictionaryAsync(x => x.BranchId);
            var dels = await db.DeliveryOrders.AsNoTracking().Where(d => d.BranchId != null)
                .GroupBy(d => d.BranchId!.Value)
                .Select(g => new { BranchId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.BranchId);

            return Ok(branches.Select(b => new
            {
                b.BranchId,
                b.BranchCode,
                b.BranchName,
                b.ManagerName,
                b.IsHeadOffice,
                b.IsActive,
                SalesCount = sales.TryGetValue(b.BranchId, out var s) ? s.Count : 0,
                SalesTotal = sales.TryGetValue(b.BranchId, out s) ? s.Total : 0m,
                EmployeeCount = emps.TryGetValue(b.BranchId, out var e) ? e.Count : 0,
                StockUnits = stock.TryGetValue(b.BranchId, out var st) ? st.Units : 0m,
                DeliveryCount = dels.TryGetValue(b.BranchId, out var d) ? d.Count : 0
            }));
        }
    }
}

