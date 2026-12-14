using Microsoft.EntityFrameworkCore;
using Polarity.domain.entities;
using Polarity.infrastructure.data;

namespace Polarity.infrastructure.services
{
    public class PayrollService
    {
        public const string SourcePayroll = "PayrollPeriod";
        private readonly TenantErpDbContext _db;

        public PayrollService(TenantErpDbContext db)
        {
            _db = db;
        }

        public async Task<PayrollPeriod> CreateAndComputePeriodAsync(DateTime startDate, DateTime endDate, Actor actor)
        {
            var start = startDate.Date;
            var end = endDate.Date;
            if (end < start)
                throw new BusinessRuleException("End date cannot be earlier than start date.");

            int spanDays = (end - start).Days + 1;
            if (spanDays != 14)
                throw new BusinessRuleException("Payroll periods must be biweekly (14 calendar days: End Date must be 13 days after Start Date).");

            string code = $"PAY-{start:yyyyMMdd}-{end:MMdd}";
            if (await _db.PayrollPeriods.AnyAsync(p => p.PeriodCode == code))
                throw BusinessRuleException.Conflict($"Payroll period '{code}' already exists.");

            bool overlaps = await _db.PayrollPeriods.AnyAsync(p => start <= p.EndDate.Date && end >= p.StartDate.Date);
            if (overlaps)
                throw BusinessRuleException.Conflict($"This biweekly period ({start:yyyy-MM-dd} to {end:yyyy-MM-dd}) overlaps an existing payroll period.");

            var employees = await _db.Employees.Where(e => e.IsActive).OrderBy(e => e.FullName).ToListAsync();
            if (employees.Count == 0)
                throw new BusinessRuleException("No active employees found to compute payroll.");

            var attendance = await _db.AttendanceRecords.AsNoTracking()
                .Where(a => a.WorkDate >= start && a.WorkDate <= end)
                .ToListAsync();

            var period = new PayrollPeriod
            {
                PeriodCode = code,
                StartDate = start,
                EndDate = end,
                Status = PayrollStatus.Computed,
                CreatedAt = DateTime.UtcNow
            };

            foreach (var emp in employees)
            {
                var empAtt = attendance.Where(a => a.EmployeeId == emp.EmployeeId).ToList();
                decimal daysWorked = empAtt.Count(a => a.Status == "Present") + empAtt.Count(a => a.Status == "Half-Day") * 0.5m;
                if (empAtt.Count == 0)
                {
                    // Biweekly default: 10 workdays (two 5-day weeks) when no attendance logs exist yet
                    daysWorked = 10m;
                }
                decimal otHours = empAtt.Sum(a => a.OvertimeHours);

                // Standard biweekly base (26 pay periods/year) or attendance-prorated daily rate (22 workdays/month)
                decimal dailyRate = emp.BasicSalary / 22m;
                decimal hourlyRate = dailyRate / 8m;
                decimal otPay = Math.Round(otHours * hourlyRate * 1.25m, 2);
                decimal basicForPeriod = empAtt.Count == 0
                    ? Math.Round(emp.BasicSalary * 12m / 26m, 2)
                    : Math.Round(daysWorked * dailyRate, 2);

                decimal allowances = Math.Round(emp.DefaultAllowance, 2);
                decimal deductions = Math.Round(emp.DefaultDeduction, 2);
                decimal gross = basicForPeriod + allowances + otPay;
                decimal net = Math.Max(0, gross - deductions);

                period.Records.Add(new PayrollRecord
                {
                    EmployeeId = emp.EmployeeId,
                    EmployeeCode = emp.EmployeeCode,
                    EmployeeName = emp.FullName,
                    DepartmentName = emp.DepartmentName,
                    Position = emp.Position,
                    DaysWorked = daysWorked,
                    OvertimeHours = otHours,
                    BasicSalary = basicForPeriod,
                    Allowances = allowances,
                    OvertimePay = otPay,
                    Deductions = deductions,
                    GrossSalary = gross,
                    NetSalary = net,
                    Status = PayrollStatus.Computed
                });
            }

            period.TotalGross = period.Records.Sum(r => r.GrossSalary);
            period.TotalNet = period.Records.Sum(r => r.NetSalary);

            await using var tx = await _db.Database.BeginTransactionAsync();
            _db.PayrollPeriods.Add(period);
            await _db.SaveChangesAsync();
            StockLedger.Audit(_db, actor, "Payroll Computed", "PayrollPeriod", period.PayrollPeriodId.ToString(),
                $"{period.PeriodCode} • {period.Records.Count} employee(s) • Net {period.TotalNet:N2}");
            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return period;
        }

        public async Task<PayrollPeriod> ApprovePeriodAsync(int periodId, Actor actor)
        {
            var period = await _db.PayrollPeriods.Include(p => p.Records)
                .FirstOrDefaultAsync(p => p.PayrollPeriodId == periodId)
                ?? throw BusinessRuleException.NotFound("Payroll period not found.");

            if (period.Status != PayrollStatus.Computed && period.Status != PayrollStatus.Draft)
                throw BusinessRuleException.Conflict($"Only computed payroll periods can be approved (current: {period.Status}).");

            period.Status = PayrollStatus.Approved;
            period.ApprovedAt = DateTime.UtcNow;
            period.ApprovedBy = actor.Name;
            foreach (var r in period.Records) r.Status = PayrollStatus.Approved;

            StockLedger.Audit(_db, actor, "Payroll Approved", "PayrollPeriod", periodId.ToString(),
                $"{period.PeriodCode} • Net {period.TotalNet:N2}");
            await _db.SaveChangesAsync();
            return period;
        }

        public async Task<PayrollPeriod> FinalizePeriodAsync(int periodId, Actor actor)
        {
            await using var tx = await _db.Database.BeginTransactionAsync();
            var period = await _db.PayrollPeriods.Include(p => p.Records)
                .FirstOrDefaultAsync(p => p.PayrollPeriodId == periodId)
                ?? throw BusinessRuleException.NotFound("Payroll period not found.");

            // Business rule: Do not automatically finalize payroll without approval.
            if (period.Status != PayrollStatus.Approved)
                throw BusinessRuleException.Conflict("Payroll period must be approved before it can be finalized.");

            period.Status = PayrollStatus.Finalized;
            period.FinalizedAt = DateTime.UtcNow;
            period.FinalizedBy = actor.Name;
            foreach (var r in period.Records) r.Status = PayrollStatus.Finalized;

            // Post payroll expense to FinancialTransactions (idempotent on SourceType+SourceId)
            _db.FinancialTransactions.Add(new FinancialTransaction
            {
                TransactionDate = period.FinalizedAt.Value,
                TransactionType = FinancialTransactionTypes.Expense,
                Category = "Payroll & Salaries",
                Amount = period.TotalNet,
                SourceType = SourcePayroll,
                SourceId = period.PayrollPeriodId,
                Reference = period.PeriodCode,
                Description = $"Finalized payroll {period.PeriodCode} ({period.Records.Count} employees)",
                CreatedByUserId = actor.UserId,
                CreatedBy = actor.Name
            });

            StockLedger.Audit(_db, actor, "Payroll Finalized", "PayrollPeriod", periodId.ToString(),
                $"{period.PeriodCode} • Net {period.TotalNet:N2}");

            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return period;
        }
    }
}

