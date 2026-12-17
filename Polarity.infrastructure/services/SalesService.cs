using Microsoft.EntityFrameworkCore;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.infrastructure.data;

namespace Polarity.infrastructure.services
{
    /// <summary>
    /// POS business rules: sale creation, voids and returns. Every operation that
    /// touches several tables runs in a single database transaction so stock,
    /// sales, the financial ledger and the audit log can never get out of sync.
    /// </summary>
    public class SalesService
    {
        public const string SourceSale = "Sale";
        public const string SourceSaleVoid = "SaleVoid";
        public const string SourceSaleReturn = "SaleReturn";

        private readonly TenantErpDbContext _db;

        public SalesService(TenantErpDbContext db)
        {
            _db = db;
        }

        // ------------------------------------------------------------------ CREATE

        public async Task<(Sale Sale, bool IsDuplicate)> CreateSaleAsync(
            CreateSaleRequest request, Actor actor)
        {
            if (string.IsNullOrWhiteSpace(request.ClientReference) ||
                request.ClientReference.Length > 64)
                throw new BusinessRuleException("A valid client reference is required.");

            // Idempotency: a retried request returns the sale created the first time.
            var existing = await LoadSaleByReferenceAsync(request.ClientReference);
            if (existing != null)
                return (existing, true);

            if (request.Items == null || request.Items.Count == 0)
                throw new BusinessRuleException("The cart is empty.");

            if (request.Items.Any(i => i.Quantity <= 0))
                throw new BusinessRuleException("Item quantities must be greater than zero.");

            if (!PaymentMethods.All.Contains(request.PaymentMethod))
                throw new BusinessRuleException(
                    $"Payment method must be one of: {string.Join(", ", PaymentMethods.All)}.");

            if (request.PaymentMethod == PaymentMethods.Credit && !request.CustomerId.HasValue)
                throw new BusinessRuleException("A customer must be selected when using Credit payment terms.");

            if (request.DiscountAmount < 0)
                throw new BusinessRuleException("Discount cannot be negative.");

            if (request.TaxRate < 0 || request.TaxRate > 100)
                throw new BusinessRuleException("Tax rate must be between 0 and 100%.");

            string classification = string.IsNullOrWhiteSpace(request.TaxClassification)
                ? TaxClassifications.Vatable
                : request.TaxClassification.Trim();
            if (!TaxClassifications.All.Contains(classification))
                throw new BusinessRuleException($"Tax classification must be one of: {string.Join(", ", TaxClassifications.All)}.");

            var activeTaxCfg = await _db.TaxConfigurations.AsNoTracking()
                .Where(c => c.EffectiveFrom <= DateTime.UtcNow)
                .OrderByDescending(c => c.EffectiveFrom)
                .ThenByDescending(c => c.TaxConfigurationId)
                .FirstOrDefaultAsync();

            bool companyVatRegistered = activeTaxCfg == null || activeTaxCfg.VatRegistrationStatus == VatRegistrationStatuses.VatRegistered;
            decimal defaultVatRate = activeTaxCfg?.VatRatePercent ?? 12m;
            decimal effectiveTaxRate = companyVatRegistered && classification == TaxClassifications.Vatable
                ? (request.TaxRate > 0 ? request.TaxRate : defaultVatRate)
                : 0m;

            // Merge duplicate product lines.
            var lines = request.Items
                .GroupBy(i => i.ProductId)
                .Select(g => new { ProductId = g.Key, Quantity = g.Sum(x => x.Quantity) })
                .ToList();

            var productIds = lines.Select(l => l.ProductId).ToList();
            var products = await _db.Products
                .Where(p => productIds.Contains(p.ProductId))
                .ToDictionaryAsync(p => p.ProductId);

            foreach (var line in lines)
            {
                if (!products.TryGetValue(line.ProductId, out var p))
                    throw BusinessRuleException.NotFound($"Product #{line.ProductId} was not found.");
                if (!p.IsActive)
                    throw new BusinessRuleException($"'{p.ProductName}' is inactive and cannot be sold.");
            }

            request.CustomerId = ReferenceSyncService.NormalizePositiveId(request.CustomerId);
            string? customerName = request.CustomerName?.Trim();
            Customer? selectedCustomer = null;
            if (request.CustomerId.HasValue)
            {
                selectedCustomer = await _db.Customers
                    .FirstOrDefaultAsync(c => c.CustomerId == request.CustomerId.Value)
                    ?? throw BusinessRuleException.NotFound("Customer not found.");
                if (!selectedCustomer.IsActive)
                    throw new BusinessRuleException($"Customer '{selectedCustomer.CustomerName}' is inactive.");
                customerName = selectedCustomer.CustomerName;
            }

            // Prices always come from the database, never from the client.
            var items = lines.Select(l =>
            {
                var p = products[l.ProductId];
                decimal effectiveCost = p.AverageCost > 0 ? p.AverageCost : p.CostPrice;
                return new SaleItem
                {
                    ProductId = p.ProductId,
                    ProductCode = p.ProductCode,
                    ProductName = p.ProductName,
                    UnitPrice = p.UnitPrice,
                    UnitCost = effectiveCost,
                    Quantity = l.Quantity,
                    LineTotal = Math.Round(p.UnitPrice * l.Quantity, 2)
                };
            }).ToList();

            decimal subtotal = items.Sum(i => i.LineTotal);
            decimal discount = Math.Round(request.DiscountAmount, 2);
            if (discount > subtotal)
                throw new BusinessRuleException("Discount cannot exceed the subtotal.");

            decimal taxable = subtotal - discount;
            decimal tax;
            decimal total;
            if (effectiveTaxRate <= 0)
            {
                tax = 0m;
                total = taxable;
            }
            else if (request.IsTaxInclusive)
            {
                total = taxable;
                tax = total - Math.Round(total / (1m + effectiveTaxRate / 100m), 2, MidpointRounding.AwayFromZero);
            }
            else
            {
                tax = Math.Round(taxable * effectiveTaxRate / 100m, 2, MidpointRounding.AwayFromZero);
                total = taxable + tax;
            }

            decimal received;
            decimal change;
            if (request.PaymentMethod == PaymentMethods.Cash)
            {
                received = Math.Round(request.AmountReceived, 2);
                if (received < total)
                    throw new BusinessRuleException(
                        $"Amount received ({received:N2}) is less than the total due ({total:N2}).");
                change = received - total;
            }
            else
            {
                received = total;
                change = 0;
            }

            if (request.PaymentMethod == PaymentMethods.Credit && selectedCustomer != null)
            {
                if (selectedCustomer.CreditHold)
                    throw new BusinessRuleException($"Customer '{selectedCustomer.CustomerName}' is on Credit Hold and cannot make credit purchases.");

                if (selectedCustomer.CreditLimit > 0)
                {
                    decimal openAr = await _db.AccountsReceivable.AsNoTracking()
                        .Where(a => a.CustomerId == selectedCustomer.CustomerId && a.Status != BalanceStatus.Paid)
                        .SumAsync(a => (decimal?)(a.TotalAmount - a.PaidAmount)) ?? 0m;
                    if (openAr + total > selectedCustomer.CreditLimit)
                        throw new BusinessRuleException(
                            $"Credit limit exceeded for '{selectedCustomer.CustomerName}'. Limit: ₱{selectedCustomer.CreditLimit:N2}, Open AR: ₱{openAr:N2}, Sale Total: ₱{total:N2}.");
                }
            }

            int? effectiveBranchId = await ReferenceSyncService.ResolveEffectiveBranchIdAsync(_db, request.BranchId, actor.BranchId);

            var sale = new Sale
            {
                SaleNumber = "TMP-" + Guid.NewGuid().ToString("N")[..20],
                ClientReference = request.ClientReference,
                SaleDate = DateTime.UtcNow,
                CustomerId = request.CustomerId,
                CustomerName = string.IsNullOrWhiteSpace(customerName) ? null : customerName,
                BranchId = effectiveBranchId,
                Subtotal = subtotal,
                DiscountAmount = discount,
                TaxRate = effectiveTaxRate,
                TaxAmount = tax,
                Total = total,
                TaxClassification = classification,
                IsTaxInclusive = request.IsTaxInclusive,
                PaymentMethod = request.PaymentMethod,
                PaymentReference = request.PaymentReference?.Trim(),
                AmountReceived = request.PaymentMethod == PaymentMethods.Credit ? 0m : received,
                ChangeAmount = change,
                Status = SaleStatus.Completed,
                CashierUserId = actor.UserId,
                CashierName = actor.Name,
                Notes = request.Notes?.Trim(),
                Items = items
            };

            await using var tx = await _db.Database.BeginTransactionAsync();
            try
            {
                _db.Sales.Add(sale);
                await _db.SaveChangesAsync();

                sale.SaleNumber = $"INV-{sale.SaleDate:yyyyMMdd}-{sale.SaleId:D6}";

                foreach (var item in sale.Items)
                {
                    await StockLedger.ChangeStockAsync(
                        _db, item.ProductId, -item.Quantity, StockMovementTypes.Sale, actor,
                        "Sale", sale.SaleId, sale.SaleNumber,
                        unitCost: item.UnitCost, costAfter: item.UnitCost, branchId: effectiveBranchId);
                }

                if (sale.PaymentMethod == PaymentMethods.Credit && selectedCustomer != null)
                {
                    int termsDays = selectedCustomer.PaymentTermsDays > 0 ? selectedCustomer.PaymentTermsDays : 30;
                    var ar = new AccountReceivable
                    {
                        ReferenceNumber = "TMP-" + Guid.NewGuid().ToString("N")[..18],
                        CustomerId = selectedCustomer.CustomerId,
                        CustomerName = selectedCustomer.CustomerName,
                        SaleId = sale.SaleId,
                        BranchId = effectiveBranchId,
                        IssueDate = sale.SaleDate,
                        DueDate = sale.SaleDate.AddDays(termsDays),
                        PaymentTerms = $"Net {termsDays}",
                        TotalAmount = sale.Total,
                        PaidAmount = 0m,
                        Status = BalanceStatus.Unpaid,
                        Notes = $"Credit sale {sale.SaleNumber}"
                    };
                    _db.AccountsReceivable.Add(ar);
                    await _db.SaveChangesAsync();
                    ar.ReferenceNumber = $"AR-{ar.IssueDate:yyyyMMdd}-{ar.AccountReceivableId:D5}";
                }

                _db.FinancialTransactions.Add(new FinancialTransaction
                {
                    TransactionDate = sale.SaleDate,
                    TransactionType = FinancialTransactionTypes.Income,
                    Category = "Sales Revenue",
                    Amount = sale.Total,
                    PaymentMethod = sale.PaymentMethod,
                    SourceType = SourceSale,
                    SourceId = sale.SaleId,
                    Reference = sale.SaleNumber,
                    Description = $"POS sale {sale.SaleNumber}",
                    BranchId = effectiveBranchId,
                    CreatedByUserId = actor.UserId,
                    CreatedBy = actor.Name
                });

                AuditTrailService.Record(_db, actor, "Sale Completed", "Sale", sale.SaleId.ToString(),
                    $"{sale.SaleNumber} • {sale.Items.Count} line(s) • Total {sale.Total:N2} • {sale.PaymentMethod}",
                    module: "POS",
                    transactionReference: sale.SaleNumber,
                    newValues: AuditTrailService.Snapshot(new { sale.SaleNumber, sale.Total, sale.TaxAmount, sale.PaymentMethod, sale.CustomerName }),
                    branchId: effectiveBranchId);

                await _db.SaveChangesAsync();
                await tx.CommitAsync();
                return (sale, false);
            }
            catch (DbUpdateException)
            {
                await tx.RollbackAsync();
                _db.ChangeTracker.Clear();

                // A concurrent request with the same client reference may have won the race.
                var winner = await LoadSaleByReferenceAsync(request.ClientReference);
                if (winner != null)
                    return (winner, true);
                throw;
            }
            catch
            {
                await tx.RollbackAsync();
                _db.ChangeTracker.Clear();
                throw;
            }
        }

        // ------------------------------------------------------------------ VOID

        public async Task<Sale> VoidSaleAsync(int saleId, VoidSaleRequest request, Actor actor)
        {
            if (string.IsNullOrWhiteSpace(request.Reason))
                throw new BusinessRuleException("A reason is required to void a sale.");

            await using var tx = await _db.Database.BeginTransactionAsync();
            try
            {
                var sale = await _db.Sales.Include(s => s.Items)
                    .FirstOrDefaultAsync(s => s.SaleId == saleId)
                    ?? throw BusinessRuleException.NotFound("Sale not found.");

                if (sale.Status == SaleStatus.Voided)
                    throw BusinessRuleException.Conflict("This sale has already been voided.");

                if (sale.Status != SaleStatus.Completed || sale.Items.Any(i => i.ReturnedQuantity > 0))
                    throw BusinessRuleException.Conflict(
                        "Sales with processed returns cannot be voided. Use a return instead.");

                var linkedAr = await _db.AccountsReceivable.FirstOrDefaultAsync(a => a.SaleId == sale.SaleId);
                if (linkedAr != null)
                {
                    if (linkedAr.PaidAmount > 0m)
                        throw BusinessRuleException.Conflict($"Cannot void credit sale {sale.SaleNumber}: ₱{linkedAr.PaidAmount:N2} has already been collected on {linkedAr.ReferenceNumber}.");
                    linkedAr.TotalAmount = 0m;
                    linkedAr.Status = BalanceStatus.Paid;
                    linkedAr.Notes = string.IsNullOrWhiteSpace(linkedAr.Notes)
                        ? $"Voided: {request.Reason.Trim()}"
                        : $"{linkedAr.Notes} [Voided: {request.Reason.Trim()}]";
                }

                int? branchId = await ReferenceSyncService.ResolveEffectiveBranchIdAsync(_db, sale.BranchId, actor.BranchId);
                foreach (var item in sale.Items)
                {
                    await StockLedger.ChangeStockAsync(
                        _db, item.ProductId, item.Quantity, StockMovementTypes.SaleVoid, actor,
                        "Sale", sale.SaleId, sale.SaleNumber, request.Reason.Trim(),
                        unitCost: item.UnitCost, costAfter: item.UnitCost, branchId: branchId);
                }

                sale.Status = SaleStatus.Voided;
                sale.VoidedAt = DateTime.UtcNow;
                sale.VoidedBy = actor.Name;
                sale.VoidReason = request.Reason.Trim();

                _db.FinancialTransactions.Add(new FinancialTransaction
                {
                    TransactionDate = sale.VoidedAt.Value,
                    TransactionType = FinancialTransactionTypes.Income,
                    Category = "Sales Voids",
                    Amount = -sale.Total,
                    PaymentMethod = sale.PaymentMethod,
                    SourceType = SourceSaleVoid,
                    SourceId = sale.SaleId,
                    Reference = sale.SaleNumber,
                    Description = $"Void of {sale.SaleNumber}: {sale.VoidReason}",
                    BranchId = branchId,
                    CreatedByUserId = actor.UserId,
                    CreatedBy = actor.Name
                });

                AuditTrailService.Record(_db, actor, "Sale Voided", "Sale", sale.SaleId.ToString(),
                    $"{sale.SaleNumber} • Total {sale.Total:N2} • Reason: {sale.VoidReason}",
                    module: "POS",
                    transactionReference: sale.SaleNumber,
                    oldValues: AuditTrailService.Snapshot(new { Status = SaleStatus.Completed, sale.Total }),
                    newValues: AuditTrailService.Snapshot(new { Status = SaleStatus.Voided }),
                    reason: sale.VoidReason,
                    branchId: branchId);

                await _db.SaveChangesAsync();
                await tx.CommitAsync();
                return sale;
            }
            catch
            {
                await tx.RollbackAsync();
                _db.ChangeTracker.Clear();
                throw;
            }
        }

        // ------------------------------------------------------------------ RETURN

        public async Task<SaleReturn> CreateReturnAsync(int saleId, CreateReturnRequest request, Actor actor)
        {
            if (string.IsNullOrWhiteSpace(request.Reason))
                throw new BusinessRuleException("A reason is required for returns.");
            if (request.Items == null || request.Items.Count == 0 || request.Items.All(i => i.Quantity <= 0))
                throw new BusinessRuleException("Select at least one item to return.");
            if (request.Items.Any(i => i.Quantity < 0))
                throw new BusinessRuleException("Return quantities cannot be negative.");

            await using var tx = await _db.Database.BeginTransactionAsync();
            try
            {
                var sale = await _db.Sales.Include(s => s.Items)
                    .FirstOrDefaultAsync(s => s.SaleId == saleId)
                    ?? throw BusinessRuleException.NotFound("Sale not found.");

                if (sale.Status == SaleStatus.Voided)
                    throw BusinessRuleException.Conflict("Voided sales cannot be returned.");
                if (sale.Status == SaleStatus.Returned)
                    throw BusinessRuleException.Conflict("All items of this sale were already returned.");

                // Refunds include the proportional share of discount and tax.
                decimal ratio = sale.Subtotal > 0 ? sale.Total / sale.Subtotal : 0m;

                var ret = new SaleReturn
                {
                    ReturnNumber = "TMP-" + Guid.NewGuid().ToString("N")[..20],
                    SaleId = sale.SaleId,
                    ReturnDate = DateTime.UtcNow,
                    Reason = request.Reason.Trim(),
                    ProcessedByUserId = actor.UserId,
                    ProcessedBy = actor.Name
                };

                foreach (var reqItem in request.Items.Where(i => i.Quantity > 0)
                             .GroupBy(i => i.SaleItemId)
                             .Select(g => new { SaleItemId = g.Key, Quantity = g.Sum(x => x.Quantity), Restock = g.First().Restock }))
                {
                    var item = sale.Items.FirstOrDefault(i => i.SaleItemId == reqItem.SaleItemId)
                        ?? throw new BusinessRuleException($"Line #{reqItem.SaleItemId} does not belong to this sale.");

                    decimal returnable = item.Quantity - item.ReturnedQuantity;
                    if (reqItem.Quantity > returnable)
                        throw BusinessRuleException.Conflict(
                            $"Cannot return {reqItem.Quantity:0.##} of '{item.ProductName}'. Returnable quantity: {returnable:0.##}.");

                    item.ReturnedQuantity += reqItem.Quantity;

                    ret.Items.Add(new SaleReturnItem
                    {
                        SaleItemId = item.SaleItemId,
                        ProductId = item.ProductId,
                        Quantity = reqItem.Quantity,
                        RefundAmount = Math.Round(item.UnitPrice * reqItem.Quantity * ratio, 2, MidpointRounding.AwayFromZero),
                        Restocked = reqItem.Restock
                    });
                }

                ret.RefundAmount = ret.Items.Sum(i => i.RefundAmount);

                // Never refund more than what remains (rounding guard).
                decimal remaining = sale.Total - sale.RefundedAmount;
                if (ret.RefundAmount > remaining)
                {
                    decimal diff = ret.RefundAmount - remaining;
                    ret.Items.Last().RefundAmount -= diff;
                    ret.RefundAmount = remaining;
                }

                sale.RefundedAmount += ret.RefundAmount;
                sale.Status = sale.Items.All(i => i.ReturnedQuantity >= i.Quantity)
                    ? SaleStatus.Returned
                    : SaleStatus.PartiallyReturned;

                _db.SaleReturns.Add(ret);
                await _db.SaveChangesAsync();

                ret.ReturnNumber = $"RET-{ret.ReturnDate:yyyyMMdd}-{ret.SaleReturnId:D6}";

                int? retBranchId = await ReferenceSyncService.ResolveEffectiveBranchIdAsync(_db, sale.BranchId, actor.BranchId);
                foreach (var ri in ret.Items.Where(i => i.Restocked))
                {
                    var saleItem = sale.Items.FirstOrDefault(i => i.SaleItemId == ri.SaleItemId);
                    await StockLedger.ChangeStockAsync(
                        _db, ri.ProductId, ri.Quantity, StockMovementTypes.SaleReturn, actor,
                        "SaleReturn", ret.SaleReturnId, ret.ReturnNumber, $"Return for {sale.SaleNumber}",
                        unitCost: saleItem?.UnitCost, costAfter: saleItem?.UnitCost, branchId: retBranchId);
                }

                _db.FinancialTransactions.Add(new FinancialTransaction
                {
                    TransactionDate = ret.ReturnDate,
                    TransactionType = FinancialTransactionTypes.Income,
                    Category = "Sales Returns",
                    Amount = -ret.RefundAmount,
                    PaymentMethod = sale.PaymentMethod,
                    SourceType = SourceSaleReturn,
                    SourceId = ret.SaleReturnId,
                    Reference = ret.ReturnNumber,
                    Description = $"Refund for {sale.SaleNumber}: {ret.Reason}",
                    BranchId = retBranchId,
                    CreatedByUserId = actor.UserId,
                    CreatedBy = actor.Name
                });

                if (string.Equals(sale.PaymentMethod, PaymentMethods.Credit, StringComparison.OrdinalIgnoreCase))
                {
                    var linkedAr = await _db.AccountsReceivable.FirstOrDefaultAsync(ar => ar.SaleId == sale.SaleId);
                    if (linkedAr != null)
                    {
                        linkedAr.TotalAmount = Math.Max(linkedAr.PaidAmount, Math.Round(linkedAr.TotalAmount - ret.RefundAmount, 2));
                        decimal arRem = linkedAr.TotalAmount - linkedAr.PaidAmount;
                        linkedAr.Status = arRem <= 0m
                            ? BalanceStatus.Paid
                            : (linkedAr.PaidAmount > 0m
                                ? BalanceStatus.Partial
                                : (linkedAr.DueDate < DateTime.UtcNow ? BalanceStatus.Overdue : BalanceStatus.Unpaid));
                        linkedAr.Notes = string.IsNullOrWhiteSpace(linkedAr.Notes)
                            ? $"Adjusted by return {ret.ReturnNumber} (-₱{ret.RefundAmount:N2})"
                            : $"{linkedAr.Notes} | Return {ret.ReturnNumber} (-₱{ret.RefundAmount:N2})";
                    }
                }

                AuditTrailService.Record(_db, actor, "Sale Returned", "Sale", sale.SaleId.ToString(),
                    $"{ret.ReturnNumber} for {sale.SaleNumber} • Refund {ret.RefundAmount:N2} • Reason: {ret.Reason}",
                    module: "Sales",
                    transactionReference: ret.ReturnNumber,
                    newValues: AuditTrailService.Snapshot(new { ret.ReturnNumber, ret.RefundAmount, sale.Status }),
                    reason: ret.Reason,
                    branchId: retBranchId);

                await _db.SaveChangesAsync();
                await tx.CommitAsync();
                return ret;
            }
            catch
            {
                await tx.RollbackAsync();
                _db.ChangeTracker.Clear();
                throw;
            }
        }

        // ------------------------------------------------------------------ QUERIES

        public async Task<List<SaleSummaryDto>> ListSalesAsync(
            DateTime? fromUtc, DateTime? toUtc, string? status, string? search, int take, int? branchId = null)
        {
            var q = _db.Sales.AsNoTracking().AsQueryable();

            if (fromUtc.HasValue) q = q.Where(s => s.SaleDate >= fromUtc.Value);
            if (toUtc.HasValue) q = q.Where(s => s.SaleDate < toUtc.Value);
            if (!string.IsNullOrWhiteSpace(status)) q = q.Where(s => s.Status == status);
            if (branchId.HasValue) q = q.Where(s => s.BranchId == branchId.Value);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                q = q.Where(s => s.SaleNumber.Contains(term) ||
                                 (s.CustomerName != null && s.CustomerName.Contains(term)) ||
                                 s.CashierName.Contains(term));
            }

            return await q.OrderByDescending(s => s.SaleDate)
                .Take(Math.Clamp(take, 1, 2000))
                .Select(ToSummary())
                .ToListAsync();
        }

        public async Task<SaleDetailDto?> GetSaleAsync(int saleId)
        {
            var sale = await _db.Sales.AsNoTracking().Include(s => s.Items)
                .FirstOrDefaultAsync(s => s.SaleId == saleId);
            if (sale == null) return null;

            var returns = await _db.SaleReturns.AsNoTracking().Include(r => r.Items)
                .Where(r => r.SaleId == saleId)
                .OrderBy(r => r.ReturnDate)
                .ToListAsync();

            return new SaleDetailDto { Sale = sale, Returns = returns };
        }

        public static System.Linq.Expressions.Expression<Func<Sale, SaleSummaryDto>> ToSummary() =>
            s => new SaleSummaryDto
            {
                SaleId = s.SaleId,
                SaleNumber = s.SaleNumber,
                SaleDate = s.SaleDate,
                CustomerName = s.CustomerName,
                ItemCount = s.Items.Count,
                Total = s.Total,
                RefundedAmount = s.RefundedAmount,
                PaymentMethod = s.PaymentMethod,
                Status = s.Status,
                CashierName = s.CashierName,
                TaxClassification = s.TaxClassification,
                TaxAmount = s.TaxAmount,
                IsTaxInclusive = s.IsTaxInclusive
            };

        private Task<Sale?> LoadSaleByReferenceAsync(string clientReference) =>
            _db.Sales.AsNoTracking().Include(s => s.Items)
                .FirstOrDefaultAsync(s => s.ClientReference == clientReference);
    }
}

