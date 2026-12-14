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
        public const string SourcePaymentAp = "PaymentAP";
        public const string SourcePaymentAr = "PaymentAR";
        public const string SourceTaxPayment = "TaxPayment";

        private readonly TenantErpDbContext _db;

        public FinanceService(TenantErpDbContext db)
        {
            _db = db;
        }

        public async Task<FinanceSummaryDto> GetSummaryAsync(DateTime? fromUtc, DateTime? toUtc, int utcOffsetMinutes)
        {
            var q = _db.FinancialTransactions.AsNoTracking().AsQueryable();
            if (fromUtc.HasValue) q = q.Where(x => x.TransactionDate >= fromUtc.Value);
            if (toUtc.HasValue) q = q.Where(x => x.TransactionDate < toUtc.Value);

            var totalIncome = await q.Where(x => x.TransactionType == FinancialTransactionTypes.Income)
                .SumAsync(x => (decimal?)x.Amount) ?? 0;
            var totalExpense = await q.Where(x => x.TransactionType == FinancialTransactionTypes.Expense)
                .SumAsync(x => (decimal?)x.Amount) ?? 0;

            var apOut = await _db.AccountsPayable.AsNoTracking()
                .Where(x => x.Status != BalanceStatus.Paid)
                .SumAsync(x => (decimal?)(x.TotalAmount - x.PaidAmount)) ?? 0;

            var arOut = await _db.AccountsReceivable.AsNoTracking()
                .Where(x => x.Status != BalanceStatus.Paid)
                .SumAsync(x => (decimal?)(x.TotalAmount - x.PaidAmount)) ?? 0;

            var offset = TimeSpan.FromMinutes(Math.Clamp(utcOffsetMinutes, -14 * 60, 14 * 60));
            var localNow = DateTime.UtcNow + offset;
            var startLocal = new DateTime(localNow.Year, localNow.Month, 1).AddMonths(-5);
            var startUtc = startLocal - offset;

            var rawFlow = await _db.FinancialTransactions.AsNoTracking()
                .Where(x => x.TransactionDate >= startUtc)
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

            var breakdown = await q.Where(x => x.TransactionType == FinancialTransactionTypes.Expense)
                .GroupBy(x => x.Category)
                .Select(g => new CategoryTotal { Category = g.Key, Total = g.Sum(x => x.Amount) })
                .OrderByDescending(x => x.Total)
                .ToListAsync();

            return new FinanceSummaryDto
            {
                TotalIncome = totalIncome,
                TotalExpenses = totalExpense,
                OutstandingPayables = apOut,
                OutstandingReceivables = arOut,
                MonthlyCashFlow = monthly,
                ExpenseBreakdown = breakdown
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

            // Deterministic non-negative SHA-256 hash of client reference as SourceId for idempotency
            var refKey = req.ClientReference ?? Guid.NewGuid().ToString("N");
            int sourceId = BitConverter.ToInt32(
                System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(refKey)), 0) & 0x7FFFFFFF;
            var existing = await _db.FinancialTransactions.AsNoTracking()
                .FirstOrDefaultAsync(x => x.SourceType == SourceManualExpense && x.SourceId == sourceId);
            if (existing != null) return existing;

            var txEntity = new FinancialTransaction
            {
                TransactionDate = req.TransactionDate.ToUniversalTime(),
                TransactionType = FinancialTransactionTypes.Expense,
                Category = category,
                Amount = Math.Round(req.Amount, 2),
                PaymentMethod = req.PaymentMethod,
                SourceType = SourceManualExpense,
                SourceId = sourceId,
                Reference = req.Reference?.Trim(),
                Description = description,
                CreatedByUserId = actor.UserId,
                CreatedBy = actor.Name
            };

            await using var tx = await _db.Database.BeginTransactionAsync();
            _db.FinancialTransactions.Add(txEntity);
            StockLedger.Audit(_db, actor, "Expense Recorded", "FinancialTransaction", sourceId.ToString(),
                $"{txEntity.Category} • {txEntity.Amount:N2} • {txEntity.Description}");
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return txEntity;
        }

        public async Task<AccountPayable> CreatePayableAsync(CreatePayableDto req, Actor actor)
        {
            if (string.IsNullOrWhiteSpace(req.SupplierName))
                throw new BusinessRuleException("Supplier name is required.");
            if (req.TotalAmount <= 0)
                throw new BusinessRuleException("Amount must be greater than zero.");

            var ap = new AccountPayable
            {
                ReferenceNumber = "TMP-" + Guid.NewGuid().ToString("N")[..18],
                SupplierId = req.SupplierId,
                SupplierName = req.SupplierName.Trim(),
                IssueDate = DateTime.UtcNow,
                DueDate = req.DueDate.ToUniversalTime(),
                TotalAmount = Math.Round(req.TotalAmount, 2),
                PaidAmount = 0,
                Status = BalanceStatus.Unpaid,
                Notes = req.Notes?.Trim()
            };

            await using var tx = await _db.Database.BeginTransactionAsync();
            _db.AccountsPayable.Add(ap);
            await _db.SaveChangesAsync();
            ap.ReferenceNumber = $"AP-{ap.IssueDate:yyyyMMdd}-{ap.AccountPayableId:D5}";
            StockLedger.Audit(_db, actor, "Payable Created", "AccountPayable", ap.AccountPayableId.ToString(),
                $"{ap.ReferenceNumber} • {ap.SupplierName} • {ap.TotalAmount:N2}");
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return ap;
        }

        public async Task<AccountReceivable> CreateReceivableAsync(CreateReceivableDto req, Actor actor)
        {
            if (string.IsNullOrWhiteSpace(req.CustomerName))
                throw new BusinessRuleException("Customer name is required.");
            if (req.TotalAmount <= 0)
                throw new BusinessRuleException("Amount must be greater than zero.");

            var ar = new AccountReceivable
            {
                ReferenceNumber = "TMP-" + Guid.NewGuid().ToString("N")[..18],
                CustomerId = req.CustomerId,
                CustomerName = req.CustomerName.Trim(),
                IssueDate = DateTime.UtcNow,
                DueDate = req.DueDate.ToUniversalTime(),
                TotalAmount = Math.Round(req.TotalAmount, 2),
                PaidAmount = 0,
                Status = BalanceStatus.Unpaid,
                Notes = req.Notes?.Trim()
            };

            await using var tx = await _db.Database.BeginTransactionAsync();
            _db.AccountsReceivable.Add(ar);
            await _db.SaveChangesAsync();
            ar.ReferenceNumber = $"AR-{ar.IssueDate:yyyyMMdd}-{ar.AccountReceivableId:D5}";
            StockLedger.Audit(_db, actor, "Receivable Created", "AccountReceivable", ar.AccountReceivableId.ToString(),
                $"{ar.ReferenceNumber} • {ar.CustomerName} • {ar.TotalAmount:N2}");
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
                CreatedByUserId = actor.UserId,
                CreatedBy = actor.Name
            });

            StockLedger.Audit(_db, actor, $"{targetType} Payment Recorded", "PaymentRecord", payment.PaymentRecordId.ToString(),
                $"{payment.PaymentNumber} • {targetRef} • {payment.Amount:N2}");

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
            DateTime fromUtc, DateTime toUtc, string? periodMode, string? periodKey, string? periodLabel, int utcOffsetMinutes = 480)
        {
            var (_, history) = await GetTaxConfigurationsAsync();
            var core = await ComputeVatAndStatementsCoreAsync(fromUtc, toUtc, periodMode ?? "Custom", periodKey, periodLabel, utcOffsetMinutes);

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

        public async Task<FinancialStatementsDto> GetFinancialStatementsAsync(DateTime fromUtc, DateTime toUtc, int utcOffsetMinutes = 480)
        {
            var core = await ComputeVatAndStatementsCoreAsync(fromUtc, toUtc, "Custom", null, null, utcOffsetMinutes);
            return core.Statements;
        }

        private async Task<(FinancialStatementsDto Statements, TaxSummaryDto Summary, List<TaxTransactionItemDto> Transactions)>
            ComputeVatAndStatementsCoreAsync(
                DateTime fromUtc, DateTime toUtc, string periodMode, string? periodKey, string? periodLabel, int utcOffsetMinutes)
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

            var salesInPeriod = await _db.Sales.AsNoTracking()
                .Include(s => s.Items)
                .Where(s => s.SaleDate >= fromUtc && s.SaleDate < toUtc)
                .ToListAsync();

            var receiptsInPeriod = await _db.GoodsReceipts.AsNoTracking()
                .Where(r => r.ReceivedDate >= fromUtc && r.ReceivedDate < toUtc)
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

            var txsInPeriod = await _db.FinancialTransactions.AsNoTracking()
                .Where(t => t.TransactionDate >= fromUtc && t.TransactionDate < toUtc)
                .ToListAsync();

            decimal otherIncome = txsInPeriod
                .Where(t => t.TransactionType == FinancialTransactionTypes.Income &&
                            t.SourceType != SalesService.SourceSale &&
                            t.SourceType != SalesService.SourceSaleVoid &&
                            t.SourceType != SalesService.SourceSaleReturn)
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

            decimal operatingExpenses = txsInPeriod
                .Where(t => t.TransactionType == FinancialTransactionTypes.Expense &&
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

            decimal allIncome = await _db.FinancialTransactions.AsNoTracking()
                .Where(t => t.TransactionDate < toUtc && t.TransactionType == FinancialTransactionTypes.Income)
                .SumAsync(t => (decimal?)t.Amount) ?? 0;
            decimal allExpense = await _db.FinancialTransactions.AsNoTracking()
                .Where(t => t.TransactionDate < toUtc && t.TransactionType == FinancialTransactionTypes.Expense)
                .SumAsync(t => (decimal?)t.Amount) ?? 0;

            decimal invValue = await (
                from i in _db.Inventories.AsNoTracking()
                join p in _db.Products.AsNoTracking() on i.ProductId equals p.ProductId
                select i.QuantityOnHand * (p.CostPrice > 0 ? p.CostPrice : p.UnitPrice)
            ).SumAsync(x => (decimal?)x) ?? 0;

            decimal arBal = await _db.AccountsReceivable.AsNoTracking()
                .Where(a => a.Status != BalanceStatus.Paid)
                .SumAsync(a => (decimal?)(a.TotalAmount - a.PaidAmount)) ?? 0;
            decimal apBal = await _db.AccountsPayable.AsNoTracking()
                .Where(a => a.Status != BalanceStatus.Paid)
                .SumAsync(a => (decimal?)(a.TotalAmount - a.PaidAmount)) ?? 0;

            decimal cashIn = txsInPeriod.Where(t => t.TransactionType == FinancialTransactionTypes.Income).Sum(t => t.Amount);
            decimal cashInv = txsInPeriod.Where(t => t.TransactionType == FinancialTransactionTypes.Expense && t.Category == "Inventory Purchases").Sum(t => t.Amount);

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
                CashAndBankBalance = allIncome - allExpense,
                InventoryAssetValue = invValue,
                AccountsReceivableBalance = arBal,
                AccountsPayableBalance = apBal,
                TaxPayableBalance = Math.Max(0m, taxExpense - taxPaid),
                CashFromSalesAndAr = cashIn,
                CashPaidForExpensesAndAp = operatingExpenses,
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
    }
}

