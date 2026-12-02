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

        public async Task<FinancialTransaction> RecordExpenseAsync(RecordExpenseDto req, Actor actor)
        {
            if (string.IsNullOrWhiteSpace(req.Category))
                throw new BusinessRuleException("Expense category is required.");
            if (req.Amount <= 0)
                throw new BusinessRuleException("Expense amount must be greater than zero.");
            if (string.IsNullOrWhiteSpace(req.Description))
                throw new BusinessRuleException("Expense description is required.");

            // Use hash of client reference as SourceId for idempotency
            int sourceId = Math.Abs((req.ClientReference ?? Guid.NewGuid().ToString("N")).GetHashCode());
            var existing = await _db.FinancialTransactions.AsNoTracking()
                .FirstOrDefaultAsync(x => x.SourceType == SourceManualExpense && x.SourceId == sourceId);
            if (existing != null) return existing;

            var txEntity = new FinancialTransaction
            {
                TransactionDate = req.TransactionDate.ToUniversalTime(),
                TransactionType = FinancialTransactionTypes.Expense,
                Category = req.Category.Trim(),
                Amount = Math.Round(req.Amount, 2),
                PaymentMethod = req.PaymentMethod,
                SourceType = SourceManualExpense,
                SourceId = sourceId,
                Reference = req.Reference?.Trim(),
                Description = req.Description.Trim(),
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
    }
}

