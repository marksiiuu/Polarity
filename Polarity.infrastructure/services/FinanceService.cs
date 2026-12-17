using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.infrastructure.data;

namespace Polarity.infrastructure.services
{
    public class FinanceService
    {
        public const string SourceManualExpense = "ManualExpense";
        public const string SourceManualIncome = "ManualIncome";
        public const string SourcePaymentAp = "PaymentAP";
        public const string SourcePaymentAr = "PaymentAR";
        public const string SourceTaxPayment = "TaxPayment";

        private readonly TenantErpDbContext _db;

        public FinanceService(TenantErpDbContext db)
        {
            _db = db;
        }

        public async Task<FinanceSummaryDto> GetSummaryAsync(DateTime? fromUtc, DateTime? toUtc, int utcOffsetMinutes, int? branchId = null)
        {
            var q = _db.FinancialTransactions.AsNoTracking().AsQueryable();
            if (fromUtc.HasValue) q = q.Where(x => x.TransactionDate >= fromUtc.Value);
            if (toUtc.HasValue) q = q.Where(x => x.TransactionDate < toUtc.Value);
            if (branchId.HasValue) q = q.Where(x => x.BranchId == branchId.Value);

            var txs = await q.ToListAsync();

            var salesQuery = _db.Sales.AsNoTracking()
                .Include(s => s.Items)
                .Where(s => s.Status != SaleStatus.Voided);
            if (fromUtc.HasValue) salesQuery = salesQuery.Where(s => s.SaleDate >= fromUtc.Value);
            if (toUtc.HasValue) salesQuery = salesQuery.Where(s => s.SaleDate < toUtc.Value);
            if (branchId.HasValue) salesQuery = salesQuery.Where(s => s.BranchId == branchId.Value);

            var sales = await salesQuery.ToListAsync();
            decimal netSalesExVat = sales.Sum(s =>
            {
                decimal ratio = s.Total > 0 ? Math.Max(0m, s.Total - s.RefundedAmount) / s.Total : 0m;
                return Math.Round((s.Total - s.TaxAmount) * ratio, 2, MidpointRounding.AwayFromZero);
            });
            decimal cogs = sales.SelectMany(s => s.Items)
                .Sum(i => Math.Round((i.Quantity - i.ReturnedQuantity) * i.UnitCost, 2, MidpointRounding.AwayFromZero));

            decimal otherIncome = txs
                .Where(x => x.TransactionType == FinancialTransactionTypes.Income &&
                            x.SourceType != SalesService.SourceSale &&
                            x.SourceType != SalesService.SourceSaleVoid &&
                            x.SourceType != SalesService.SourceSaleReturn &&
                            x.SourceType != SourcePaymentAr)
                .Sum(x => x.Amount);

            decimal totalRevenue = netSalesExVat + otherIncome;
            decimal cashInflow = txs
                .Where(x => x.TransactionType == FinancialTransactionTypes.Income &&
                            x.PaymentMethod != PaymentMethods.Credit)
                .Sum(x => x.Amount);

            decimal operatingAndPayrollExpenses = txs
                .Where(x => x.TransactionType == FinancialTransactionTypes.Expense &&
                            x.Category != "Inventory Purchases" &&
                            x.SourceType != SourcePaymentAp)
                .Sum(x => x.Amount);

            decimal cashOutflow = txs
                .Where(x => x.TransactionType == FinancialTransactionTypes.Expense &&
                            x.PaymentMethod != PaymentMethods.Credit)
                .Sum(x => x.Amount);

            decimal netProfit = totalRevenue - cogs - operatingAndPayrollExpenses;

            var apQuery = _db.AccountsPayable.AsNoTracking().Where(x => x.Status != BalanceStatus.Paid);
            var arQuery = _db.AccountsReceivable.AsNoTracking().Where(x => x.Status != BalanceStatus.Paid);
            if (branchId.HasValue)
            {
                apQuery = apQuery.Where(x => x.BranchId == branchId.Value);
                arQuery = arQuery.Where(x => x.BranchId == branchId.Value);
            }
            var apOut = await apQuery.SumAsync(x => (decimal?)(x.TotalAmount - x.PaidAmount)) ?? 0;
            var arOut = await arQuery.SumAsync(x => (decimal?)(x.TotalAmount - x.PaidAmount)) ?? 0;

            var offset = TimeSpan.FromMinutes(Math.Clamp(utcOffsetMinutes, -14 * 60, 14 * 60));
            var localNow = DateTime.UtcNow + offset;
            var startLocal = new DateTime(localNow.Year, localNow.Month, 1).AddMonths(-5);
            var startUtc = startLocal - offset;

            var flowQuery = _db.FinancialTransactions.AsNoTracking()
                .Where(x => x.TransactionDate >= startUtc && x.PaymentMethod != PaymentMethods.Credit);
            if (branchId.HasValue) flowQuery = flowQuery.Where(x => x.BranchId == branchId.Value);

            var rawFlow = await flowQuery
                .Select(x => new
                {
                    Local = x.TransactionDate.AddMinutes(offset.TotalMinutes),
                    x.TransactionType,
                    x.Amount
                })
                .GroupBy(x => new { x.Local.Year, x.Local.Month, x.TransactionType })
                .Select(g => new { g.Key.Year, g.Key.Month, g.Key.TransactionType, Total = g.Sum(x => x.Amount) })
                .ToListAsync();

            var monthly = new List<CashFlowPoint>();
            for (int i = 0; i < 6; i++)
            {
                var m = startLocal.AddMonths(i);
                var inc = rawFlow.FirstOrDefault(x => x.Year == m.Year && x.Month == m.Month && x.TransactionType == FinancialTransactionTypes.Income)?.Total ?? 0;
                var exp = rawFlow.FirstOrDefault(x => x.Year == m.Year && x.Month == m.Month && x.TransactionType == FinancialTransactionTypes.Expense)?.Total ?? 0;
                monthly.Add(new CashFlowPoint { Year = m.Year, Month = m.Month, Income = inc, Expense = exp });
            }

            var expenseBreakdown = txs.Where(x => x.TransactionType == FinancialTransactionTypes.Expense)
                .GroupBy(x => x.Category)
                .Select(g => new CategoryTotal { Category = g.Key, Total = g.Sum(x => x.Amount) })
                .OrderByDescending(x => x.Total)
                .ToList();

            var incomeBreakdown = txs.Where(x => x.TransactionType == FinancialTransactionTypes.Income && x.SourceType != SourcePaymentAr)
                .GroupBy(x => x.Category)
                .Select(g => new CategoryTotal { Category = g.Key, Total = g.Sum(x => x.Amount) })
                .OrderByDescending(x => x.Total)
                .ToList();

            return new FinanceSummaryDto
            {
                TotalIncome = totalRevenue,
                TotalExpenses = operatingAndPayrollExpenses,
                TotalRevenue = totalRevenue,
                CostOfGoodsSold = cogs,
                NetProfit = netProfit,
                CashInflow = cashInflow,
                CashOutflow = cashOutflow,
                OutstandingPayables = apOut,
                OutstandingReceivables = arOut,
                MonthlyCashFlow = monthly,
                ExpenseBreakdown = expenseBreakdown,
                IncomeBreakdown = incomeBreakdown
            };
        }

        public async Task<FinancialTransaction> RecordExpenseAsync(RecordExpenseDto req, Actor actor, int utcOffsetMinutes = 480)
        {
            if (string.IsNullOrWhiteSpace(req.Category))
                throw new BusinessRuleException("Expense category is required.");
            if (req.Amount <= 0)
                throw new BusinessRuleException("Expense amount must be greater than zero.");
            if (string.IsNullOrWhiteSpace(req.Description))
                throw new BusinessRuleException("Expense description is required.");

            string category = req.Category.Trim();
            string description = req.Description.Trim();

            if (category.Equals("Tax Payment", StringComparison.OrdinalIgnoreCase) ||
                category.Equals("VAT Payment", StringComparison.OrdinalIgnoreCase))
            {
                bool isVat = category.Equals("VAT Payment", StringComparison.OrdinalIgnoreCase);
                var (periodTag, monthStartLocal, monthStartUtc, monthEndUtc) =
                    ResolveMonthWindow(req.TaxPeriod, req.TransactionDate.ToUniversalTime(), utcOffsetMinutes);

                var statements = await GetFinancialStatementsAsync(monthStartUtc, monthEndUtc, utcOffsetMinutes);
                string monthLabel = monthStartLocal.ToString("MMMM yyyy", CultureInfo.InvariantCulture);

                if (!isVat)
                {
                    if (statements.IncomeTaxPaid > 0 && statements.TaxPayableBalance <= 0)
                        throw BusinessRuleException.Conflict(
                            $"Corporate Income Tax for {monthLabel} is already paid (₱{statements.IncomeTaxPaid:N2} paid).");
                    if (statements.IncomeTaxExpense <= 0)
                        throw new BusinessRuleException(
                            $"No Corporate Income Tax is due for {monthLabel} (Operating Income is ₱{statements.OperatingIncome:N2}).");
                    if (Math.Round(req.Amount, 2) > statements.TaxPayableBalance)
                        throw new BusinessRuleException(
                            $"Amount exceeds remaining Corporate Income Tax due for {monthLabel} (₱{statements.TaxPayableBalance:N2}).");
                }
                else
                {
                    if (statements.VatPaid > 0 && statements.VatPayableBalance <= 0)
                        throw BusinessRuleException.Conflict(
                            $"POS Output VAT for {monthLabel} is already paid (₱{statements.VatPaid:N2} paid).");
                    if (statements.OutputVatCollected <= 0)
                        throw new BusinessRuleException(
                            $"No POS Output VAT is due for {monthLabel}.");
                    if (Math.Round(req.Amount, 2) > statements.VatPayableBalance)
                        throw new BusinessRuleException(
                            $"Amount exceeds remaining POS Output VAT due for {monthLabel} (₱{statements.VatPayableBalance:N2}).");
                }

                string periodMarker = $"[TAX-PERIOD:{periodTag}]";
                if (!description.Contains(periodMarker, StringComparison.OrdinalIgnoreCase))
                    description = $"{description} {periodMarker}";
            }

            // Deterministic non-negative SHA-256 hash of client reference as SourceId for idempotency (never collapse empty strings)
            var refKey = string.IsNullOrWhiteSpace(req.ClientReference)
                ? Guid.NewGuid().ToString("N")
                : req.ClientReference.Trim();
            int sourceId = BitConverter.ToInt32(
                System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(refKey)), 0) & 0x7FFFFFFF;
            var existing = await _db.FinancialTransactions.AsNoTracking()
                .FirstOrDefaultAsync(x => x.SourceType == SourceManualExpense && x.SourceId == sourceId);
            if (existing != null) return existing;

            int? effectiveBranchId = req.IsSharedOverhead
                ? null
                : await ReferenceSyncService.ResolveEffectiveBranchIdAsync(_db, req.BranchId, actor.BranchId);
            if (req.IsSharedOverhead && !description.Contains("[Shared Overhead]", StringComparison.OrdinalIgnoreCase))
                description = $"{description} [Shared Overhead]";

            var cat = await _db.ExpenseCategories.AsNoTracking()
                .FirstOrDefaultAsync(c => c.CategoryName == category);

            var txEntity = new FinancialTransaction
            {
                TransactionDate = req.TransactionDate.ToUniversalTime(),
                TransactionType = FinancialTransactionTypes.Expense,
                Category = category,
                CategoryId = cat?.ExpenseCategoryId,
                Amount = Math.Round(req.Amount, 2),
                PaymentMethod = string.IsNullOrWhiteSpace(req.PaymentMethod) ? PaymentMethods.Cash : req.PaymentMethod.Trim(),
                SourceType = SourceManualExpense,
                SourceId = sourceId,
                Reference = req.Reference?.Trim(),
                Description = description,
                BranchId = effectiveBranchId,
                CreatedByUserId = actor.UserId,
                CreatedBy = actor.Name
            };

            await using var tx = await _db.Database.BeginTransactionAsync();
            _db.FinancialTransactions.Add(txEntity);
            AuditTrailService.Record(_db, actor, "Expense Recorded", "FinancialTransaction", sourceId.ToString(),
                $"{txEntity.Category} • {txEntity.Amount:N2} • {txEntity.Description}",
                module: "Finance", transactionReference: txEntity.Reference ?? sourceId.ToString(), branchId: effectiveBranchId);
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return txEntity;
        }

        public async Task<FinancialTransaction> RecordIncomeAsync(RecordIncomeDto req, Actor actor)
        {
            if (string.IsNullOrWhiteSpace(req.Category))
                throw new BusinessRuleException("Income category is required.");
            if (req.Amount <= 0)
                throw new BusinessRuleException("Income amount must be greater than zero.");
            if (string.IsNullOrWhiteSpace(req.Description))
                throw new BusinessRuleException("Income description is required.");

            string refKey = string.IsNullOrWhiteSpace(req.ClientReference)
                ? Guid.NewGuid().ToString("N")
                : req.ClientReference.Trim();
            int sourceId = BitConverter.ToInt32(
                System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("INC:" + refKey)), 0) & 0x7FFFFFFF;

            var existing = await _db.FinancialTransactions.AsNoTracking()
                .FirstOrDefaultAsync(x => x.SourceType == SourceManualIncome && x.SourceId == sourceId);
            if (existing != null) return existing;

            string category = req.Category.Trim();
            int? effectiveBranchId = await ReferenceSyncService.ResolveEffectiveBranchIdAsync(_db, req.BranchId, actor.BranchId);
            var cat = await _db.ExpenseCategories.AsNoTracking().FirstOrDefaultAsync(c => c.CategoryName == category);

            var txEntity = new FinancialTransaction
            {
                TransactionDate = req.TransactionDate.ToUniversalTime(),
                TransactionType = FinancialTransactionTypes.Income,
                Category = category,
                CategoryId = cat?.ExpenseCategoryId,
                Amount = Math.Round(req.Amount, 2),
                PaymentMethod = string.IsNullOrWhiteSpace(req.PaymentMethod) ? PaymentMethods.Cash : req.PaymentMethod.Trim(),
                SourceType = SourceManualIncome,
                SourceId = sourceId,
                Reference = req.Reference?.Trim(),
                Description = req.Description.Trim(),
                BranchId = effectiveBranchId,
                CreatedByUserId = actor.UserId,
                CreatedBy = actor.Name
            };

            await using var tx = await _db.Database.BeginTransactionAsync();
            _db.FinancialTransactions.Add(txEntity);
            AuditTrailService.Record(_db, actor, "Income Recorded", "FinancialTransaction", sourceId.ToString(),
                $"{txEntity.Category} • {txEntity.Amount:N2} • {txEntity.Description}",
                module: "Finance", transactionReference: txEntity.Reference ?? sourceId.ToString(), branchId: effectiveBranchId);
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return txEntity;
        }

        public async Task<AccountPayable> CreatePayableAsync(CreatePayableDto req, Actor actor)
        {
            if (req.TotalAmount <= 0)
                throw new BusinessRuleException("Amount must be greater than zero.");

            var issueDate = DateTime.UtcNow;
            var dueDate = req.DueDate.ToUniversalTime();
            if (dueDate.Date < issueDate.Date)
                throw new BusinessRuleException("Due date cannot be earlier than today's issue date.");

            int? supplierId = ReferenceSyncService.NormalizePositiveId(req.SupplierId);
            string supplierName = req.SupplierName?.Trim() ?? string.Empty;
            if (supplierId.HasValue)
            {
                var supplier = await _db.Suppliers.AsNoTracking().FirstOrDefaultAsync(s => s.SupplierId == supplierId.Value)
                    ?? throw BusinessRuleException.NotFound($"Supplier #{supplierId.Value} was not found.");
                supplierName = supplier.SupplierName;
            }
            if (string.IsNullOrWhiteSpace(supplierName))
                throw new BusinessRuleException("Supplier name is required.");

            int? effectiveBranchId = await ReferenceSyncService.ResolveEffectiveBranchIdAsync(_db, req.BranchId, actor.BranchId);

            var ap = new AccountPayable
            {
                ReferenceNumber = "TMP-" + Guid.NewGuid().ToString("N")[..18],
                SupplierId = supplierId,
                SupplierName = supplierName,
                BranchId = effectiveBranchId,
                IssueDate = issueDate,
                DueDate = dueDate,
                PaymentTerms = string.IsNullOrWhiteSpace(req.PaymentTerms) ? $"Net {Math.Max(0, (dueDate.Date - issueDate.Date).Days)}" : req.PaymentTerms.Trim(),
                TotalAmount = Math.Round(req.TotalAmount, 2),
                PaidAmount = 0,
                Status = BalanceStatus.Unpaid,
                Notes = req.Notes?.Trim()
            };

            await using var tx = await _db.Database.BeginTransactionAsync();
            _db.AccountsPayable.Add(ap);
            await _db.SaveChangesAsync();
            ap.ReferenceNumber = $"AP-{ap.IssueDate:yyyyMMdd}-{ap.AccountPayableId:D5}";
            AuditTrailService.Record(_db, actor, "Payable Created", "AccountPayable", ap.AccountPayableId.ToString(),
                $"{ap.ReferenceNumber} • {ap.SupplierName} • {ap.TotalAmount:N2}",
                module: "Finance", transactionReference: ap.ReferenceNumber, branchId: ap.BranchId);
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return ap;
        }

        public async Task<AccountReceivable> CreateReceivableAsync(CreateReceivableDto req, Actor actor)
        {
            if (req.TotalAmount <= 0)
                throw new BusinessRuleException("Amount must be greater than zero.");

            var issueDate = DateTime.UtcNow;
            var dueDate = req.DueDate.ToUniversalTime();
            if (dueDate.Date < issueDate.Date)
                throw new BusinessRuleException("Due date cannot be earlier than today's issue date.");

            int? customerId = ReferenceSyncService.NormalizePositiveId(req.CustomerId);
            string customerName = req.CustomerName?.Trim() ?? string.Empty;
            if (customerId.HasValue)
            {
                var customer = await _db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.CustomerId == customerId.Value)
                    ?? throw BusinessRuleException.NotFound($"Customer #{customerId.Value} was not found.");
                customerName = customer.CustomerName;
            }
            if (string.IsNullOrWhiteSpace(customerName))
                throw new BusinessRuleException("Customer name is required.");

            int? effectiveBranchId = await ReferenceSyncService.ResolveEffectiveBranchIdAsync(_db, req.BranchId, actor.BranchId);

            var ar = new AccountReceivable
            {
                ReferenceNumber = "TMP-" + Guid.NewGuid().ToString("N")[..18],
                CustomerId = customerId,
                CustomerName = customerName,
                BranchId = effectiveBranchId,
                IssueDate = issueDate,
                DueDate = dueDate,
                PaymentTerms = string.IsNullOrWhiteSpace(req.PaymentTerms) ? $"Net {Math.Max(0, (dueDate.Date - issueDate.Date).Days)}" : req.PaymentTerms.Trim(),
                TotalAmount = Math.Round(req.TotalAmount, 2),
                PaidAmount = 0,
                Status = BalanceStatus.Unpaid,
                Notes = req.Notes?.Trim()
            };

            await using var tx = await _db.Database.BeginTransactionAsync();
            _db.AccountsReceivable.Add(ar);
            await _db.SaveChangesAsync();
            ar.ReferenceNumber = $"AR-{ar.IssueDate:yyyyMMdd}-{ar.AccountReceivableId:D5}";
            AuditTrailService.Record(_db, actor, "Receivable Created", "AccountReceivable", ar.AccountReceivableId.ToString(),
                $"{ar.ReferenceNumber} • {ar.CustomerName} • {ar.TotalAmount:N2}",
                module: "Finance", transactionReference: ar.ReferenceNumber, branchId: ar.BranchId);
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return ar;
        }

        public async Task<PaymentRecord> RecordPaymentAsync(string targetType, int targetId, RecordPaymentDto req, Actor actor)
        {
            if (req.Amount <= 0)
                throw new BusinessRuleException("Payment amount must be greater than zero.");
            if (!string.IsNullOrWhiteSpace(req.ClientReference))
            {
                var existing = await _db.PaymentRecords.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.ClientReference == req.ClientReference);
                if (existing != null) return existing;
            }

            await using var tx = await _db.Database.BeginTransactionAsync();
            string targetRef;
            string partyName;
            string finType;
            string finCategory;
            string sourceType;
            int? entityBranchId;

            if (targetType == "AP")
            {
                var ap = await _db.AccountsPayable.FindAsync(targetId)
                    ?? throw BusinessRuleException.NotFound("Payable record not found.");
                decimal rem = ap.TotalAmount - ap.PaidAmount;
                if (req.Amount > rem)
                    throw BusinessRuleException.Conflict($"Payment ({req.Amount:N2}) exceeds remaining balance ({rem:N2}).");

                ap.PaidAmount += Math.Round(req.Amount, 2);
                ap.Status = ap.PaidAmount >= ap.TotalAmount ? BalanceStatus.Paid : BalanceStatus.Partial;
                targetRef = ap.ReferenceNumber;
                partyName = ap.SupplierName;
                finType = FinancialTransactionTypes.Expense;
                finCategory = "Accounts Payable Settlement";
                sourceType = SourcePaymentAp;
                entityBranchId = ap.BranchId;
            }
            else if (targetType == "AR")
            {
                var ar = await _db.AccountsReceivable.FindAsync(targetId)
                    ?? throw BusinessRuleException.NotFound("Receivable record not found.");
                decimal rem = ar.TotalAmount - ar.PaidAmount;
                if (req.Amount > rem)
                    throw BusinessRuleException.Conflict($"Payment ({req.Amount:N2}) exceeds remaining balance ({rem:N2}).");

                ar.PaidAmount += Math.Round(req.Amount, 2);
                ar.Status = ar.PaidAmount >= ar.TotalAmount ? BalanceStatus.Paid : BalanceStatus.Partial;
                targetRef = ar.ReferenceNumber;
                partyName = ar.CustomerName;
                finType = FinancialTransactionTypes.Income;
                finCategory = "Accounts Receivable Collection";
                sourceType = SourcePaymentAr;
                entityBranchId = ar.BranchId;
            }
            else
            {
                throw new BusinessRuleException("Target type must be AP or AR.");
            }

            var payment = new PaymentRecord
            {
                PaymentNumber = "TMP-" + Guid.NewGuid().ToString("N")[..18],
                ClientReference = string.IsNullOrWhiteSpace(req.ClientReference) ? null : req.ClientReference,
                PaymentDate = DateTime.UtcNow,
                TargetType = targetType,
                TargetId = targetId,
                TargetReference = targetRef,
                Amount = Math.Round(req.Amount, 2),
                PaymentMethod = req.PaymentMethod,
                Reference = req.Reference?.Trim(),
                Notes = req.Notes?.Trim(),
                RecordedByUserId = actor.UserId,
                RecordedBy = actor.Name
            };

            _db.PaymentRecords.Add(payment);
            await _db.SaveChangesAsync();
            payment.PaymentNumber = $"PAY-{payment.PaymentDate:yyyyMMdd}-{payment.PaymentRecordId:D5}";

            int? paymentBranchId = await ReferenceSyncService.ResolveEffectiveBranchIdAsync(_db, entityBranchId, actor.BranchId);
            _db.FinancialTransactions.Add(new FinancialTransaction
            {
                TransactionDate = payment.PaymentDate,
                TransactionType = finType,
                Category = finCategory,
                Amount = payment.Amount,
                PaymentMethod = payment.PaymentMethod,
                SourceType = sourceType,
                SourceId = payment.PaymentRecordId,
                Reference = payment.PaymentNumber,
                Description = $"{targetType} payment for {targetRef} ({partyName})",
                BranchId = paymentBranchId,
                CreatedByUserId = actor.UserId,
                CreatedBy = actor.Name
            });

            AuditTrailService.Record(_db, actor, $"{targetType} Payment Recorded", "PaymentRecord", payment.PaymentRecordId.ToString(),
                $"{payment.PaymentNumber} • {targetRef} • {payment.Amount:N2}",
                module: "Finance", transactionReference: targetRef, branchId: paymentBranchId);

            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return payment;
        }

        public async Task<TaxConfiguration> GetEffectiveTaxConfigurationAsync(DateTime? asOfUtc = null)
        {
            DateTime target = asOfUtc ?? DateTime.UtcNow;
            var effective = await _db.TaxConfigurations.AsNoTracking()
                .Where(c => c.EffectiveFrom <= target)
                .OrderByDescending(c => c.EffectiveFrom)
                .ThenByDescending(c => c.TaxConfigurationId)
                .FirstOrDefaultAsync();

            if (effective != null) return effective;

            var active = await _db.TaxConfigurations.AsNoTracking()
                .OrderByDescending(c => c.IsActive)
                .ThenByDescending(c => c.TaxConfigurationId)
                .FirstOrDefaultAsync();
            if (active != null) return active;

            var legacy = await _db.CompensationSettings.AsNoTracking().FirstOrDefaultAsync();
            return new TaxConfiguration
            {
                VatRegistrationStatus = VatRegistrationStatuses.VatRegistered,
                VatRatePercent = 12m,
                CorporateTaxRatePercent = legacy?.CorporateTaxRatePercent ?? 20m,
                DefaultIsTaxInclusive = true,
                DefaultTaxClassification = TaxClassifications.Vatable,
                EffectiveFrom = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc),
                IsActive = true,
                UpdatedBy = "System Default",
                Notes = "Default Philippine 12% VAT & Corporate Tax configuration"
            };
        }

        public async Task<(TaxConfiguration Active, List<TaxConfiguration> History)> GetTaxConfigurationsAsync()
        {
            var history = await _db.TaxConfigurations.AsNoTracking()
                .OrderByDescending(c => c.EffectiveFrom)
                .ThenByDescending(c => c.TaxConfigurationId)
                .ToListAsync();

            if (history.Count == 0)
            {
                var legacy = await _db.CompensationSettings.AsNoTracking().FirstOrDefaultAsync();
                var seeded = new TaxConfiguration
                {
                    VatRegistrationStatus = VatRegistrationStatuses.VatRegistered,
                    VatRatePercent = 12m,
                    CorporateTaxRatePercent = legacy?.CorporateTaxRatePercent ?? 20m,
                    DefaultIsTaxInclusive = true,
                    DefaultTaxClassification = TaxClassifications.Vatable,
                    EffectiveFrom = DateTime.UtcNow,
                    IsActive = true,
                    UpdatedBy = "System",
                    CreatedAt = DateTime.UtcNow,
                    Notes = "Initial tenant tax configuration"
                };
                _db.TaxConfigurations.Add(seeded);
                await _db.SaveChangesAsync();
                history.Add(seeded);
            }

            var active = history.FirstOrDefault(c => c.IsActive) ?? history[0];
            return (active, history);
        }

        public async Task<TaxConfiguration> UpdateTaxConfigurationAsync(UpdateTaxConfigurationRequest req, Actor actor)
        {
            if (string.IsNullOrWhiteSpace(req.VatRegistrationStatus) ||
                !VatRegistrationStatuses.All.Contains(req.VatRegistrationStatus.Trim()))
                throw new BusinessRuleException($"VAT registration status must be: {string.Join(", ", VatRegistrationStatuses.All)}.");

            if (string.IsNullOrWhiteSpace(req.DefaultTaxClassification) ||
                !TaxClassifications.All.Contains(req.DefaultTaxClassification.Trim()))
                throw new BusinessRuleException($"Default tax classification must be: {string.Join(", ", TaxClassifications.All)}.");

            if (req.VatRatePercent < 0m || req.VatRatePercent > 100m)
                throw new BusinessRuleException("VAT rate must be between 0% and 100%.");
            if (req.CorporateTaxRatePercent < 0m || req.CorporateTaxRatePercent > 100m)
                throw new BusinessRuleException("Corporate tax rate must be between 0% and 100%.");

            decimal vatRate = Math.Round(req.VatRatePercent, 2, MidpointRounding.AwayFromZero);
            decimal corpRate = Math.Round(req.CorporateTaxRatePercent, 2, MidpointRounding.AwayFromZero);

            await using var tx = await _db.Database.BeginTransactionAsync();
            var existing = await _db.TaxConfigurations.Where(c => c.IsActive).ToListAsync();
            foreach (var c in existing) c.IsActive = false;

            var created = new TaxConfiguration
            {
                VatRegistrationStatus = req.VatRegistrationStatus.Trim(),
                VatRatePercent = createdRate(req.VatRegistrationStatus.Trim(), vatRate),
                CorporateTaxRatePercent = corpRate,
                DefaultIsTaxInclusive = req.DefaultIsTaxInclusive,
                DefaultTaxClassification = req.DefaultTaxClassification.Trim(),
                TinNumber = string.IsNullOrWhiteSpace(req.TinNumber) ? null : req.TinNumber.Trim(),
                EffectiveFrom = req.EffectiveFrom == default ? DateTime.UtcNow : req.EffectiveFrom.ToUniversalTime(),
                IsActive = true,
                UpdatedBy = actor.Name,
                CreatedAt = DateTime.UtcNow,
                Notes = req.Notes?.Trim()
            };
            _db.TaxConfigurations.Add(created);

            // Sync CorporateTaxRatePercent with CompensationSetting for payroll/legacy continuity
            var comp = await _db.CompensationSettings.FirstOrDefaultAsync();
            if (comp == null)
                _db.CompensationSettings.Add(new CompensationSetting { CorporateTaxRatePercent = corpRate, UpdatedAt = DateTime.UtcNow });
            else
            {
                comp.CorporateTaxRatePercent = corpRate;
                comp.UpdatedAt = DateTime.UtcNow;
            }

            StockLedger.Audit(_db, actor, "Tax Configuration Updated", "TaxConfiguration", "Effective",
                $"{created.VatRegistrationStatus} • VAT {created.VatRatePercent:0.##}% • Corp {created.CorporateTaxRatePercent:0.##}% • Effective {created.EffectiveFrom:yyyy-MM-dd}");
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return created;

            static decimal createdRate(string regStatus, decimal rate) =>
                regStatus == VatRegistrationStatuses.NonVat ? 0m : rate;
        }

        public async Task<TaxSettingsDto> GetTaxSettingsAsync()
        {
            var cfg = await GetEffectiveTaxConfigurationAsync();
            return new TaxSettingsDto { CorporateTaxRatePercent = cfg.CorporateTaxRatePercent };
        }

        public async Task<TaxSettingsDto> UpdateTaxSettingsAsync(decimal corporateTaxRatePercent, Actor actor)
        {
            var current = await GetEffectiveTaxConfigurationAsync();
            var updated = await UpdateTaxConfigurationAsync(new UpdateTaxConfigurationRequest
            {
                VatRegistrationStatus = current.VatRegistrationStatus,
                VatRatePercent = current.VatRatePercent,
                CorporateTaxRatePercent = corporateTaxRatePercent,
                DefaultIsTaxInclusive = current.DefaultIsTaxInclusive,
                DefaultTaxClassification = current.DefaultTaxClassification,
                TinNumber = current.TinNumber,
                EffectiveFrom = DateTime.UtcNow,
                Notes = "Updated corporate tax rate"
            }, actor);
            return new TaxSettingsDto { CorporateTaxRatePercent = updated.CorporateTaxRatePercent };
        }

        public async Task<TaxAdjustment> RecordTaxAdjustmentAsync(CreateTaxAdjustmentDto req, Actor actor, int utcOffsetMinutes = 480)
        {
            if (string.IsNullOrWhiteSpace(req.TaxPeriod))
                throw new BusinessRuleException("Tax period is required.");
            if (string.IsNullOrWhiteSpace(req.AdjustmentType))
                throw new BusinessRuleException("Adjustment type is required.");
            if (string.IsNullOrWhiteSpace(req.Reason))
                throw new BusinessRuleException("Adjustment reason is required.");
            if (req.SignedAmount == 0)
                throw new BusinessRuleException("Adjustment amount cannot be zero.");

            var adj = new TaxAdjustment
            {
                AdjustmentNumber = "TMP-" + Guid.NewGuid().ToString("N")[..18],
                AdjustmentDate = req.AdjustmentDate == default ? DateTime.UtcNow : req.AdjustmentDate.ToUniversalTime(),
                TaxPeriod = req.TaxPeriod.Trim(),
                AdjustmentType = req.AdjustmentType.Trim(),
                SignedAmount = Math.Round(req.SignedAmount, 2, MidpointRounding.AwayFromZero),
                Reason = req.Reason.Trim(),
                Reference = req.Reference?.Trim(),
                RecordedByUserId = actor.UserId,
                RecordedBy = actor.Name,
                CreatedAt = DateTime.UtcNow
            };

            await using var tx = await _db.Database.BeginTransactionAsync();
            _db.TaxAdjustments.Add(adj);
            await _db.SaveChangesAsync();
            adj.AdjustmentNumber = $"TADJ-{adj.AdjustmentDate:yyyyMMdd}-{adj.TaxAdjustmentId:D5}";

            StockLedger.Audit(_db, actor, "Tax Adjustment Recorded", "TaxAdjustment", adj.TaxAdjustmentId.ToString(),
                $"{adj.AdjustmentNumber} • {adj.TaxPeriod} • {adj.AdjustmentType} • {adj.SignedAmount:N2}");
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return adj;
        }

        public async Task<TaxPayment> RecordTaxPaymentAsync(CreateTaxPaymentDto req, Actor actor, int utcOffsetMinutes = 480)
        {
            if (string.IsNullOrWhiteSpace(req.TaxType))
                throw new BusinessRuleException("Tax type is required.");
            if (string.IsNullOrWhiteSpace(req.TaxPeriod))
                throw new BusinessRuleException("Tax period is required.");
            if (req.AmountPaid <= 0)
                throw new BusinessRuleException("Amount paid must be greater than zero.");
            if (!PaymentMethods.All.Contains(req.PaymentMethod))
                throw new BusinessRuleException($"Payment method must be one of: {string.Join(", ", PaymentMethods.All)}.");

            if (!string.IsNullOrWhiteSpace(req.ClientReference))
            {
                var dup = await _db.TaxPayments.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.ClientReference == req.ClientReference.Trim());
                if (dup != null) return dup;
            }

            string taxType = req.TaxType.Trim();
            bool isVat = taxType.Contains("VAT", StringComparison.OrdinalIgnoreCase);
            bool isCorporate = taxType.Contains("Corporate", StringComparison.OrdinalIgnoreCase) ||
                               taxType.Equals("Tax Payment", StringComparison.OrdinalIgnoreCase);
            if (!isVat && !isCorporate)
                throw new BusinessRuleException("Tax type must be Net VAT Payable / Output VAT or Corporate Income Tax.");

            string normalizedType = isVat ? "Net VAT Payable" : "Corporate Income Tax";
            var offset = TimeSpan.FromMinutes(Math.Clamp(utcOffsetMinutes, -14 * 60, 14 * 60));
            if (!TryParsePeriodRange(req.TaxPeriod.Trim(), offset, out var periodStartUtc, out var periodEndUtc, out var periodLabel))
                throw new BusinessRuleException("Invalid tax period format. Use YYYY-MM, YYYY-Qn, YYYY, or YYYY-MM-DD..YYYY-MM-DD.");

            var summary = (await ComputeVatAndStatementsCoreAsync(periodStartUtc, periodEndUtc, "Custom", req.TaxPeriod.Trim(), periodLabel, utcOffsetMinutes)).Summary;
            decimal remaining = isVat ? summary.RemainingVatPayable : summary.RemainingCorporateTaxPayable;
            decimal paidSoFar = isVat ? summary.VatPaid : summary.CorporateTaxPaid;

            if (paidSoFar > 0 && remaining <= 0)
                throw BusinessRuleException.Conflict($"{normalizedType} for {periodLabel} is already paid in full (₱{paidSoFar:N2} paid).");
            if (remaining <= 0)
                throw new BusinessRuleException($"No {normalizedType} balance is due for {periodLabel}.");

            decimal amountToPay = Math.Round(req.AmountPaid, 2, MidpointRounding.AwayFromZero);
            if (amountToPay > remaining)
                throw new BusinessRuleException($"Payment amount (₱{amountToPay:N2}) exceeds remaining unpaid {normalizedType} balance (₱{remaining:N2}).");

            var payDateUtc = req.PaymentDate == default ? DateTime.UtcNow : req.PaymentDate.ToUniversalTime();
            var entity = new TaxPayment
            {
                PaymentNumber = "TMP-" + Guid.NewGuid().ToString("N")[..18],
                ClientReference = string.IsNullOrWhiteSpace(req.ClientReference) ? null : req.ClientReference.Trim(),
                TaxType = normalizedType,
                TaxPeriod = req.TaxPeriod.Trim(),
                AmountPayable = remaining,
                AmountPaid = amountToPay,
                PaymentDate = payDateUtc,
                PaymentMethod = req.PaymentMethod,
                BirReferenceNumber = req.BirReferenceNumber?.Trim(),
                SupportingDocument = req.SupportingDocument?.Trim(),
                Notes = req.Notes?.Trim(),
                RecordedByUserId = actor.UserId,
                RecordedBy = actor.Name,
                CreatedAt = DateTime.UtcNow
            };

            await using var tx = await _db.Database.BeginTransactionAsync();
            _db.TaxPayments.Add(entity);
            await _db.SaveChangesAsync();
            entity.PaymentNumber = $"TPAY-{entity.PaymentDate:yyyyMMdd}-{entity.TaxPaymentId:D5}";

            _db.FinancialTransactions.Add(new FinancialTransaction
            {
                TransactionDate = entity.PaymentDate,
                TransactionType = FinancialTransactionTypes.Expense,
                Category = isVat ? "VAT Payment" : "Tax Payment",
                Amount = entity.AmountPaid,
                PaymentMethod = entity.PaymentMethod,
                SourceType = SourceTaxPayment,
                SourceId = entity.TaxPaymentId,
                Reference = string.IsNullOrWhiteSpace(entity.BirReferenceNumber) ? entity.PaymentNumber : entity.BirReferenceNumber,
                Description = $"{normalizedType} remittance for {periodLabel} ({entity.PaymentNumber}) [TAX-PERIOD:{entity.TaxPeriod}]",
                CreatedByUserId = actor.UserId,
                CreatedBy = actor.Name
            });

            StockLedger.Audit(_db, actor, "Tax Payment Recorded", "TaxPayment", entity.TaxPaymentId.ToString(),
                $"{entity.PaymentNumber} • {normalizedType} • {entity.TaxPeriod} • Paid {entity.AmountPaid:N2}");
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return entity;
        }

        public async Task<TaxWorkspaceDto> GetTaxWorkspaceAsync(
            DateTime fromUtc, DateTime toUtc, string? periodMode, string? periodKey, string? periodLabel, int utcOffsetMinutes = 480, int? branchId = null)
        {
            var (_, history) = await GetTaxConfigurationsAsync();
            var core = await ComputeVatAndStatementsCoreAsync(fromUtc, toUtc, periodMode ?? "Custom", periodKey, periodLabel, utcOffsetMinutes, branchId);

            var offset = TimeSpan.FromMinutes(Math.Clamp(utcOffsetMinutes, -14 * 60, 14 * 60));
            var adjustments = (await _db.TaxAdjustments.AsNoTracking().OrderByDescending(a => a.AdjustmentDate).ToListAsync())
                .Where(a => IsPeriodIncluded(a.TaxPeriod, a.AdjustmentDate, core.Summary.PeriodKey, fromUtc, toUtc, offset))
                .ToList();

            var payments = await _db.TaxPayments.AsNoTracking()
                .OrderByDescending(p => p.PaymentDate)
                .ThenByDescending(p => p.TaxPaymentId)
                .ToListAsync();

            var activeCfg = history.FirstOrDefault(c => c.IsActive) ?? history[0];
            return new TaxWorkspaceDto
            {
                Summary = core.Summary,
                Transactions = core.Transactions,
                Adjustments = adjustments,
                Payments = payments,
                ActiveConfiguration = activeCfg,
                ConfigurationHistory = history
            };
        }

        public async Task<FinancialStatementsDto> GetFinancialStatementsAsync(DateTime fromUtc, DateTime toUtc, int utcOffsetMinutes = 480, int? branchId = null)
        {
            var core = await ComputeVatAndStatementsCoreAsync(fromUtc, toUtc, "Custom", null, null, utcOffsetMinutes, branchId);
            return core.Statements;
        }

        private async Task<(FinancialStatementsDto Statements, TaxSummaryDto Summary, List<TaxTransactionItemDto> Transactions)>
            ComputeVatAndStatementsCoreAsync(
                DateTime fromUtc, DateTime toUtc, string periodMode, string? periodKey, string? periodLabel, int utcOffsetMinutes, int? branchId = null)
        {
            var offset = TimeSpan.FromMinutes(Math.Clamp(utcOffsetMinutes, -14 * 60, 14 * 60));
            var fromLocal = fromUtc + offset;
            var toLocalInclusive = toUtc.AddTicks(-1) + offset;
            bool isSingleMonth = fromLocal.Year == toLocalInclusive.Year && fromLocal.Month == toLocalInclusive.Month;

            string resolvedKey = !string.IsNullOrWhiteSpace(periodKey)
                ? periodKey.Trim()
                : isSingleMonth
                    ? $"{fromLocal:yyyy-MM}"
                    : $"{fromLocal:yyyy-MM-dd}..{toLocalInclusive:yyyy-MM-dd}";

            string resolvedLabel = !string.IsNullOrWhiteSpace(periodLabel)
                ? periodLabel.Trim()
                : isSingleMonth
                    ? fromLocal.ToString("MMMM yyyy", CultureInfo.InvariantCulture)
                    : $"{fromLocal:yyyy-MM-dd} to {toLocalInclusive:yyyy-MM-dd}";

            // Use configuration effective at end of queried window (preserving historical rate periods)
            var effectiveCfg = await GetEffectiveTaxConfigurationAsync(toUtc.AddTicks(-1));
            decimal taxRate = effectiveCfg.CorporateTaxRatePercent;

            var salesQ = _db.Sales.AsNoTracking()
                .Include(s => s.Items)
                .Where(s => s.SaleDate >= fromUtc && s.SaleDate < toUtc);
            if (branchId.HasValue) salesQ = salesQ.Where(s => s.BranchId == branchId.Value);
            var salesInPeriod = await salesQ.ToListAsync();

            var receiptsQ = _db.GoodsReceipts.AsNoTracking()
                .Where(r => r.ReceivedDate >= fromUtc && r.ReceivedDate < toUtc);
            if (branchId.HasValue) receiptsQ = receiptsQ.Where(r => r.BranchId == branchId.Value);
            var receiptsInPeriod = await receiptsQ
                .OrderByDescending(r => r.ReceivedDate)
                .ToListAsync();

            var supplierVatMap = await _db.Suppliers.AsNoTracking()
                .ToDictionaryAsync(s => s.SupplierId, s => s.IsVatRegistered);

            decimal grossSalesExVat = salesInPeriod.Sum(s => s.Total - s.TaxAmount);
            decimal voidsAndReturnsExVat = salesInPeriod.Where(s => s.Status == SaleStatus.Voided).Sum(s => s.Total - s.TaxAmount)
                + salesInPeriod.Where(s => s.Status != SaleStatus.Voided && s.RefundedAmount > 0).Sum(s =>
                    s.Total > 0 ? Math.Round(s.RefundedAmount * ((s.Total - s.TaxAmount) / s.Total), 2, MidpointRounding.AwayFromZero) : s.RefundedAmount);

            decimal vatableSales = 0m, outputVat = 0m, vatExemptSales = 0m, zeroRatedSales = 0m;
            var taxTxs = new List<TaxTransactionItemDto>();

            foreach (var s in salesInPeriod.OrderByDescending(x => x.SaleDate))
            {
                string cls = string.IsNullOrWhiteSpace(s.TaxClassification) ? TaxClassifications.Vatable : s.TaxClassification;
                decimal factor = s.Status == SaleStatus.Voided
                    ? 0m
                    : (s.Total > 0 ? Math.Max(0m, 1m - s.RefundedAmount / s.Total) : 0m);
                decimal netExVat = Math.Round((s.Total - s.TaxAmount) * factor, 2, MidpointRounding.AwayFromZero);
                decimal vatAmt = Math.Round(s.TaxAmount * factor, 2, MidpointRounding.AwayFromZero);
                decimal grossNet = Math.Round(s.Total * factor, 2, MidpointRounding.AwayFromZero);

                if (cls == TaxClassifications.VatExempt)
                    vatExemptSales += grossNet;
                else if (cls == TaxClassifications.ZeroRated)
                    zeroRatedSales += grossNet;
                else
                {
                    vatableSales += netExVat;
                    outputVat += vatAmt;
                }

                taxTxs.Add(new TaxTransactionItemDto
                {
                    Date = s.SaleDate,
                    SourceModule = "POS / Sales",
                    DocumentNumber = s.SaleNumber,
                    PartyName = string.IsNullOrWhiteSpace(s.CustomerName) ? "Walk-in Customer" : s.CustomerName,
                    PartyVatStatus = "Customer",
                    TaxClassification = cls,
                    PricingMode = s.IsTaxInclusive ? "Inclusive" : "Exclusive",
                    EffectiveRatePercent = s.TaxRate,
                    NetAmount = s.Total - s.TaxAmount,
                    VatAmount = s.TaxAmount,
                    GrossAmount = s.Total,
                    Status = s.Status
                });
            }

            decimal vatablePurchases = 0m, eligibleInputVat = 0m, nonCreditablePurchases = 0m;
            foreach (var r in receiptsInPeriod)
            {
                bool supVatReg = supplierVatMap.TryGetValue(r.SupplierId, out var isReg) && isReg;
                string cls = string.IsNullOrWhiteSpace(r.TaxClassification) ? TaxClassifications.Vatable : r.TaxClassification;
                decimal netExVat = r.TotalCost - r.InputVatAmount;

                if (cls == TaxClassifications.Vatable && supVatReg && r.InputVatAmount > 0)
                {
                    vatablePurchases += netExVat;
                    eligibleInputVat += r.InputVatAmount;
                }
                else
                {
                    nonCreditablePurchases += r.TotalCost;
                }

                taxTxs.Add(new TaxTransactionItemDto
                {
                    Date = r.ReceivedDate,
                    SourceModule = "Procurement",
                    DocumentNumber = r.ReceiptNumber,
                    PartyName = r.SupplierName,
                    PartyVatStatus = supVatReg ? "VAT-Registered" : "Non-VAT",
                    TaxClassification = cls,
                    PricingMode = r.IsTaxInclusive ? "Inclusive" : "Exclusive",
                    EffectiveRatePercent = r.VatRate,
                    NetAmount = netExVat,
                    VatAmount = -r.InputVatAmount,
                    GrossAmount = r.TotalCost,
                    Status = supVatReg && r.InputVatAmount > 0 ? "Input VAT Eligible" : "No Input VAT"
                });
            }

            var adjustments = (await _db.TaxAdjustments.AsNoTracking().ToListAsync())
                .Where(a => IsPeriodIncluded(a.TaxPeriod, a.AdjustmentDate, resolvedKey, fromUtc, toUtc, offset))
                .ToList();
            decimal totalAdjustments = adjustments.Sum(a => a.SignedAmount);

            foreach (var a in adjustments)
            {
                taxTxs.Add(new TaxTransactionItemDto
                {
                    Date = a.AdjustmentDate,
                    SourceModule = "Tax Adjustment",
                    DocumentNumber = a.AdjustmentNumber,
                    PartyName = a.Reason,
                    PartyVatStatus = a.TaxPeriod,
                    TaxClassification = a.AdjustmentType,
                    PricingMode = "Adjustment",
                    EffectiveRatePercent = 0m,
                    NetAmount = 0m,
                    VatAmount = a.SignedAmount,
                    GrossAmount = a.SignedAmount,
                    Status = "Recorded"
                });
            }

            decimal cogs = salesInPeriod.Where(s => s.Status != SaleStatus.Voided)
                .SelectMany(s => s.Items)
                .Sum(i => (i.Quantity - i.ReturnedQuantity) * i.UnitCost);

            var txPeriodQ = _db.FinancialTransactions.AsNoTracking()
                .Where(t => t.TransactionDate >= fromUtc && t.TransactionDate < toUtc);
            if (branchId.HasValue) txPeriodQ = txPeriodQ.Where(t => t.BranchId == branchId.Value);
            var txsInPeriod = await txPeriodQ.ToListAsync();

            decimal otherIncome = txsInPeriod
                .Where(t => t.TransactionType == FinancialTransactionTypes.Income &&
                            t.SourceType != SalesService.SourceSale &&
                            t.SourceType != SalesService.SourceSaleVoid &&
                            t.SourceType != SalesService.SourceSaleReturn &&
                            t.SourceType != SourcePaymentAr)
                .Sum(t => t.Amount);

            decimal payrollExpenses = txsInPeriod
                .Where(t => t.TransactionType == FinancialTransactionTypes.Expense && t.Category == "Payroll & Salaries")
                .Sum(t => t.Amount);

            // Payment tracking: new TaxPayments table + legacy pre-migration ManualExpense tax rows
            var recordedTaxPayments = (await _db.TaxPayments.AsNoTracking().ToListAsync())
                .Where(p => IsPeriodIncluded(p.TaxPeriod, p.PaymentDate, resolvedKey, fromUtc, toUtc, offset))
                .ToList();

            var legacyTaxTxs = await _db.FinancialTransactions.AsNoTracking()
                .Where(t => t.TransactionType == FinancialTransactionTypes.Expense &&
                            t.SourceType != SourceTaxPayment &&
                            (t.Category == "Tax Payment" || t.Category == "VAT Payment"))
                .ToListAsync();

            decimal taxPaid = recordedTaxPayments
                .Where(p => !p.TaxType.Contains("VAT", StringComparison.OrdinalIgnoreCase))
                .Sum(p => p.AmountPaid)
                + legacyTaxTxs
                .Where(t => t.Category == "Tax Payment" && MatchesTaxPeriod(t, fromUtc, toUtc, offset, isSingleMonth ? resolvedKey : null))
                .Sum(t => t.Amount);

            decimal vatPaid = recordedTaxPayments
                .Where(p => p.TaxType.Contains("VAT", StringComparison.OrdinalIgnoreCase))
                .Sum(p => p.AmountPaid)
                + legacyTaxTxs
                .Where(t => t.Category == "VAT Payment" && MatchesTaxPeriod(t, fromUtc, toUtc, offset, isSingleMonth ? resolvedKey : null))
                .Sum(t => t.Amount);

            decimal cashTaxPaidInPeriod = txsInPeriod
                .Where(t => t.TransactionType == FinancialTransactionTypes.Expense &&
                            (t.Category == "Tax Payment" || t.Category == "VAT Payment"))
                .Sum(t => t.Amount);

            decimal apPayments = txsInPeriod
                .Where(t => t.TransactionType == FinancialTransactionTypes.Expense && t.SourceType == SourcePaymentAp)
                .Sum(t => t.Amount);

            decimal operatingExpenses = txsInPeriod
                .Where(t => t.TransactionType == FinancialTransactionTypes.Expense &&
                            t.SourceType != SourcePaymentAp &&
                            t.Category != "Payroll & Salaries" &&
                            t.Category != "Inventory Purchases" &&
                            t.Category != "Tax Payment" &&
                            t.Category != "VAT Payment")
                .Sum(t => t.Amount);

            decimal netSales = grossSalesExVat - voidsAndReturnsExVat;
            decimal totalRev = netSales + otherIncome;
            decimal grossProfit = totalRev - cogs;
            decimal operatingIncome = grossProfit - operatingExpenses - payrollExpenses;
            decimal taxExpense = operatingIncome > 0
                ? Math.Round(operatingIncome * taxRate / 100m, 2, MidpointRounding.AwayFromZero)
                : 0m;

            var allCashIncomeQ = _db.FinancialTransactions.AsNoTracking()
                .Where(t => t.TransactionDate < toUtc && t.TransactionType == FinancialTransactionTypes.Income && t.PaymentMethod != PaymentMethods.Credit);
            if (branchId.HasValue) allCashIncomeQ = allCashIncomeQ.Where(t => t.BranchId == branchId.Value);
            decimal allCashIncome = await allCashIncomeQ.SumAsync(t => (decimal?)t.Amount) ?? 0;

            var allExpenseQ = _db.FinancialTransactions.AsNoTracking()
                .Where(t => t.TransactionDate < toUtc && t.TransactionType == FinancialTransactionTypes.Expense && t.PaymentMethod != PaymentMethods.Credit);
            if (branchId.HasValue) allExpenseQ = allExpenseQ.Where(t => t.BranchId == branchId.Value);
            decimal allExpense = await allExpenseQ.SumAsync(t => (decimal?)t.Amount) ?? 0;

            decimal invValue = branchId.HasValue
                ? await (
                    from bi in _db.BranchInventories.AsNoTracking()
                    join p in _db.Products.AsNoTracking() on bi.ProductId equals p.ProductId
                    where bi.BranchId == branchId.Value
                    select bi.QuantityOnHand * (bi.AverageCost > 0 ? bi.AverageCost : (p.AverageCost > 0 ? p.AverageCost : p.CostPrice))
                ).SumAsync(x => (decimal?)x) ?? 0
                : await (
                    from i in _db.Inventories.AsNoTracking()
                    join p in _db.Products.AsNoTracking() on i.ProductId equals p.ProductId
                    select i.QuantityOnHand * (p.AverageCost > 0 ? p.AverageCost : p.CostPrice)
                ).SumAsync(x => (decimal?)x) ?? 0;

            var arQ = _db.AccountsReceivable.AsNoTracking().Where(a => a.Status != BalanceStatus.Paid);
            if (branchId.HasValue) arQ = arQ.Where(a => a.BranchId == branchId.Value);
            decimal arBal = await arQ.SumAsync(a => (decimal?)(a.TotalAmount - a.PaidAmount)) ?? 0;

            var apQ = _db.AccountsPayable.AsNoTracking().Where(a => a.Status != BalanceStatus.Paid);
            if (branchId.HasValue) apQ = apQ.Where(a => a.BranchId == branchId.Value);
            decimal apBal = await apQ.SumAsync(a => (decimal?)(a.TotalAmount - a.PaidAmount)) ?? 0;

            decimal cashIn = txsInPeriod
                .Where(t => t.TransactionType == FinancialTransactionTypes.Income && t.PaymentMethod != PaymentMethods.Credit)
                .Sum(t => t.Amount);
            decimal cashInv = txsInPeriod
                .Where(t => t.TransactionType == FinancialTransactionTypes.Expense &&
                            t.Category == "Inventory Purchases" &&
                            t.PaymentMethod != PaymentMethods.Credit)
                .Sum(t => t.Amount);

            var statements = new FinancialStatementsDto
            {
                PeriodStart = fromUtc,
                PeriodEnd = toUtc,
                PeriodLabel = resolvedLabel,
                TaxRatePercent = taxRate,
                GrossSalesRevenue = grossSalesExVat,
                SalesReturnsAndVoids = voidsAndReturnsExVat,
                OtherIncome = otherIncome,
                CostOfGoodsSold = cogs,
                OperatingExpenses = operatingExpenses,
                PayrollExpenses = payrollExpenses,
                IncomeTaxExpense = taxExpense,
                OutputVatCollected = outputVat,
                EligibleInputVat = eligibleInputVat,
                TaxAdjustments = totalAdjustments,
                VatPaid = vatPaid,
                IncomeTaxPaid = taxPaid,
                CashAndBankBalance = allCashIncome - allExpense,
                InventoryAssetValue = invValue,
                AccountsReceivableBalance = arBal,
                AccountsPayableBalance = apBal,
                TaxPayableBalance = Math.Max(0m, taxExpense - taxPaid),
                CashFromSalesAndAr = cashIn,
                CashPaidForExpensesAndAp = operatingExpenses + apPayments,
                CashPaidForPayroll = payrollExpenses,
                CashPaidForInventoryPurchases = cashInv,
                CashPaidForTaxes = cashTaxPaidInPeriod
            };

            var summary = new TaxSummaryDto
            {
                PeriodStart = fromUtc,
                PeriodEnd = toUtc,
                PeriodMode = periodMode,
                PeriodKey = resolvedKey,
                PeriodLabel = resolvedLabel,
                VatRegistrationStatus = effectiveCfg.VatRegistrationStatus,
                EffectiveVatRatePercent = effectiveCfg.VatRatePercent,
                CorporateTaxRatePercent = taxRate,
                DefaultIsTaxInclusive = effectiveCfg.DefaultIsTaxInclusive,
                DefaultTaxClassification = effectiveCfg.DefaultTaxClassification,
                TotalVatableSales = vatableSales,
                OutputVat = outputVat,
                TotalVatablePurchases = vatablePurchases,
                EligibleInputVat = eligibleInputVat,
                NonCreditablePurchases = nonCreditablePurchases,
                VatExemptSales = vatExemptSales,
                ZeroRatedSales = zeroRatedSales,
                TaxAdjustments = totalAdjustments,
                VatPaid = vatPaid,
                OperatingIncome = operatingIncome,
                CorporateTaxExpense = taxExpense,
                CorporateTaxPaid = taxPaid
            };

            taxTxs = taxTxs.OrderByDescending(x => x.Date).ToList();
            return (statements, summary, taxTxs);
        }

        private static bool TryParsePeriodRange(
            string key, TimeSpan offset, out DateTime startUtc, out DateTime endUtc, out string label)
        {
            startUtc = endUtc = DateTime.UtcNow;
            label = key;
            if (DateTime.TryParseExact(key, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var m))
            {
                var s = new DateTime(m.Year, m.Month, 1);
                startUtc = s - offset;
                endUtc = s.AddMonths(1) - offset;
                label = s.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
                return true;
            }
            if (key.Length == 7 && key[4] == '-' && (key[5] == 'Q' || key[5] == 'q') &&
                int.TryParse(key[..4], out int qy) && int.TryParse(key[6..], out int q) && q >= 1 && q <= 4)
            {
                var s = new DateTime(qy, (q - 1) * 3 + 1, 1);
                startUtc = s - offset;
                endUtc = s.AddMonths(3) - offset;
                label = $"Q{q} {qy}";
                return true;
            }
            if (key.Length == 4 && int.TryParse(key, out int y) && y >= 2000 && y <= 2100)
            {
                var s = new DateTime(y, 1, 1);
                startUtc = s - offset;
                endUtc = s.AddYears(1) - offset;
                label = y.ToString(CultureInfo.InvariantCulture);
                return true;
            }
            var parts = key.Split("..", StringSplitOptions.TrimEntries);
            if (parts.Length == 2 &&
                DateTime.TryParseExact(parts[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d1) &&
                DateTime.TryParseExact(parts[1], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d2) &&
                d2 >= d1)
            {
                startUtc = d1 - offset;
                endUtc = d2.AddDays(1) - offset;
                label = $"{d1:yyyy-MM-dd} to {d2:yyyy-MM-dd}";
                return true;
            }
            return false;
        }

        private static bool IsPeriodIncluded(
            string itemPeriodKey, DateTime itemDateUtc, string? targetPeriodKey, DateTime fromUtc, DateTime toUtc, TimeSpan offset)
        {
            if (!string.IsNullOrWhiteSpace(targetPeriodKey) &&
                string.Equals(itemPeriodKey?.Trim(), targetPeriodKey.Trim(), StringComparison.OrdinalIgnoreCase))
                return true;

            if (!string.IsNullOrWhiteSpace(itemPeriodKey) &&
                TryParsePeriodRange(itemPeriodKey.Trim(), offset, out var itemStart, out var itemEnd, out _))
            {
                return itemStart >= fromUtc && itemEnd <= toUtc;
            }

            return itemDateUtc >= fromUtc && itemDateUtc < toUtc;
        }

        private static (string PeriodTag, DateTime MonthStartLocal, DateTime MonthStartUtc, DateTime MonthEndUtc)
            ResolveMonthWindow(string? taxPeriod, DateTime fallbackDateUtc, int utcOffsetMinutes)
        {
            var offset = TimeSpan.FromMinutes(Math.Clamp(utcOffsetMinutes, -14 * 60, 14 * 60));
            DateTime monthStartLocal;
            if (!string.IsNullOrWhiteSpace(taxPeriod))
            {
                if (!DateTime.TryParseExact(taxPeriod.Trim(), "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
                    throw new BusinessRuleException("TaxPeriod must be in yyyy-MM format (e.g. 2026-12).");
                monthStartLocal = new DateTime(parsed.Year, parsed.Month, 1);
            }
            else
            {
                var local = fallbackDateUtc + offset;
                monthStartLocal = new DateTime(local.Year, local.Month, 1);
            }

            return ($"{monthStartLocal:yyyy-MM}", monthStartLocal, monthStartLocal - offset, monthStartLocal.AddMonths(1) - offset);
        }

        private static bool MatchesTaxPeriod(FinancialTransaction tx, DateTime fromUtc, DateTime toUtc, TimeSpan offset, string? singlePeriodTag)
        {
            const string marker = "[TAX-PERIOD:";
            if (!string.IsNullOrEmpty(tx.Description))
            {
                int idx = tx.Description.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                if (idx >= 0)
                {
                    int start = idx + marker.Length;
                    int end = tx.Description.IndexOf(']', start);
                    if (end > start && DateTime.TryParseExact(
                            tx.Description.Substring(start, end - start), "yyyy-MM",
                            CultureInfo.InvariantCulture, DateTimeStyles.None, out var tagMonth))
                    {
                        if (singlePeriodTag != null)
                            return string.Equals(tagMonth.ToString("yyyy-MM"), singlePeriodTag, StringComparison.Ordinal);

                        var tagStartUtc = tagMonth - offset;
                        return tagStartUtc >= fromUtc && tagStartUtc < toUtc;
                    }
                }
            }

            return tx.TransactionDate >= fromUtc && tx.TransactionDate < toUtc;
        }

        // ------------------------------------------------------------------ CATEGORIES, COSTING, AGING & BRANCH P&L

        public async Task<List<ExpenseCategory>> EnsureDefaultCategoriesAsync()
        {
            var existing = await _db.ExpenseCategories.AsNoTracking().ToListAsync();
            var defaults = new (string Name, string Type, bool Operating)[]
            {
                ("Sales Revenue", "Income", true),
                ("Service Revenue", "Income", true),
                ("Other Income", "Income", false),
                ("Interest Income", "Income", false),
                ("Payroll & Salaries", "Expense", true),
                ("Inventory Purchases", "Expense", true),
                ("Rent", "Expense", true),
                ("Utilities", "Expense", true),
                ("Transportation", "Expense", true),
                ("Maintenance", "Expense", true),
                ("Office Supplies", "Expense", true),
                ("Taxes", "Expense", false),
                ("Other Operating Expenses", "Expense", true)
            };

            bool added = false;
            foreach (var d in defaults)
            {
                if (!existing.Any(e => e.CategoryName.Equals(d.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    _db.ExpenseCategories.Add(new ExpenseCategory
                    {
                        CategoryName = d.Name,
                        CategoryType = d.Type,
                        IsOperating = d.Operating,
                        IsSystem = true,
                        IsActive = true
                    });
                    added = true;
                }
            }
            if (added) await _db.SaveChangesAsync();

            return await _db.ExpenseCategories.AsNoTracking()
                .OrderBy(c => c.CategoryType)
                .ThenBy(c => c.CategoryName)
                .ToListAsync();
        }

        public async Task<List<ProductProfitabilityDto>> GetProductProfitabilityAsync(DateTime? fromUtc, DateTime? toUtc, int? branchId = null)
        {
            var products = await _db.Products.AsNoTracking().Where(p => p.IsActive).OrderBy(p => p.ProductName).ToListAsync();
            var stockMap = branchId.HasValue
                ? await _db.BranchInventories.AsNoTracking().Where(bi => bi.BranchId == branchId.Value).ToDictionaryAsync(bi => bi.ProductId, bi => bi.QuantityOnHand)
                : await _db.Inventories.AsNoTracking().GroupBy(i => i.ProductId).ToDictionaryAsync(g => g.Key, g => g.Sum(x => x.QuantityOnHand));

            var salesQuery = _db.Sales.AsNoTracking().Include(s => s.Items).Where(s => s.Status != SaleStatus.Voided);
            if (fromUtc.HasValue) salesQuery = salesQuery.Where(s => s.SaleDate >= fromUtc.Value);
            if (toUtc.HasValue) salesQuery = salesQuery.Where(s => s.SaleDate < toUtc.Value);
            if (branchId.HasValue) salesQuery = salesQuery.Where(s => s.BranchId == branchId.Value);

            var sales = await salesQuery.ToListAsync();
            var salesByProd = sales.SelectMany(s => s.Items.Select(i => new { s, i }))
                .GroupBy(x => x.i.ProductId)
                .ToDictionary(g => g.Key, g => new
                {
                    Units = g.Sum(x => Math.Max(0m, x.i.Quantity - x.i.ReturnedQuantity)),
                    Rev = g.Sum(x =>
                    {
                        decimal qtyNet = Math.Max(0m, x.i.Quantity - x.i.ReturnedQuantity);
                        decimal ratio = x.i.Quantity > 0 ? qtyNet / x.i.Quantity : 0m;
                        decimal taxRatio = x.s.IsTaxInclusive && x.s.TaxRate > 0 ? 1m / (1m + x.s.TaxRate / 100m) : 1m;
                        return Math.Round(x.i.LineTotal * ratio * taxRatio, 2, MidpointRounding.AwayFromZero);
                    }),
                    Cogs = g.Sum(x => Math.Round(Math.Max(0m, x.i.Quantity - x.i.ReturnedQuantity) * x.i.UnitCost, 2, MidpointRounding.AwayFromZero))
                });

            return products.Select(p =>
            {
                decimal cost = p.AverageCost > 0 ? p.AverageCost : p.CostPrice;
                stockMap.TryGetValue(p.ProductId, out var qoh);
                salesByProd.TryGetValue(p.ProductId, out var stat);
                return new ProductProfitabilityDto
                {
                    ProductId = p.ProductId,
                    ProductCode = p.ProductCode,
                    ProductName = p.ProductName,
                    CostingMethod = p.CostingMethod,
                    CurrentInventoryCost = Math.Round(cost, 2),
                    LastPurchaseCost = Math.Round(p.LastPurchaseCost > 0 ? p.LastPurchaseCost : cost, 2),
                    SellingPrice = p.UnitPrice,
                    QuantityOnHand = qoh,
                    UnitsSold = stat?.Units ?? 0m,
                    TotalSalesRevenue = stat?.Rev ?? 0m,
                    TotalCogs = stat?.Cogs ?? 0m
                };
            }).OrderByDescending(x => x.TotalSalesRevenue).ThenBy(x => x.ProductName).ToList();
        }

        public Task<List<ProductCostHistory>> GetCostHistoryAsync(int? productId = null, int? branchId = null)
        {
            var q = _db.ProductCostHistories.AsNoTracking().AsQueryable();
            if (productId.HasValue) q = q.Where(x => x.ProductId == productId.Value);
            if (branchId.HasValue) q = q.Where(x => x.BranchId == branchId.Value);
            return q.OrderByDescending(x => x.RecordedAt).ThenByDescending(x => x.ProductCostHistoryId).Take(500).ToListAsync();
        }

        public async Task<ArApAgingSummaryDto> GetAgingAsync(string targetType, int? branchId = null)
        {
            var today = DateTime.UtcNow.Date;
            var items = new List<AgingItemDto>();

            if (string.Equals(targetType, "AR", StringComparison.OrdinalIgnoreCase))
            {
                var q = _db.AccountsReceivable.AsNoTracking()
                    .Where(a => a.Status != BalanceStatus.Paid && a.TotalAmount > a.PaidAmount);
                if (branchId.HasValue) q = q.Where(a => a.BranchId == branchId.Value);
                var rows = await q
                    .OrderBy(a => a.DueDate)
                    .ToListAsync();

                foreach (var a in rows)
                {
                    int daysOverdue = Math.Max(0, (today - a.DueDate.Date).Days);
                    items.Add(new AgingItemDto
                    {
                        Id = a.AccountReceivableId,
                        TargetType = "AR",
                        ReferenceNumber = a.ReferenceNumber,
                        PartyName = a.CustomerName,
                        IssueDate = a.IssueDate,
                        DueDate = a.DueDate,
                        PaymentTerms = a.PaymentTerms,
                        TotalAmount = a.TotalAmount,
                        PaidAmount = a.PaidAmount,
                        DaysOverdue = daysOverdue,
                        AgingBucket = ClassifyAgingBucket(daysOverdue),
                        Status = daysOverdue > 0 ? BalanceStatus.Overdue : a.Status
                    });
                }
            }
            else
            {
                var q = _db.AccountsPayable.AsNoTracking()
                    .Where(a => a.Status != BalanceStatus.Paid && a.TotalAmount > a.PaidAmount);
                if (branchId.HasValue) q = q.Where(a => a.BranchId == branchId.Value);
                var rows = await q
                    .OrderBy(a => a.DueDate)
                    .ToListAsync();

                foreach (var a in rows)
                {
                    int daysOverdue = Math.Max(0, (today - a.DueDate.Date).Days);
                    items.Add(new AgingItemDto
                    {
                        Id = a.AccountPayableId,
                        TargetType = "AP",
                        ReferenceNumber = a.ReferenceNumber,
                        PartyName = a.SupplierName,
                        IssueDate = a.IssueDate,
                        DueDate = a.DueDate,
                        PaymentTerms = a.PaymentTerms,
                        TotalAmount = a.TotalAmount,
                        PaidAmount = a.PaidAmount,
                        DaysOverdue = daysOverdue,
                        AgingBucket = ClassifyAgingBucket(daysOverdue),
                        Status = daysOverdue > 0 ? BalanceStatus.Overdue : a.Status
                    });
                }
            }

            return new ArApAgingSummaryDto
            {
                Current = items.Where(x => x.AgingBucket == "Current").Sum(x => x.Balance),
                Days1To30 = items.Where(x => x.AgingBucket == "1-30 Days").Sum(x => x.Balance),
                Days31To60 = items.Where(x => x.AgingBucket == "31-60 Days").Sum(x => x.Balance),
                Days61To90 = items.Where(x => x.AgingBucket == "61-90 Days").Sum(x => x.Balance),
                Days90Plus = items.Where(x => x.AgingBucket == "90+ Days").Sum(x => x.Balance),
                OverdueCount = items.Count(x => x.DaysOverdue > 0),
                Items = items
            };
        }

        private static string ClassifyAgingBucket(int daysOverdue) => daysOverdue switch
        {
            <= 0 => "Current",
            <= 30 => "1-30 Days",
            <= 60 => "31-60 Days",
            <= 90 => "61-90 Days",
            _ => "90+ Days"
        };

        public async Task<List<BranchExpenseAllocationRule>> GetBranchAllocationsAsync()
        {
            var branches = await _db.Branches.AsNoTracking().Where(b => b.IsActive).OrderBy(b => b.BranchCode).ToListAsync();
            var rules = await _db.BranchExpenseAllocationRules.AsNoTracking().ToListAsync();
            if (branches.Count == 0) return new List<BranchExpenseAllocationRule>();

            decimal equalWeight = Math.Round(100m / branches.Count, 2);
            return branches.Select(b =>
            {
                var match = rules.FirstOrDefault(r => r.BranchId == b.BranchId);
                return match ?? new BranchExpenseAllocationRule
                {
                    BranchId = b.BranchId,
                    BranchName = b.BranchName,
                    AllocationPercent = equalWeight,
                    IsActive = true
                };
            }).ToList();
        }

        public async Task<List<BranchExpenseAllocationRule>> UpdateBranchAllocationsAsync(UpdateBranchAllocationsDto req, Actor actor)
        {
            if (req.Rules == null || req.Rules.Count == 0)
                throw new BusinessRuleException("Provide at least one branch allocation weight.");
            if (req.Rules.Any(r => r.AllocationPercent < 0))
                throw new BusinessRuleException("Allocation percentages cannot be negative.");

            decimal sum = req.Rules.Sum(r => r.AllocationPercent);
            if (Math.Abs(sum - 100m) > 0.05m)
                throw new BusinessRuleException($"Allocation percentages must total 100% (current total: {sum:0.##}%).");

            var branchMap = await _db.Branches.AsNoTracking().ToDictionaryAsync(b => b.BranchId, b => b.BranchName);
            foreach (var r in req.Rules)
            {
                if (!branchMap.TryGetValue(r.BranchId, out var bName))
                    throw BusinessRuleException.NotFound($"Branch #{r.BranchId} not found.");

                var existing = await _db.BranchExpenseAllocationRules.FirstOrDefaultAsync(x => x.BranchId == r.BranchId);
                if (existing == null)
                {
                    _db.BranchExpenseAllocationRules.Add(new BranchExpenseAllocationRule
                    {
                        BranchId = r.BranchId,
                        BranchName = bName,
                        AllocationPercent = Math.Round(r.AllocationPercent, 2),
                        IsActive = true,
                        UpdatedAt = DateTime.UtcNow
                    });
                }
                else
                {
                    existing.BranchName = bName;
                    existing.AllocationPercent = Math.Round(r.AllocationPercent, 2);
                    existing.IsActive = true;
                    existing.UpdatedAt = DateTime.UtcNow;
                }
            }

            AuditTrailService.Record(_db, actor, "Branch Expense Allocations Updated", "BranchExpenseAllocationRule", "ALL",
                string.Join(", ", req.Rules.Select(r => $"{branchMap[r.BranchId]}={r.AllocationPercent:0.##}%")),
                module: "Finance");
            await _db.SaveChangesAsync();
            return await GetBranchAllocationsAsync();
        }

        public async Task<List<BranchProfitabilityDto>> GetBranchProfitabilityAsync(DateTime? fromUtc, DateTime? toUtc)
        {
            var branches = await _db.Branches.AsNoTracking().OrderBy(b => b.BranchCode).ToListAsync();
            var salesQuery = _db.Sales.AsNoTracking().Include(s => s.Items).Where(s => s.Status != SaleStatus.Voided);
            var txQuery = _db.FinancialTransactions.AsNoTracking().AsQueryable();

            if (fromUtc.HasValue)
            {
                salesQuery = salesQuery.Where(s => s.SaleDate >= fromUtc.Value);
                txQuery = txQuery.Where(t => t.TransactionDate >= fromUtc.Value);
            }
            if (toUtc.HasValue)
            {
                salesQuery = salesQuery.Where(s => s.SaleDate < toUtc.Value);
                txQuery = txQuery.Where(t => t.TransactionDate < toUtc.Value);
            }

            var sales = await salesQuery.ToListAsync();
            var txs = await txQuery.ToListAsync();
            var rules = await GetBranchAllocationsAsync();

            decimal totalSharedPool = txs
                .Where(t => t.BranchId == null &&
                            t.TransactionType == FinancialTransactionTypes.Expense &&
                            t.SourceType != SourcePaymentAp &&
                            t.Category != "Inventory Purchases" &&
                            t.Category != "Tax Payment" &&
                            t.Category != "VAT Payment")
                .Sum(t => t.Amount);

            decimal totalRuleWeight = rules.Sum(r => r.AllocationPercent);
            var result = new List<BranchProfitabilityDto>();

            foreach (var b in branches)
            {
                var bSales = sales.Where(s => s.BranchId == b.BranchId).ToList();
                decimal salesRev = bSales.Sum(s =>
                {
                    decimal ratio = s.Total > 0 ? Math.Max(0m, s.Total - s.RefundedAmount) / s.Total : 0m;
                    return Math.Round((s.Total - s.TaxAmount) * ratio, 2, MidpointRounding.AwayFromZero);
                });
                decimal cogs = bSales.SelectMany(s => s.Items)
                    .Sum(i => Math.Round((i.Quantity - i.ReturnedQuantity) * i.UnitCost, 2, MidpointRounding.AwayFromZero));

                var bTxs = txs.Where(t => t.BranchId == b.BranchId).ToList();
                decimal otherInc = bTxs
                    .Where(t => t.TransactionType == FinancialTransactionTypes.Income &&
                                t.SourceType != SalesService.SourceSale &&
                                t.SourceType != SalesService.SourceSaleVoid &&
                                t.SourceType != SalesService.SourceSaleReturn &&
                                t.SourceType != SourcePaymentAr)
                    .Sum(t => t.Amount);
                decimal payroll = bTxs
                    .Where(t => t.TransactionType == FinancialTransactionTypes.Expense && t.Category == "Payroll & Salaries")
                    .Sum(t => t.Amount);
                decimal opEx = bTxs
                    .Where(t => t.TransactionType == FinancialTransactionTypes.Expense &&
                                t.SourceType != SourcePaymentAp &&
                                t.Category != "Payroll & Salaries" &&
                                t.Category != "Inventory Purchases" &&
                                t.Category != "Tax Payment" &&
                                t.Category != "VAT Payment")
                    .Sum(t => t.Amount);

                decimal weight = rules.FirstOrDefault(r => r.BranchId == b.BranchId)?.AllocationPercent ?? 0m;
                decimal shared = totalRuleWeight > 0 && b.IsActive
                    ? Math.Round(totalSharedPool * (weight / totalRuleWeight), 2, MidpointRounding.AwayFromZero)
                    : 0m;

                result.Add(new BranchProfitabilityDto
                {
                    BranchId = b.BranchId,
                    BranchCode = b.BranchCode,
                    BranchName = b.BranchName,
                    SalesRevenue = salesRev,
                    OtherIncome = otherInc,
                    CostOfGoodsSold = cogs,
                    OperatingExpenses = opEx,
                    PayrollExpenses = payroll,
                    AllocatedSharedExpenses = shared,
                    SalesCount = bSales.Count
                });
            }

            // Include unallocated/unbranched activity explicitly when no active branch rules absorb it or if unassigned sales exist
            var unbranchedSales = sales.Where(s => s.BranchId == null).ToList();
            decimal unbranchedOtherInc = txs
                .Where(t => t.BranchId == null && t.TransactionType == FinancialTransactionTypes.Income &&
                            t.SourceType != SalesService.SourceSale &&
                            t.SourceType != SalesService.SourceSaleVoid &&
                            t.SourceType != SalesService.SourceSaleReturn &&
                            t.SourceType != SourcePaymentAr)
                .Sum(t => t.Amount);
            if (unbranchedSales.Count > 0 || unbranchedOtherInc != 0 || (branches.Count == 0 && totalSharedPool != 0))
            {
                decimal uRev = unbranchedSales.Sum(s =>
                {
                    decimal ratio = s.Total > 0 ? Math.Max(0m, s.Total - s.RefundedAmount) / s.Total : 0m;
                    return Math.Round((s.Total - s.TaxAmount) * ratio, 2, MidpointRounding.AwayFromZero);
                });
                decimal uCogs = unbranchedSales.SelectMany(s => s.Items)
                    .Sum(i => Math.Round((i.Quantity - i.ReturnedQuantity) * i.UnitCost, 2, MidpointRounding.AwayFromZero));

                result.Add(new BranchProfitabilityDto
                {
                    BranchId = null,
                    BranchCode = "HO",
                    BranchName = "Head Office / Unassigned",
                    SalesRevenue = uRev,
                    OtherIncome = unbranchedOtherInc,
                    CostOfGoodsSold = uCogs,
                    OperatingExpenses = branches.Count == 0 ? totalSharedPool : 0m,
                    PayrollExpenses = 0m,
                    AllocatedSharedExpenses = 0m,
                    SalesCount = unbranchedSales.Count
                });
            }

            return result;
        }
    }
}

