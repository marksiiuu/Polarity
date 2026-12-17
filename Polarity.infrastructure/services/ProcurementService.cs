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
        private readonly ApprovalService _approvals = new();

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
                .Select(g =>
                {
                    decimal totalQty = g.Sum(x => x.Quantity);
                    decimal weightedCost = totalQty > 0m
                        ? Math.Round(g.Sum(x => x.Quantity * x.UnitCost) / totalQty, 2, MidpointRounding.AwayFromZero)
                        : g.First().UnitCost;
                    decimal extraCost = Math.Round(g.Sum(x => x.AdditionalAcquisitionCost), 2, MidpointRounding.AwayFromZero);
                    return new { ProductId = g.Key, Qty = totalQty, Cost = weightedCost, ExtraCost = extraCost };
                })
                .ToList();

            var productIds = lines.Select(l => l.ProductId).ToList();
            var products = await _db.Products.Where(p => productIds.Contains(p.ProductId)).ToDictionaryAsync(p => p.ProductId);

            foreach (var l in lines)
                if (!products.ContainsKey(l.ProductId))
                    throw BusinessRuleException.NotFound($"Product #{l.ProductId} not found.");

            var nowUtc = DateTime.UtcNow;
            int? prBranchId = await ReferenceSyncService.ResolveEffectiveBranchIdAsync(_db, req.BranchId, actor.BranchId);
            var pr = new PurchaseRequest
            {
                RequestNumber = "TMP-" + Guid.NewGuid().ToString("N")[..20],
                RequestDate = nowUtc,
                NeededByDate = NormalizeCalendarDateUtc(req.NeededByDate),
                RequestedByUserId = actor.UserId,
                RequestedBy = actor.Name,
                Status = PurchaseRequestStatus.Pending,
                BranchId = prBranchId,
                SubmittedAt = nowUtc,
                DueAt = nowUtc.AddHours(48),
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

            await _approvals.EnsureSubmittedAsync(
                _db, "Procurement", "PurchaseRequest", pr.PurchaseRequestId.ToString(),
                pr.RequestNumber, $"Purchase Request • {pr.Items.Count} item(s)", actor,
                totalStages: 1, responsibleRole: "Manager", dueAt: pr.DueAt, branchId: pr.BranchId, remarks: pr.Notes);

            AuditTrailService.Record(_db, actor, "Purchase Request Created", "PurchaseRequest", pr.PurchaseRequestId.ToString(),
                $"{pr.RequestNumber} • {pr.Items.Count} item(s)",
                module: "Procurement", transactionReference: pr.RequestNumber,
                newValues: AuditTrailService.Snapshot(new { pr.RequestNumber, pr.Status, ItemCount = pr.Items.Count }),
                branchId: pr.BranchId);
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return pr;
        }

        public async Task<PurchaseRequest> UpdatePrStatusAsync(int prId, string newStatus, Actor actor, string? remarks = null)
        {
            var pr = await _db.PurchaseRequests.Include(x => x.Items).FirstOrDefaultAsync(x => x.PurchaseRequestId == prId)
                ?? throw BusinessRuleException.NotFound("Purchase request not found.");
            if (pr.Status != PurchaseRequestStatus.Pending && pr.Status != PurchaseRequestStatus.Returned)
                throw BusinessRuleException.Conflict($"Purchase request is already '{pr.Status}'.");

            string decision = newStatus switch
            {
                PurchaseRequestStatus.Approved => "Approve",
                PurchaseRequestStatus.Rejected => "Reject",
                PurchaseRequestStatus.Returned => "Return",
                _ => throw new BusinessRuleException($"Unsupported purchase request status '{newStatus}'.")
            };

            await using var tx = await _db.Database.BeginTransactionAsync();
            await _approvals.RecordDecisionAsync(
                _db, "Procurement", "PurchaseRequest", pr.PurchaseRequestId.ToString(),
                pr.RequestNumber, $"Purchase Request • {pr.Items.Count} item(s)",
                decision, remarks, actor,
                requireRemarksOnRejectOrReturn: true,
                requestedByUserIdFallback: pr.RequestedByUserId,
                requestedByNameFallback: pr.RequestedBy,
                submittedAtFallback: pr.SubmittedAt ?? pr.RequestDate,
                branchId: pr.BranchId);

            pr.Status = newStatus;
            pr.Remarks = string.IsNullOrWhiteSpace(remarks) ? pr.Remarks : remarks.Trim();
            if (newStatus == PurchaseRequestStatus.Approved)
            {
                pr.ApprovedBy = actor.Name;
                pr.ApprovedAt = DateTime.UtcNow;
            }
            else if (newStatus == PurchaseRequestStatus.Rejected)
            {
                pr.RejectedBy = actor.Name;
                pr.RejectedAt = DateTime.UtcNow;
                pr.RejectionReason = remarks?.Trim();
            }

            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return pr;
        }

        // ---------------- Purchase Orders ----------------

        public async Task<PurchaseOrder> CreatePurchaseOrderAsync(CreatePurchaseOrderDto req, Actor actor)
        {
            if (req.Items == null || req.Items.Count == 0)
                throw new BusinessRuleException("Purchase order must contain at least one item.");
            if (req.Items.Any(i => i.Quantity <= 0 || i.UnitCost < 0 || i.AdditionalAcquisitionCost < 0))
                throw new BusinessRuleException("Quantities must be positive and unit/acquisition costs cannot be negative.");

            string paymentMethod = string.IsNullOrWhiteSpace(req.PaymentMethod)
                ? PaymentMethods.Cash
                : req.PaymentMethod.Trim();
            if (!PaymentMethods.All.Contains(paymentMethod))
                throw new BusinessRuleException($"Payment method must be one of: {string.Join(", ", PaymentMethods.All)}.");

            var supplier = await _db.Suppliers.FirstOrDefaultAsync(s => s.SupplierId == req.SupplierId)
                ?? throw BusinessRuleException.NotFound("Supplier not found.");
            if (!supplier.IsActive)
                throw new BusinessRuleException($"Supplier '{supplier.SupplierName}' is inactive.");

            PurchaseRequest? linkedPr = null;
            if (req.PurchaseRequestId.HasValue)
            {
                linkedPr = await _db.PurchaseRequests.FindAsync(req.PurchaseRequestId.Value)
                    ?? throw BusinessRuleException.NotFound($"Purchase request #{req.PurchaseRequestId.Value} not found.");
                if (linkedPr.Status == PurchaseRequestStatus.Converted)
                    throw BusinessRuleException.Conflict($"Purchase request {linkedPr.RequestNumber} has already been converted to a purchase order.");
                if (linkedPr.Status != PurchaseRequestStatus.Approved)
                    throw BusinessRuleException.Conflict($"Only Approved purchase requests can be converted to a purchase order (current status: {linkedPr.Status}).");
            }

            var lines = req.Items.GroupBy(i => i.ProductId)
                .Select(g =>
                {
                    decimal totalQty = g.Sum(x => x.Quantity);
                    decimal weightedCost = totalQty > 0m
                        ? Math.Round(g.Sum(x => x.Quantity * x.UnitCost) / totalQty, 2, MidpointRounding.AwayFromZero)
                        : g.First().UnitCost;
                    decimal extraCost = Math.Round(g.Sum(x => x.AdditionalAcquisitionCost), 2, MidpointRounding.AwayFromZero);
                    return new { ProductId = g.Key, Qty = totalQty, Cost = weightedCost, ExtraCost = extraCost };
                })
                .ToList();

            var productIds = lines.Select(l => l.ProductId).ToList();
            var products = await _db.Products.Where(p => productIds.Contains(p.ProductId)).ToDictionaryAsync(p => p.ProductId);

            foreach (var l in lines)
                if (!products.ContainsKey(l.ProductId))
                    throw BusinessRuleException.NotFound($"Product #{l.ProductId} not found.");

            if (req.VatRate.HasValue && (req.VatRate.Value < 0 || req.VatRate.Value > 100))
                throw new BusinessRuleException("VAT rate must be between 0 and 100%.");

            string classification = string.IsNullOrWhiteSpace(req.TaxClassification)
                ? TaxClassifications.Vatable
                : req.TaxClassification.Trim();
            if (!TaxClassifications.All.Contains(classification))
                throw new BusinessRuleException($"Tax classification must be one of: {string.Join(", ", TaxClassifications.All)}.");

            var activeTaxCfg = await _db.TaxConfigurations.AsNoTracking()
                .Where(c => c.EffectiveFrom <= DateTime.UtcNow)
                .OrderByDescending(c => c.EffectiveFrom)
                .ThenByDescending(c => c.TaxConfigurationId)
                .FirstOrDefaultAsync();

            bool companyVatRegistered = activeTaxCfg == null || activeTaxCfg.VatRegistrationStatus == VatRegistrationStatuses.VatRegistered;
            decimal defaultVatRate = activeTaxCfg?.VatRatePercent ?? 12m;
            decimal effectiveVatRate = companyVatRegistered && supplier.IsVatRegistered && classification == TaxClassifications.Vatable
                ? (req.VatRate ?? defaultVatRate)
                : 0m;

            var items = lines.Select(l =>
            {
                var p = products[l.ProductId];
                decimal cost = Math.Round(l.Cost, 2);
                decimal baseUnit = p.AverageCost > 0 ? p.AverageCost : p.CostPrice;
                decimal baseline = Math.Round(baseUnit > 0 ? baseUnit : p.UnitPrice, 2);
                return new PurchaseOrderItem
                {
                    ProductId = p.ProductId,
                    ProductCode = p.ProductCode,
                    ProductName = p.ProductName,
                    OrderedQuantity = l.Qty,
                    ReceivedQuantity = 0,
                    BaselineUnitCost = baseline,
                    UnitCost = cost,
                    AdditionalAcquisitionCost = l.ExtraCost,
                    LineTotal = Math.Round(l.Qty * cost + l.ExtraCost, 2)
                };
            }).ToList();

            decimal rawSum = items.Sum(i => i.LineTotal);
            decimal baselineTotal = items.Sum(i => Math.Round(i.OrderedQuantity * i.BaselineUnitCost, 2));
            decimal priceVariance = Math.Round(items.Sum(i => i.OrderedQuantity * (i.UnitCost - i.BaselineUnitCost)), 2);
            var (_, inputVat, poTotal) = ComputeVatAndDiscountTotals(rawSum, 0m, req.IsTaxInclusive, effectiveVatRate);

            if (paymentMethod == PaymentMethods.Credit)
            {
                if (supplier.CreditHold)
                    throw new BusinessRuleException($"Supplier '{supplier.SupplierName}' is on Credit Hold and cannot accept credit purchase orders.");

                if (supplier.CreditLimit > 0m)
                {
                    decimal openAp = await _db.AccountsPayable.AsNoTracking()
                        .Where(a => a.SupplierId == supplier.SupplierId && a.Status != BalanceStatus.Paid && a.TotalAmount > a.PaidAmount)
                        .SumAsync(a => (decimal?)(a.TotalAmount - a.PaidAmount)) ?? 0m;

                    var openCreditPos = await _db.PurchaseOrders.AsNoTracking()
                        .Where(p => p.SupplierId == supplier.SupplierId &&
                                    p.PaymentMethod == PaymentMethods.Credit &&
                                    (p.Status == PurchaseOrderStatus.PendingApproval ||
                                     p.Status == PurchaseOrderStatus.Approved ||
                                     p.Status == PurchaseOrderStatus.PartiallyReceived))
                        .Select(p => new { p.PurchaseOrderId, p.TotalAmount })
                        .ToListAsync();

                    decimal unreceivedCreditPo = 0m;
                    if (openCreditPos.Count > 0)
                    {
                        var openPoIds = openCreditPos.Select(p => p.PurchaseOrderId).ToList();
                        var receivedByPo = await _db.GoodsReceipts.AsNoTracking()
                            .Where(r => openPoIds.Contains(r.PurchaseOrderId))
                            .GroupBy(r => r.PurchaseOrderId)
                            .Select(g => new { PurchaseOrderId = g.Key, TotalCost = g.Sum(r => r.TotalCost) })
                            .ToDictionaryAsync(x => x.PurchaseOrderId, x => x.TotalCost);

                        foreach (var openPo in openCreditPos)
                        {
                            decimal recAmt = receivedByPo.GetValueOrDefault(openPo.PurchaseOrderId, 0m);
                            unreceivedCreditPo += Math.Max(0m, openPo.TotalAmount - recAmt);
                        }
                    }

                    if (openAp + unreceivedCreditPo + poTotal > supplier.CreditLimit)
                    {
                        string pendingNote = unreceivedCreditPo > 0m ? $", Open Credit POs: ₱{unreceivedCreditPo:N2}" : string.Empty;
                        throw new BusinessRuleException(
                            $"Supplier credit limit exceeded for '{supplier.SupplierName}'. Limit: ₱{supplier.CreditLimit:N2}, Open AP: ₱{openAp:N2}{pendingNote}, PO Total: ₱{poTotal:N2}.");
                    }
                }
            }

            DateTime? expectedUtc = NormalizeCalendarDateUtc(req.ExpectedDeliveryDate);
            int? poBranchId = await ReferenceSyncService.ResolveEffectiveBranchIdAsync(_db, req.BranchId, actor.BranchId);

            var po = new PurchaseOrder
            {
                PoNumber = "TMP-" + Guid.NewGuid().ToString("N")[..20],
                OrderDate = DateTime.UtcNow,
                ExpectedDeliveryDate = expectedUtc,
                SupplierId = supplier.SupplierId,
                SupplierName = supplier.SupplierName,
                PurchaseRequestId = req.PurchaseRequestId,
                TotalAmount = poTotal,
                BaselineTotalAmount = baselineTotal,
                PriceVarianceAmount = priceVariance,
                TaxClassification = classification,
                IsTaxInclusive = req.IsTaxInclusive,
                VatRate = effectiveVatRate,
                InputVatAmount = inputVat,
                PaymentMethod = paymentMethod,
                Status = PurchaseOrderStatus.PendingApproval,
                CreatedByUserId = actor.UserId,
                CreatedBy = actor.Name,
                BranchId = poBranchId,
                SubmittedAt = DateTime.UtcNow,
                DueAt = DateTime.UtcNow.AddHours(48),
                Notes = req.Notes?.Trim(),
                Items = items
            };

            await using var tx = await _db.Database.BeginTransactionAsync();
            _db.PurchaseOrders.Add(po);
            await _db.SaveChangesAsync();
            po.PoNumber = $"PO-{po.OrderDate:yyyyMMdd}-{po.PurchaseOrderId:D5}";

            if (linkedPr != null)
            {
                linkedPr.Status = PurchaseRequestStatus.Converted;
                linkedPr.ConvertedPurchaseOrderId = po.PurchaseOrderId;
            }

            await _approvals.EnsureSubmittedAsync(
                _db, "Procurement", "PurchaseOrder", po.PurchaseOrderId.ToString(),
                po.PoNumber, $"PO • {po.SupplierName} (₱{po.TotalAmount:#,##0.00})", actor,
                totalStages: 1, responsibleRole: "Manager", dueAt: po.DueAt, branchId: po.BranchId, remarks: po.Notes);

            AuditTrailService.Record(_db, actor, "Purchase Order Created", "PurchaseOrder", po.PurchaseOrderId.ToString(),
                $"{po.PoNumber} • {po.SupplierName} • {po.PaymentMethod} • Total {po.TotalAmount:N2} • PriceVar {po.PriceVarianceAmount:+#,##0.00;-#,##0.00;0.00}",
                module: "Procurement", transactionReference: po.PoNumber,
                newValues: AuditTrailService.Snapshot(new { po.PoNumber, po.SupplierName, po.PaymentMethod, po.TotalAmount, po.TaxClassification, po.InputVatAmount }),
                branchId: po.BranchId);
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return po;
        }

        public async Task<ApprovePurchaseOrderResultDto> ApprovePurchaseOrderAsync(
            int poId, Actor actor, ApprovePurchaseOrderDto? req = null)
        {
            var po = await _db.PurchaseOrders.Include(x => x.Items).FirstOrDefaultAsync(x => x.PurchaseOrderId == poId)
                ?? throw BusinessRuleException.NotFound("Purchase order not found.");

            if (po.Status != PurchaseOrderStatus.PendingApproval)
                throw BusinessRuleException.Conflict($"Only pending purchase orders can be approved (current status: {po.Status}).");

            decimal reqDiscPct = req?.DelayDiscountPercent ?? 0m;
            if (reqDiscPct < 0m || reqDiscPct > 100m)
                throw new BusinessRuleException("Delay discount percentage must be between 0% and 100%.");

            DateTime arrivalUtc = NormalizeCalendarDateUtc(req?.RevisedExpectedDeliveryDate)
                ?? NormalizeCalendarDateUtc(po.ExpectedDeliveryDate)
                ?? DateTime.UtcNow.Date.AddDays(7).AddHours(12);

            DateTime? origUtc = NormalizeCalendarDateUtc(po.ExpectedDeliveryDate);
            bool delayedByShift = origUtc.HasValue && arrivalUtc.Date > origUtc.Value.Date;
            bool isDelayed = (req?.IsDelayed ?? false) || delayedByShift || reqDiscPct > 0m;
            decimal effectiveDiscountPct = isDelayed ? Math.Round(reqDiscPct, 2, MidpointRounding.AwayFromZero) : 0m;

            decimal rawSum = po.Items.Sum(i => i.LineTotal);
            var (discountAmt, inputVat, poTotal) = ComputeVatAndDiscountTotals(
                rawSum, effectiveDiscountPct, po.IsTaxInclusive,
                po.TaxClassification == TaxClassifications.Vatable ? po.VatRate : 0m);

            po.ExpectedDeliveryDate = arrivalUtc;
            po.IsDelayed = isDelayed;
            po.DelayDiscountPercent = effectiveDiscountPct;
            po.DelayDiscountAmount = discountAmt;
            po.DelayReason = string.IsNullOrWhiteSpace(req?.DelayReason) ? null : req.DelayReason.Trim();
            po.TotalAmount = poTotal;
            po.InputVatAmount = inputVat;
            po.Status = PurchaseOrderStatus.Approved;
            po.ApprovedAt = DateTime.UtcNow;
            po.ApprovedBy = actor.Name;

            var delivery = BuildInboundDelivery(po, arrivalUtc, req?.AssignedPersonnel);

            await using var tx = await _db.Database.BeginTransactionAsync();
            _db.DeliveryOrders.Add(delivery);
            await _db.SaveChangesAsync();

            delivery.DeliveryNumber = $"DEL-{delivery.CreatedAt:yyyyMMdd}-{delivery.DeliveryOrderId:D5}";
            po.LinkedDeliveryOrderId = delivery.DeliveryOrderId;
            po.LinkedDeliveryNumber = delivery.DeliveryNumber;

            await _approvals.RecordDecisionAsync(
                _db, "Procurement", "PurchaseOrder", po.PurchaseOrderId.ToString(),
                po.PoNumber, $"PO • {po.SupplierName} (₱{po.TotalAmount:#,##0.00})",
                "Approve", po.DelayReason ?? $"Linked {delivery.DeliveryNumber}", actor,
                requireRemarksOnRejectOrReturn: false,
                requestedByUserIdFallback: po.CreatedByUserId,
                requestedByNameFallback: po.CreatedBy,
                submittedAtFallback: po.SubmittedAt ?? po.OrderDate,
                branchId: po.BranchId);

            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            string priceSummary = po.PriceVarianceAmount == 0m
                ? "Purchase price variance: No change from baseline cost."
                : (po.PriceVarianceAmount > 0m
                    ? $"Purchase price variance: +₱{po.PriceVarianceAmount:N2} higher than baseline cost."
                    : $"Purchase price variance: -₱{Math.Abs(po.PriceVarianceAmount):N2} lower than baseline cost.");

            string arrivalText = arrivalUtc.ToString("MMMM dd, yyyy");
            string msg = po.IsDelayed
                ? $"{po.PoNumber} approved with delay discount ({po.DelayDiscountPercent:0.##}% / -₱{po.DelayDiscountAmount:N2}).\n{priceSummary}\nMoved to Deliveries ({delivery.DeliveryNumber}) — expected arrival: {arrivalText}."
                : $"{po.PoNumber} approved with no delivery delay.\n{priceSummary}\nGoods will be received on {arrivalText} — moved to Deliveries ({delivery.DeliveryNumber}).";

            return new ApprovePurchaseOrderResultDto
            {
                Order = po,
                Delivery = delivery,
                PriceVarianceAmount = po.PriceVarianceAmount,
                IsDelayed = po.IsDelayed,
                DelayDiscountAmount = po.DelayDiscountAmount,
                Message = msg
            };
        }

        public async Task<ApprovePurchaseOrderResultDto> DispatchDeliveryForApprovedPoAsync(
            int poId, Actor actor, ApprovePurchaseOrderDto? req = null)
        {
            var po = await _db.PurchaseOrders.Include(x => x.Items).FirstOrDefaultAsync(x => x.PurchaseOrderId == poId)
                ?? throw BusinessRuleException.NotFound("Purchase order not found.");

            if (po.Status != PurchaseOrderStatus.Approved && po.Status != PurchaseOrderStatus.PartiallyReceived)
                throw BusinessRuleException.Conflict($"Only Approved or Partially Received POs can dispatch to Delivery (current status: {po.Status}).");

            if (po.LinkedDeliveryOrderId.HasValue)
            {
                var existing = await _db.DeliveryOrders.FirstOrDefaultAsync(d => d.DeliveryOrderId == po.LinkedDeliveryOrderId.Value);
                if (existing != null)
                {
                    return new ApprovePurchaseOrderResultDto
                    {
                        Order = po,
                        Delivery = existing,
                        PriceVarianceAmount = po.PriceVarianceAmount,
                        IsDelayed = po.IsDelayed,
                        DelayDiscountAmount = po.DelayDiscountAmount,
                        Message = $"{po.PoNumber} is already linked to Delivery {existing.DeliveryNumber}."
                    };
                }
            }

            DateTime arrivalUtc = NormalizeCalendarDateUtc(req?.RevisedExpectedDeliveryDate)
                ?? NormalizeCalendarDateUtc(po.ExpectedDeliveryDate)
                ?? DateTime.UtcNow.Date.AddDays(7).AddHours(12);

            var delivery = BuildInboundDelivery(po, arrivalUtc, req?.AssignedPersonnel);

            await using var tx = await _db.Database.BeginTransactionAsync();
            _db.DeliveryOrders.Add(delivery);
            await _db.SaveChangesAsync();

            delivery.DeliveryNumber = $"DEL-{delivery.CreatedAt:yyyyMMdd}-{delivery.DeliveryOrderId:D5}";
            po.ExpectedDeliveryDate = arrivalUtc;
            po.LinkedDeliveryOrderId = delivery.DeliveryOrderId;
            po.LinkedDeliveryNumber = delivery.DeliveryNumber;

            StockLedger.Audit(_db, actor, "Inbound Delivery Created", "DeliveryOrder", delivery.DeliveryOrderId.ToString(),
                $"{delivery.DeliveryNumber} dispatched for {po.PoNumber} • Arrival {arrivalUtc:yyyy-MM-dd}");
            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            return new ApprovePurchaseOrderResultDto
            {
                Order = po,
                Delivery = delivery,
                PriceVarianceAmount = po.PriceVarianceAmount,
                IsDelayed = po.IsDelayed,
                DelayDiscountAmount = po.DelayDiscountAmount,
                Message = $"{po.PoNumber} moved to Delivery Management ({delivery.DeliveryNumber}) for receiving."
            };
        }

        private static DeliveryOrder BuildInboundDelivery(PurchaseOrder po, DateTime arrivalUtc, string? assignedPersonnel)
        {
            string itemsSummary = string.Join(", ", po.Items.Select(i => $"{i.ProductName} x{i.OrderedQuantity:0.##}"));
            if (itemsSummary.Length > 950) itemsSummary = itemsSummary[..947] + "...";

            return new DeliveryOrder
            {
                DeliveryNumber = "TMP-" + Guid.NewGuid().ToString("N")[..18],
                DeliveryType = DeliveryTypes.InboundProcurement,
                PurchaseOrderId = po.PurchaseOrderId,
                PoNumber = po.PoNumber,
                SupplierId = po.SupplierId,
                SupplierName = po.SupplierName,
                ExpectedTotalAmount = po.TotalAmount,
                IsDelayed = po.IsDelayed,
                DelayDiscountPercent = po.DelayDiscountPercent,
                DelayDiscountAmount = po.DelayDiscountAmount,
                CustomerName = po.SupplierName,
                DeliveryAddress = "Receiving Warehouse (Inbound Stock)",
                OrderDetails = itemsSummary,
                AssignedPersonnel = string.IsNullOrWhiteSpace(assignedPersonnel) ? null : assignedPersonnel.Trim(),
                ScheduledDate = arrivalUtc,
                Status = DeliveryStatus.Pending,
                BranchId = po.BranchId,
                Notes = po.IsDelayed
                    ? $"Delayed PO arrival ({po.DelayDiscountPercent:0.##}% discount: -₱{po.DelayDiscountAmount:N2}). {po.DelayReason}".Trim()
                    : $"Inbound shipment for {po.PoNumber}",
                CreatedAt = DateTime.UtcNow
            };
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

            await using var tx = await _db.Database.BeginTransactionAsync();
            po.Status = PurchaseOrderStatus.Cancelled;
            po.RejectionReason = reason.Trim();

            if (po.LinkedDeliveryOrderId.HasValue)
            {
                var linkedDelivery = await _db.DeliveryOrders.FindAsync(po.LinkedDeliveryOrderId.Value);
                if (linkedDelivery != null &&
                    linkedDelivery.Status != DeliveryStatus.Delivered &&
                    linkedDelivery.Status != DeliveryStatus.Cancelled)
                {
                    linkedDelivery.Status = DeliveryStatus.Cancelled;
                    linkedDelivery.Notes = $"Cancelled because PO {po.PoNumber} was cancelled: {reason.Trim()}";
                }
            }

            await _approvals.RecordDecisionAsync(
                _db, "Procurement", "PurchaseOrder", po.PurchaseOrderId.ToString(),
                po.PoNumber, $"PO • {po.SupplierName}", "Cancel", reason.Trim(), actor,
                requireRemarksOnRejectOrReturn: true,
                requestedByUserIdFallback: po.CreatedByUserId,
                requestedByNameFallback: po.CreatedBy,
                submittedAtFallback: po.SubmittedAt ?? po.OrderDate,
                branchId: po.BranchId);
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return po;
        }

        public async Task<PurchaseOrder> DecidePurchaseOrderAsync(int poId, string action, string? remarks, Actor actor)
        {
            var po = await _db.PurchaseOrders.Include(x => x.Items).FirstOrDefaultAsync(x => x.PurchaseOrderId == poId)
                ?? throw BusinessRuleException.NotFound("Purchase order not found.");

            if (po.Status != PurchaseOrderStatus.PendingApproval && po.Status != PurchaseOrderStatus.Returned)
                throw BusinessRuleException.Conflict($"Purchase order cannot be {action}ed from status '{po.Status}'.");

            var act = action.Trim();
            string targetStatus = act.ToLowerInvariant() switch
            {
                "reject" or "rejected" => PurchaseOrderStatus.Rejected,
                "return" or "returned" or "return for correction" => PurchaseOrderStatus.Returned,
                _ => throw new BusinessRuleException("Use Approve endpoint to approve and schedule delivery, or specify Reject/Return.")
            };

            await using var tx = await _db.Database.BeginTransactionAsync();
            await _approvals.RecordDecisionAsync(
                _db, "Procurement", "PurchaseOrder", po.PurchaseOrderId.ToString(),
                po.PoNumber, $"PO • {po.SupplierName} (₱{po.TotalAmount:#,##0.00})",
                act, remarks, actor,
                requireRemarksOnRejectOrReturn: true,
                requestedByUserIdFallback: po.CreatedByUserId,
                requestedByNameFallback: po.CreatedBy,
                submittedAtFallback: po.SubmittedAt ?? po.OrderDate,
                branchId: po.BranchId);

            po.Status = targetStatus;
            po.RejectionReason = remarks?.Trim();
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return po;
        }

        private static DateTime? NormalizeCalendarDateUtc(DateTime? dt)
        {
            if (!dt.HasValue) return null;
            DateTime d = dt.Value;
            if (d.Kind == DateTimeKind.Local)
                return d.Date.AddHours(12).ToUniversalTime();
            if (d.Kind == DateTimeKind.Utc && d.TimeOfDay != TimeSpan.Zero)
                return d.ToLocalTime().Date.AddHours(12).ToUniversalTime();
            return DateTime.SpecifyKind(d.Date.AddHours(12), DateTimeKind.Utc);
        }

        // ---------------- Goods Receiving via Delivery or Direct (supports partial deliveries) ----------------

        public async Task<DeliveryReceiveResultDto> ReceiveFromDeliveryAsync(
            int deliveryId, ReceiveGoodsDto req, Actor actor)
        {
            var delivery = await _db.DeliveryOrders.AsNoTracking().FirstOrDefaultAsync(d => d.DeliveryOrderId == deliveryId)
                ?? throw BusinessRuleException.NotFound("Delivery order not found.");

            if (delivery.DeliveryType != DeliveryTypes.InboundProcurement || !delivery.PurchaseOrderId.HasValue)
                throw new BusinessRuleException("Only Inbound Procurement delivery orders can receive stock into inventory.");
            if (delivery.Status == DeliveryStatus.Cancelled)
                throw BusinessRuleException.Conflict("Cancelled deliveries cannot be received.");

            var (receipt, _) = await ReceiveGoodsCoreAsync(delivery.PurchaseOrderId.Value, delivery.DeliveryOrderId, req, actor);
            var updatedDelivery = await _db.DeliveryOrders.AsNoTracking().FirstAsync(d => d.DeliveryOrderId == deliveryId);
            var updatedPo = await _db.PurchaseOrders.AsNoTracking().Include(x => x.Items).FirstAsync(p => p.PurchaseOrderId == delivery.PurchaseOrderId.Value);

            string discountNote = receipt.IsDelayed && receipt.DelayDiscountAmount > 0
                ? $" Delay discount applied: -₱{receipt.DelayDiscountAmount:N2} ({receipt.DelayDiscountPercent:0.##}%)."
                : "";
            string msg = $"Received {receipt.Items.Sum(i => i.QuantityReceived):0.##} unit(s) by {receipt.ReceivedBy} ({receipt.ReceiptNumber}) and added to Inventory.{discountNote}";

            return new DeliveryReceiveResultDto
            {
                Delivery = updatedDelivery,
                Receipt = receipt,
                Order = updatedPo,
                Message = msg
            };
        }

        public Task<(GoodsReceipt Receipt, bool IsDuplicate)> ReceiveGoodsAsync(
            int poId, ReceiveGoodsDto req, Actor actor) =>
            ReceiveGoodsCoreAsync(poId, null, req, actor);

        private async Task<(GoodsReceipt Receipt, bool IsDuplicate)> ReceiveGoodsCoreAsync(
            int poId, int? deliveryId, ReceiveGoodsDto req, Actor actor)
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
            if (req.DelayDiscountPercent.HasValue && (req.DelayDiscountPercent.Value < 0m || req.DelayDiscountPercent.Value > 100m))
                throw new BusinessRuleException("Delay discount percentage must be between 0% and 100%.");

            string receiverName = string.IsNullOrWhiteSpace(req.ReceivedBy) ? actor.Name : req.ReceivedBy.Trim();

            await using var tx = await _db.Database.BeginTransactionAsync();
            try
            {
                var po = await _db.PurchaseOrders.Include(x => x.Items).FirstOrDefaultAsync(x => x.PurchaseOrderId == poId)
                    ?? throw BusinessRuleException.NotFound("Purchase order not found.");

                if (po.Status != PurchaseOrderStatus.Approved && po.Status != PurchaseOrderStatus.PartiallyReceived)
                    throw BusinessRuleException.Conflict(
                        $"Goods can only be received for Approved or Partially Received purchase orders (current: {po.Status}).");

                DeliveryOrder? linkedDelivery = deliveryId.HasValue
                    ? await _db.DeliveryOrders.FirstOrDefaultAsync(d => d.DeliveryOrderId == deliveryId.Value)
                    : (po.LinkedDeliveryOrderId.HasValue
                        ? await _db.DeliveryOrders.FirstOrDefaultAsync(d => d.DeliveryOrderId == po.LinkedDeliveryOrderId.Value)
                        : null);

                // Respect delay discount already configured on PO, or apply arrival delay discount if newly marked delayed on delivery
                bool delayedOnArrival = (req.MarkDelayedOnArrival ?? false) ||
                    (po.ExpectedDeliveryDate.HasValue && DateTime.UtcNow.Date > po.ExpectedDeliveryDate.Value.Date && (req.DelayDiscountPercent ?? 0m) > 0m);
                decimal discountPct = po.DelayDiscountPercent > 0m
                    ? po.DelayDiscountPercent
                    : (delayedOnArrival ? Math.Round(req.DelayDiscountPercent ?? 0m, 2, MidpointRounding.AwayFromZero) : 0m);
                bool isDelayed = po.IsDelayed || delayedOnArrival || discountPct > 0m;

                int? effectiveBranchId = await ReferenceSyncService.ResolveEffectiveBranchIdAsync(_db, req.BranchId ?? po.BranchId, actor.BranchId);

                var receipt = new GoodsReceipt
                {
                    ReceiptNumber = "TMP-" + Guid.NewGuid().ToString("N")[..20],
                    ClientReference = req.ClientReference,
                    PurchaseOrderId = po.PurchaseOrderId,
                    PoNumber = po.PoNumber,
                    SupplierId = po.SupplierId,
                    SupplierName = po.SupplierName,
                    DeliveryOrderId = linkedDelivery?.DeliveryOrderId,
                    DeliveryNumber = linkedDelivery?.DeliveryNumber,
                    ReceivedDate = DateTime.UtcNow,
                    IsDelayed = isDelayed,
                    DelayDiscountPercent = discountPct,
                    DeliveryNoteNumber = req.DeliveryNoteNumber?.Trim(),
                    Notes = req.Notes?.Trim(),
                    ReceivedByUserId = actor.UserId,
                    ReceivedBy = receiverName,
                    BranchId = effectiveBranchId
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
                    decimal additionalForReceipt = poItem.OrderedQuantity > 0 && poItem.AdditionalAcquisitionCost > 0
                        ? Math.Round(poItem.AdditionalAcquisitionCost * (line.Qty / poItem.OrderedQuantity), 4, MidpointRounding.AwayFromZero)
                        : 0m;
                    decimal lineCost = Math.Round(line.Qty * poItem.UnitCost + additionalForReceipt, 2);

                    receipt.Items.Add(new GoodsReceiptItem
                    {
                        PurchaseOrderItemId = poItem.PurchaseOrderItemId,
                        ProductId = poItem.ProductId,
                        ProductCode = poItem.ProductCode,
                        ProductName = poItem.ProductName,
                        QuantityReceived = line.Qty,
                        UnitCost = poItem.UnitCost,
                        AdditionalAcquisitionCost = additionalForReceipt,
                        LineTotal = lineCost
                    });
                }

                decimal rawReceiptSum = receipt.Items.Sum(i => i.LineTotal);
                var (receiptDiscountAmt, receiptInputVat, receiptTotal) = ComputeVatAndDiscountTotals(
                    rawReceiptSum, discountPct, po.IsTaxInclusive,
                    po.TaxClassification == TaxClassifications.Vatable ? po.VatRate : 0m);

                receipt.TaxClassification = po.TaxClassification;
                receipt.IsTaxInclusive = po.IsTaxInclusive;
                receipt.VatRate = po.VatRate;
                receipt.DelayDiscountAmount = receiptDiscountAmt;
                receipt.InputVatAmount = receiptInputVat;
                receipt.TotalCost = receiptTotal;

                if (isDelayed && !po.IsDelayed)
                {
                    po.IsDelayed = true;
                    po.DelayDiscountPercent = discountPct;
                    po.DelayDiscountAmount = receiptDiscountAmt;
                    po.DelayReason = string.IsNullOrWhiteSpace(req.DelayReason) ? "Late delivery arrival discount" : req.DelayReason.Trim();
                }

                po.Status = po.Items.All(i => i.ReceivedQuantity >= i.OrderedQuantity)
                    ? PurchaseOrderStatus.Received
                    : PurchaseOrderStatus.PartiallyReceived;

                _db.GoodsReceipts.Add(receipt);
                await _db.SaveChangesAsync();

                receipt.ReceiptNumber = $"GR-{receipt.ReceivedDate:yyyyMMdd}-{receipt.GoodsReceiptId:D5}";

                foreach (var ri in receipt.Items)
                {
                    decimal oldQty = await _db.Inventories.AsNoTracking()
                        .Where(x => x.ProductId == ri.ProductId)
                        .Select(x => (decimal?)x.QuantityOnHand)
                        .FirstOrDefaultAsync() ?? 0m;

                    var prod = await _db.Products.FindAsync(ri.ProductId);
                    decimal prevAvg = prod == null ? 0m : (prod.AverageCost > 0 ? prod.AverageCost : prod.CostPrice);
                    decimal discountedUnit = discountPct > 0m
                        ? Math.Round(ri.UnitCost * (1m - discountPct / 100m), 4, MidpointRounding.AwayFromZero)
                        : ri.UnitCost;
                    decimal unitExVat = (po.IsTaxInclusive && po.VatRate > 0)
                        ? Math.Round(discountedUnit / (1m + po.VatRate / 100m), 4, MidpointRounding.AwayFromZero)
                        : discountedUnit;
                    decimal extraPerUnit = ri.QuantityReceived > 0
                        ? Math.Round(ri.AdditionalAcquisitionCost / ri.QuantityReceived, 4, MidpointRounding.AwayFromZero)
                        : 0m;
                    decimal landedUnitCost = unitExVat + extraPerUnit;

                    decimal baseQty = Math.Max(0m, oldQty);
                    decimal newAvg = (baseQty + ri.QuantityReceived) > 0 && landedUnitCost > 0
                        ? Math.Round((baseQty * prevAvg + ri.QuantityReceived * landedUnitCost) / (baseQty + ri.QuantityReceived), 4, MidpointRounding.AwayFromZero)
                        : prevAvg;

                    ri.UnitCostExVat = unitExVat;
                    ri.PreviousAverageCost = prevAvg;
                    ri.NewAverageCost = newAvg;

                    if (prod != null && landedUnitCost > 0)
                    {
                        prod.AverageCost = newAvg;
                        prod.CostPrice = Math.Round(newAvg, 2, MidpointRounding.AwayFromZero);
                        prod.LastPurchaseCost = Math.Round(landedUnitCost, 4, MidpointRounding.AwayFromZero);
                        prod.LastCostUpdatedAt = receipt.ReceivedDate;

                        _db.ProductCostHistories.Add(new ProductCostHistory
                        {
                            ProductId = prod.ProductId,
                            ProductCode = prod.ProductCode,
                            ProductName = prod.ProductName,
                            SupplierId = po.SupplierId,
                            SupplierName = po.SupplierName,
                            PurchaseOrderId = po.PurchaseOrderId,
                            PoNumber = po.PoNumber,
                            GoodsReceiptId = receipt.GoodsReceiptId,
                            ReceiptNumber = receipt.ReceiptNumber,
                            ReceivedQuantity = ri.QuantityReceived,
                            PurchaseUnitCost = ri.UnitCost,
                            AdditionalAcquisitionCost = ri.AdditionalAcquisitionCost,
                            UnitCostExVat = unitExVat,
                            PreviousAverageCost = prevAvg,
                            NewAverageCost = newAvg,
                            SellingPrice = prod.UnitPrice,
                            BranchId = effectiveBranchId,
                            RecordedAt = receipt.ReceivedDate
                        });
                    }

                    await StockLedger.ChangeStockAsync(
                        _db, ri.ProductId, ri.QuantityReceived, StockMovementTypes.PurchaseReceipt, actor,
                        "GoodsReceipt", receipt.GoodsReceiptId, receipt.ReceiptNumber,
                        $"Delivery {linkedDelivery?.DeliveryNumber ?? "Direct"} • PO {po.PoNumber} • Received by {receiverName}",
                        unitCost: landedUnitCost, costAfter: newAvg, branchId: effectiveBranchId);
                }

                if (linkedDelivery != null)
                {
                    linkedDelivery.ReceivedBy = receiverName;
                    linkedDelivery.GoodsReceiptId = receipt.GoodsReceiptId;
                    linkedDelivery.GoodsReceiptNumber = receipt.ReceiptNumber;
                    linkedDelivery.DeliveredDate = receipt.ReceivedDate;
                    linkedDelivery.IsDelayed = isDelayed;
                    linkedDelivery.DelayDiscountPercent = discountPct;
                    linkedDelivery.DelayDiscountAmount = receipt.DelayDiscountAmount;
                    linkedDelivery.ProofOfDelivery = $"Received by {receiverName} • {receipt.ReceiptNumber}";
                    linkedDelivery.Status = po.Status == PurchaseOrderStatus.Received
                        ? DeliveryStatus.Delivered
                        : DeliveryStatus.InTransit;
                }

                string poPayMethod = string.IsNullOrWhiteSpace(po.PaymentMethod) ? PaymentMethods.Cash : po.PaymentMethod;

                _db.FinancialTransactions.Add(new FinancialTransaction
                {
                    TransactionDate = receipt.ReceivedDate,
                    TransactionType = FinancialTransactionTypes.Expense,
                    Category = "Inventory Purchases",
                    Amount = receipt.TotalCost,
                    PaymentMethod = poPayMethod,
                    SourceType = SourceGoodsReceipt,
                    SourceId = receipt.GoodsReceiptId,
                    Reference = receipt.ReceiptNumber,
                    Description = $"Goods received for {po.PoNumber} ({po.SupplierName}) • {poPayMethod} • By {receiverName}",
                    BranchId = effectiveBranchId,
                    CreatedByUserId = actor.UserId,
                    CreatedBy = actor.Name
                });

                if (string.Equals(poPayMethod, PaymentMethods.Credit, StringComparison.OrdinalIgnoreCase) && receipt.TotalCost > 0m)
                {
                    int termsDays = await _db.Suppliers.AsNoTracking()
                        .Where(s => s.SupplierId == po.SupplierId)
                        .Select(s => s.PaymentTermsDays)
                        .FirstOrDefaultAsync();
                    if (termsDays <= 0) termsDays = 30;

                    var ap = new AccountPayable
                    {
                        ReferenceNumber = "TMP-" + Guid.NewGuid().ToString("N")[..18],
                        SupplierId = po.SupplierId,
                        SupplierName = po.SupplierName,
                        GoodsReceiptId = receipt.GoodsReceiptId,
                        BranchId = effectiveBranchId,
                        IssueDate = receipt.ReceivedDate,
                        DueDate = receipt.ReceivedDate.AddDays(termsDays),
                        PaymentTerms = $"Net {termsDays}",
                        TotalAmount = receipt.TotalCost,
                        PaidAmount = 0m,
                        Status = BalanceStatus.Unpaid,
                        Notes = $"Auto-AP from Credit PO {po.PoNumber} / {receipt.ReceiptNumber}"
                    };
                    _db.AccountsPayable.Add(ap);
                    await _db.SaveChangesAsync();
                    ap.ReferenceNumber = $"AP-{ap.IssueDate:yyyyMMdd}-{ap.AccountPayableId:D5}";

                    AuditTrailService.Record(_db, actor, "Payable Created", "AccountPayable", ap.AccountPayableId.ToString(),
                        $"{ap.ReferenceNumber} • {ap.SupplierName} • {ap.TotalAmount:N2} ({po.PoNumber})",
                        module: "Finance", transactionReference: ap.ReferenceNumber, branchId: effectiveBranchId);
                }

                AuditTrailService.Record(_db, actor, "Goods Received", "GoodsReceipt", receipt.GoodsReceiptId.ToString(),
                    $"{receipt.ReceiptNumber} for {po.PoNumber} • Received by {receiverName} • {receipt.Items.Count} item(s) • Cost {receipt.TotalCost:N2}",
                    module: "Procurement",
                    transactionReference: po.PoNumber,
                    newValues: AuditTrailService.Snapshot(new { receipt.ReceiptNumber, po.PoNumber, receipt.TotalCost, receipt.InputVatAmount, Receiver = receiverName }),
                    branchId: effectiveBranchId);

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
                _db.ChangeTracker.Clear();
                throw;
            }
        }

        private static (decimal DiscountAmount, decimal InputVat, decimal Total) ComputeVatAndDiscountTotals(
            decimal rawSum, decimal discountPercent, bool isTaxInclusive, decimal vatRate)
        {
            if (rawSum <= 0m) return (0m, 0m, 0m);

            decimal discPct = Math.Clamp(discountPercent, 0m, 100m);
            if (vatRate <= 0m)
            {
                decimal disc = discPct > 0m ? Math.Round(rawSum * discPct / 100m, 2, MidpointRounding.AwayFromZero) : 0m;
                return (disc, 0m, Math.Max(0m, rawSum - disc));
            }
            if (isTaxInclusive)
            {
                decimal total = discPct > 0m ? Math.Round(rawSum * (1m - discPct / 100m), 2, MidpointRounding.AwayFromZero) : rawSum;
                decimal disc = rawSum - total;
                decimal vat = total - Math.Round(total / (1m + vatRate / 100m), 2, MidpointRounding.AwayFromZero);
                return (disc, vat, total);
            }
            else
            {
                decimal disc = discPct > 0m ? Math.Round(rawSum * discPct / 100m, 2, MidpointRounding.AwayFromZero) : 0m;
                decimal discountedNet = Math.Max(0m, rawSum - disc);
                decimal vat = Math.Round(discountedNet * vatRate / 100m, 2, MidpointRounding.AwayFromZero);
                return (disc, vat, discountedNet + vat);
            }
        }
    }
}
