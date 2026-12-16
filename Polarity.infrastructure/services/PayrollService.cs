using Microsoft.EntityFrameworkCore;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.infrastructure.data;

namespace Polarity.infrastructure.services
{
    public class PayrollService
    {
        public const string SourcePayroll = "PayrollPeriod";
        private readonly TenantErpDbContext _db;
        private readonly ApprovalService _approvals;

        public PayrollService(TenantErpDbContext db, ApprovalService? approvals = null)
        {
            _db = db;
            _approvals = approvals ?? new ApprovalService();
        }

        // ------------------------------------------------------------------ CONTRIBUTION CONFIG

        public async Task<PayrollContributionConfig> GetEffectiveContributionConfigAsync(DateTime? asOfUtc = null)
        {
            var refDate = asOfUtc ?? DateTime.UtcNow;
            var cfg = await _db.PayrollContributionConfigs.AsNoTracking()
                .Where(c => c.IsActive && c.EffectiveFrom <= refDate)
                .OrderByDescending(c => c.EffectiveFrom)
                .ThenByDescending(c => c.PayrollContributionConfigId)
                .FirstOrDefaultAsync();

            if (cfg != null) return cfg;

            var earliest = await _db.PayrollContributionConfigs.AsNoTracking()
                .OrderBy(c => c.EffectiveFrom)
                .ThenBy(c => c.PayrollContributionConfigId)
                .FirstOrDefaultAsync();
            if (earliest != null) return earliest;

            var seeded = new PayrollContributionConfig
            {
                EffectiveFrom = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                IsActive = true,
                SssEmployeeRatePercent = 4.5m,
                SssEmployerRatePercent = 9.5m,
                SssMinSalaryCredit = 4000m,
                SssMaxSalaryCredit = 30000m,
                SssEcMonthlyAmount = 30m,
                PhilHealthTotalRatePercent = 5.0m,
                PhilHealthFloor = 10000m,
                PhilHealthCeiling = 100000m,
                PagIbigEmployeeRatePercent = 2.0m,
                PagIbigEmployerRatePercent = 2.0m,
                PagIbigSalaryCap = 10000m,
                MonthlyTaxExemptThreshold = 20833.33m,
                UpdatedBy = "System Default",
                Notes = "Initial effective Philippine SSS/PhilHealth/Pag-IBIG/TRAIN configuration"
            };
            _db.PayrollContributionConfigs.Add(seeded);
            await _db.SaveChangesAsync();
            return seeded;
        }

        public async Task<PayrollContributionConfig> SaveContributionConfigAsync(PayrollContributionConfig req, Actor actor)
        {
            if (req.SssEmployeeRatePercent < 0 || req.SssEmployeeRatePercent > 50 ||
                req.SssEmployerRatePercent < 0 || req.SssEmployerRatePercent > 50 ||
                req.PhilHealthTotalRatePercent < 0 || req.PhilHealthTotalRatePercent > 50 ||
                req.PagIbigEmployeeRatePercent < 0 || req.PagIbigEmployeeRatePercent > 50 ||
                req.PagIbigEmployerRatePercent < 0 || req.PagIbigEmployerRatePercent > 50)
                throw new BusinessRuleException("Contribution rate percentages must be between 0% and 50%.");

            if (req.SssMaxSalaryCredit < req.SssMinSalaryCredit || req.PhilHealthCeiling < req.PhilHealthFloor)
                throw new BusinessRuleException("Salary ceiling cannot be less than floor/minimum salary credit.");

            var cfg = new PayrollContributionConfig
            {
                EffectiveFrom = req.EffectiveFrom == default ? DateTime.UtcNow : req.EffectiveFrom.ToUniversalTime(),
                IsActive = true,
                SssEmployeeRatePercent = Math.Round(req.SssEmployeeRatePercent, 2),
                SssEmployerRatePercent = Math.Round(req.SssEmployerRatePercent, 2),
                SssMinSalaryCredit = Math.Round(req.SssMinSalaryCredit, 2),
                SssMaxSalaryCredit = Math.Round(req.SssMaxSalaryCredit, 2),
                SssEcMonthlyAmount = Math.Round(req.SssEcMonthlyAmount, 2),
                PhilHealthTotalRatePercent = Math.Round(req.PhilHealthTotalRatePercent, 2),
                PhilHealthFloor = Math.Round(req.PhilHealthFloor, 2),
                PhilHealthCeiling = Math.Round(req.PhilHealthCeiling, 2),
                PagIbigEmployeeRatePercent = Math.Round(req.PagIbigEmployeeRatePercent, 2),
                PagIbigEmployerRatePercent = Math.Round(req.PagIbigEmployerRatePercent, 2),
                PagIbigSalaryCap = Math.Round(req.PagIbigSalaryCap, 2),
                MonthlyTaxExemptThreshold = Math.Round(req.MonthlyTaxExemptThreshold, 2),
                UpdatedBy = actor.Name,
                CreatedAt = DateTime.UtcNow,
                Notes = req.Notes?.Trim()
            };

            _db.PayrollContributionConfigs.Add(cfg);
            AuditTrailService.Record(_db, actor, "Payroll Contribution Config Updated", "PayrollContributionConfig", "NEW",
                $"Effective {cfg.EffectiveFrom:yyyy-MM-dd} • SSS {cfg.SssEmployeeRatePercent}/{cfg.SssEmployerRatePercent}% • PH {cfg.PhilHealthTotalRatePercent}% • PI {cfg.PagIbigEmployeeRatePercent}%",
                module: "Payroll", newValues: AuditTrailService.Snapshot(cfg));
            await _db.SaveChangesAsync();
            return cfg;
        }

        // ------------------------------------------------------------------ LOANS

        public Task<List<EmployeeLoan>> GetLoansAsync(int? employeeId = null, int? branchId = null)
        {
            var q = _db.EmployeeLoans.AsNoTracking().AsQueryable();
            if (employeeId.HasValue) q = q.Where(l => l.EmployeeId == employeeId.Value);
            if (branchId.HasValue)
            {
                q = from l in q
                    join e in _db.Employees.AsNoTracking() on l.EmployeeId equals e.EmployeeId
                    where e.BranchId == branchId.Value
                    select l;
            }
            return q.OrderByDescending(l => l.GrantedDate).ThenByDescending(l => l.EmployeeLoanId).ToListAsync();
        }

        public async Task<EmployeeLoan> CreateLoanAsync(CreateEmployeeLoanDto req, Actor actor)
        {
            if (req.PrincipalAmount <= 0 || req.InstallmentAmount <= 0)
                throw new BusinessRuleException("Principal and installment amounts must be greater than zero.");
            if (req.InstallmentAmount > req.PrincipalAmount)
                throw new BusinessRuleException("Installment amount cannot exceed principal amount.");

            var emp = await _db.Employees.FirstOrDefaultAsync(e => e.EmployeeId == req.EmployeeId)
                ?? throw BusinessRuleException.NotFound("Employee not found.");
            if (!emp.IsActive)
                throw new BusinessRuleException($"Cannot grant loan to inactive employee '{emp.FullName}'.");

            var loan = new EmployeeLoan
            {
                LoanNumber = "TMP-" + Guid.NewGuid().ToString("N")[..18],
                EmployeeId = emp.EmployeeId,
                EmployeeName = emp.FullName,
                LoanType = string.IsNullOrWhiteSpace(req.LoanType) ? "Cash Advance" : req.LoanType.Trim(),
                PrincipalAmount = Math.Round(req.PrincipalAmount, 2),
                RemainingBalance = Math.Round(req.PrincipalAmount, 2),
                InstallmentAmount = Math.Round(req.InstallmentAmount, 2),
                Status = "Active",
                GrantedDate = (req.GrantedDate ?? DateTime.UtcNow).ToUniversalTime(),
                Notes = req.Notes?.Trim()
            };

            _db.EmployeeLoans.Add(loan);
            await _db.SaveChangesAsync();
            loan.LoanNumber = $"LN-{loan.GrantedDate:yyyyMMdd}-{loan.EmployeeLoanId:D4}";
            AuditTrailService.Record(_db, actor, "Employee Loan Granted", "EmployeeLoan", loan.EmployeeLoanId.ToString(),
                $"{loan.LoanNumber} • {emp.FullName} • {loan.LoanType} ₱{loan.PrincipalAmount:N2} (₱{loan.InstallmentAmount:N2}/period)",
                module: "Payroll", transactionReference: loan.LoanNumber, branchId: emp.BranchId ?? actor.BranchId);
            await _db.SaveChangesAsync();
            return loan;
        }

        public async Task<EmployeeLoan> CancelLoanAsync(int loanId, Actor actor)
        {
            var loan = await _db.EmployeeLoans.FindAsync(loanId)
                ?? throw BusinessRuleException.NotFound("Employee loan not found.");
            if (loan.Status == "Paid")
                throw BusinessRuleException.Conflict("Fully paid loans cannot be cancelled.");
            loan.Status = "Cancelled";
            AuditTrailService.Record(_db, actor, "Employee Loan Cancelled", "EmployeeLoan", loan.EmployeeLoanId.ToString(),
                $"{loan.LoanNumber} • {loan.EmployeeName} • Remaining ₱{loan.RemainingBalance:N2}",
                module: "Payroll", transactionReference: loan.LoanNumber);
            await _db.SaveChangesAsync();
            return loan;
        }

        // ------------------------------------------------------------------ STAGE 1: COMPUTE

        public async Task<PayrollPeriod> CreateAndComputePeriodAsync(
            DateTime startDate, DateTime endDate, Actor actor,
            string payFrequency = "Biweekly", int? branchId = null)
        {
            var start = startDate.Date;
            var end = endDate.Date;
            if (end < start)
                throw new BusinessRuleException("End date cannot be earlier than start date.");

            string freq = string.IsNullOrWhiteSpace(payFrequency) ? "Biweekly" : payFrequency.Trim();
            int spanDays = (end - start).Days + 1;
            if (freq == "Biweekly" && spanDays != 14)
                throw new BusinessRuleException("Payroll periods must be biweekly (14 calendar days: End Date must be 13 days after Start Date).");
            if (freq == "SemiMonthly" && (spanDays < 13 || spanDays > 16))
                throw new BusinessRuleException("Semi-monthly payroll periods must span 13 to 16 days.");
            if (freq == "Monthly" && (spanDays < 28 || spanDays > 31))
                throw new BusinessRuleException("Monthly payroll periods must span 28 to 31 days.");

            int? effectiveBranchId = branchId;
            string? branchName = null;
            if (effectiveBranchId.HasValue)
            {
                branchName = await _db.Branches.Where(b => b.BranchId == effectiveBranchId.Value)
                    .Select(b => b.BranchName).FirstOrDefaultAsync();
                if (branchName == null)
                    throw BusinessRuleException.NotFound($"Branch #{effectiveBranchId.Value} not found.");
            }

            string code = effectiveBranchId.HasValue
                ? $"PAY-B{effectiveBranchId.Value}-{start:yyyyMMdd}-{end:MMdd}"
                : $"PAY-{start:yyyyMMdd}-{end:MMdd}";
            if (await _db.PayrollPeriods.AnyAsync(p => p.PeriodCode == code))
                throw BusinessRuleException.Conflict($"Payroll period '{code}' already exists.");

            bool overlaps = await _db.PayrollPeriods.AnyAsync(p =>
                p.Status != PayrollStatus.Rejected &&
                start <= p.EndDate.Date && end >= p.StartDate.Date &&
                (effectiveBranchId.HasValue
                    ? (p.BranchId == effectiveBranchId.Value || p.BranchId == null)
                    : true));
            if (overlaps)
            {
                string scopeMsg = effectiveBranchId.HasValue
                    ? $"Branch '{branchName}' already has an overlapping or company-wide payroll period for {start:yyyy-MM-dd} to {end:yyyy-MM-dd}."
                    : $"A payroll period already exists between {start:yyyy-MM-dd} and {end:yyyy-MM-dd}. Choose a specific branch or 'All Active Branches (Per-Branch)' instead.";
                throw BusinessRuleException.Conflict(scopeMsg);
            }

            var empQuery = _db.Employees.Where(e => e.IsActive);
            if (effectiveBranchId.HasValue)
                empQuery = empQuery.Where(e => e.BranchId == effectiveBranchId.Value);

            var employees = await empQuery.OrderBy(e => e.FullName).ToListAsync();
            if (employees.Count == 0)
                throw new BusinessRuleException(effectiveBranchId.HasValue
                    ? $"No active employees assigned to branch '{branchName}' to compute payroll."
                    : "No active employees found to compute payroll.");

            var attendance = await _db.AttendanceRecords.AsNoTracking()
                .Where(a => a.WorkDate >= start && a.WorkDate <= end)
                .ToListAsync();

            var activeLoans = await _db.EmployeeLoans.AsNoTracking()
                .Where(l => l.Status == "Active" && l.RemainingBalance > 0)
                .OrderBy(l => l.GrantedDate)
                .ToListAsync();

            var cfg = await GetEffectiveContributionConfigAsync(end.AddHours(12));

            decimal periodMonthsFactor = freq switch
            {
                "Monthly" => 1m,
                "SemiMonthly" => 0.5m,
                _ => 12m / 26m
            };

            var period = new PayrollPeriod
            {
                PeriodCode = code,
                PayFrequency = freq,
                StartDate = start,
                EndDate = end,
                Status = PayrollStatus.Computed,
                BranchId = effectiveBranchId,
                BranchName = branchName,
                ComputedByUserId = actor.UserId,
                ComputedBy = actor.Name,
                CreatedAt = DateTime.UtcNow
            };

            string ratesNote = $"SSS {cfg.SssEmployeeRatePercent:0.##}%/{cfg.SssEmployerRatePercent:0.##}% | PH {cfg.PhilHealthTotalRatePercent:0.##}% | PI {cfg.PagIbigEmployeeRatePercent:0.##}% | Exempt ₱{cfg.MonthlyTaxExemptThreshold:N0}";

            foreach (var emp in employees)
            {
                var empAtt = attendance.Where(a => a.EmployeeId == emp.EmployeeId).ToList();
                decimal paidLeaveDays = empAtt.Count(a =>
                    (a.Status == "On Leave" || a.Status == "Leave") &&
                    (a.Notes == null || !a.Notes.Contains("Unpaid", StringComparison.OrdinalIgnoreCase)));

                decimal daysWorked = empAtt.Count(a => a.Status == "Present")
                    + empAtt.Count(a => a.Status == "Half-Day") * 0.5m
                    + paidLeaveDays;

                decimal defaultWorkdays = freq == "Monthly" ? 22m : (freq == "SemiMonthly" ? 11m : 10m);
                if (empAtt.Count == 0)
                    daysWorked = defaultWorkdays;

                decimal otHours = empAtt.Sum(a => a.OvertimeHours);

                decimal dailyRate = emp.BasicSalary / 22m;
                decimal hourlyRate = dailyRate / 8m;
                decimal otPay = Math.Round(otHours * hourlyRate * 1.25m, 2, MidpointRounding.AwayFromZero);
                decimal fullPeriodBasic = Math.Round(emp.BasicSalary * periodMonthsFactor, 2, MidpointRounding.AwayFromZero);
                decimal basicForPeriod = empAtt.Count == 0
                    ? fullPeriodBasic
                    : Math.Round(daysWorked * dailyRate, 2, MidpointRounding.AwayFromZero);

                decimal allowances = empAtt.Count > 0 && daysWorked <= 0m
                    ? 0m
                    : Math.Round(emp.DefaultAllowance * (freq == "Monthly" ? 2m : 1m), 2, MidpointRounding.AwayFromZero);
                decimal gross = basicForPeriod + allowances + otPay;

                decimal sssEe = 0m, sssEr = 0m, ecEr = 0m, phEe = 0m, phEr = 0m, piEe = 0m, piEr = 0m;
                decimal wht = 0m, loanDed = 0m, otherDed = 0m;

                if (gross > 0m)
                {
                    decimal earnedRatio = fullPeriodBasic > 0 ? Math.Min(1.0m, basicForPeriod / fullPeriodBasic) : 1.0m;
                    decimal monthlySalaryBase = emp.BasicSalary;

                    decimal sssCredit = Math.Clamp(monthlySalaryBase, cfg.SssMinSalaryCredit, cfg.SssMaxSalaryCredit);
                    sssEe = Math.Round(sssCredit * (cfg.SssEmployeeRatePercent / 100m) * periodMonthsFactor * earnedRatio, 2, MidpointRounding.AwayFromZero);
                    sssEr = Math.Round(sssCredit * (cfg.SssEmployerRatePercent / 100m) * periodMonthsFactor * earnedRatio, 2, MidpointRounding.AwayFromZero);
                    ecEr = Math.Round(cfg.SssEcMonthlyAmount * periodMonthsFactor * earnedRatio, 2, MidpointRounding.AwayFromZero);

                    decimal phCredit = Math.Clamp(monthlySalaryBase, cfg.PhilHealthFloor, cfg.PhilHealthCeiling);
                    decimal phHalfRate = (cfg.PhilHealthTotalRatePercent / 2m) / 100m;
                    phEe = Math.Round(phCredit * phHalfRate * periodMonthsFactor * earnedRatio, 2, MidpointRounding.AwayFromZero);
                    phEr = phEe;

                    decimal piCredit = Math.Min(monthlySalaryBase, cfg.PagIbigSalaryCap);
                    piEe = Math.Round(piCredit * (cfg.PagIbigEmployeeRatePercent / 100m) * periodMonthsFactor * earnedRatio, 2, MidpointRounding.AwayFromZero);
                    piEr = Math.Round(piCredit * (cfg.PagIbigEmployerRatePercent / 100m) * periodMonthsFactor * earnedRatio, 2, MidpointRounding.AwayFromZero);

                    decimal totalEeStat = sssEe + phEe + piEe;
                    decimal taxablePeriod = Math.Max(0m, gross - totalEeStat);
                    decimal monthlyTaxable = periodMonthsFactor > 0 ? taxablePeriod / periodMonthsFactor : taxablePeriod;
                    decimal monthlyTax = ComputeTrainMonthlyWithholdingTax(monthlyTaxable, cfg.MonthlyTaxExemptThreshold);
                    wht = Math.Round(monthlyTax * periodMonthsFactor, 2, MidpointRounding.AwayFromZero);

                    otherDed = Math.Round(emp.DefaultDeduction, 2, MidpointRounding.AwayFromZero);
                    decimal plannedLoans = activeLoans
                        .Where(l => l.EmployeeId == emp.EmployeeId)
                        .Sum(l => Math.Min(l.InstallmentAmount, l.RemainingBalance));

                    decimal maxAvailableAfterMandatory = Math.Max(0m, gross - totalEeStat - wht - otherDed);
                    loanDed = Math.Round(Math.Min(plannedLoans, maxAvailableAfterMandatory), 2, MidpointRounding.AwayFromZero);
                }

                decimal totalEeContrib = sssEe + phEe + piEe;
                decimal totalErContrib = sssEr + ecEr + phEr + piEr;
                decimal totalDeductions = totalEeContrib + wht + loanDed + otherDed;
                decimal net = Math.Max(0m, gross - totalDeductions);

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
                    SssEmployee = sssEe,
                    SssEmployer = sssEr,
                    EcEmployer = ecEr,
                    PhilHealthEmployee = phEe,
                    PhilHealthEmployer = phEr,
                    PagIbigEmployee = piEe,
                    PagIbigEmployer = piEr,
                    WithholdingTax = wht,
                    LoanDeductions = loanDed,
                    OtherDeductions = otherDed,
                    TotalEmployeeContributions = totalEeContrib,
                    TotalEmployerContributions = totalErContrib,
                    Deductions = totalDeductions,
                    GrossSalary = gross,
                    NetSalary = net,
                    AppliedRatesSummary = ratesNote,
                    Status = PayrollStatus.Computed
                });
            }

            period.TotalGross = period.Records.Sum(r => r.GrossSalary);
            period.TotalEmployeeContributions = period.Records.Sum(r => r.TotalEmployeeContributions);
            period.TotalEmployerContributions = period.Records.Sum(r => r.TotalEmployerContributions);
            period.TotalWithholdingTax = period.Records.Sum(r => r.WithholdingTax);
            period.TotalLoanDeductions = period.Records.Sum(r => r.LoanDeductions);
            period.TotalNet = period.Records.Sum(r => r.NetSalary);

            await using var tx = await _db.Database.BeginTransactionAsync();
            try
            {
                _db.PayrollPeriods.Add(period);
                await _db.SaveChangesAsync();
                AuditTrailService.Record(_db, actor, "Payroll Computed", "PayrollPeriod", period.PayrollPeriodId.ToString(),
                    $"{period.PeriodCode} • {period.Records.Count} employee(s) • Gross ₱{period.TotalGross:N2} • Net ₱{period.TotalNet:N2} • ER Cost ₱{period.TotalEmployerContributions:N2}",
                    module: "Payroll", transactionReference: period.PeriodCode, branchId: period.BranchId);
                await _db.SaveChangesAsync();
                await tx.CommitAsync();
                return period;
            }
            catch
            {
                try { await tx.RollbackAsync(); } catch { }
                _db.ChangeTracker.Clear();
                throw;
            }
        }

        public async Task<(List<PayrollPeriod> Periods, List<string> Skipped, string Message)> CreateAndComputeAllBranchesAsync(
            DateTime startDate, DateTime endDate, Actor actor, string payFrequency = "Biweekly")
        {
            var start = startDate.Date;
            var end = endDate.Date;
            if (end < start)
                throw new BusinessRuleException("End date cannot be earlier than start date.");

            var branches = await _db.Branches.AsNoTracking()
                .Where(b => b.IsActive)
                .OrderByDescending(b => b.IsHeadOffice)
                .ThenBy(b => b.BranchId)
                .ToListAsync();
            if (branches.Count == 0)
                throw new BusinessRuleException("No active branches found.");

            var created = new List<PayrollPeriod>();
            var skipped = new List<string>();
            foreach (var br in branches)
            {
                try
                {
                    var p = await CreateAndComputePeriodAsync(start, end, actor, payFrequency, br.BranchId);
                    created.Add(p);
                }
                catch (BusinessRuleException ex)
                {
                    skipped.Add($"{br.BranchCode} ({br.BranchName}): {ex.Message}");
                }
            }

            if (created.Count == 0)
                throw BusinessRuleException.Conflict(string.Join("\n", skipped));

            string msg = skipped.Count == 0
                ? $"Computed {created.Count} branch payroll run(s): {string.Join(", ", created.Select(p => p.BranchName ?? p.PeriodCode))}."
                : $"Computed {created.Count} branch payroll run(s). Skipped {skipped.Count}:\n• " + string.Join("\n• ", skipped);
            return (created, skipped, msg);
        }

        // ------------------------------------------------------------------ 3-STAGE WORKFLOW

        public async Task<PayrollPeriod> SubmitForApprovalAsync(int periodId, Actor actor)
        {
            await using var tx = await _db.Database.BeginTransactionAsync();
            var period = await _db.PayrollPeriods.Include(p => p.Records)
                .FirstOrDefaultAsync(p => p.PayrollPeriodId == periodId)
                ?? throw BusinessRuleException.NotFound("Payroll period not found.");

            if (period.Status != PayrollStatus.Computed && period.Status != PayrollStatus.Draft && period.Status != PayrollStatus.Returned)
                throw BusinessRuleException.Conflict($"Only Computed, Draft, or Returned payroll periods can be submitted (current: {period.Status}).");

            string oldStatus = period.Status;
            period.Status = PayrollStatus.PendingAdminApproval;
            period.SubmittedAt = DateTime.UtcNow;
            period.SubmittedByUserId = actor.UserId;
            period.SubmittedBy = actor.Name;
            foreach (var r in period.Records) r.Status = PayrollStatus.PendingAdminApproval;

            await _approvals.EnsureSubmittedAsync(
                _db, "Payroll", "PayrollPeriod", period.PayrollPeriodId.ToString(), period.PeriodCode,
                $"Payroll {period.PeriodCode} • {period.Records.Count} emp • Net ₱{period.TotalNet:#,##0.00}",
                actor, totalStages: 2, responsibleRole: "Administrator",
                dueAt: DateTime.UtcNow.AddHours(48), branchId: period.BranchId);

            AuditTrailService.Record(_db, actor, "Payroll Submitted for Approval", "PayrollPeriod", periodId.ToString(),
                $"{period.PeriodCode} • Net ₱{period.TotalNet:N2}", module: "Payroll",
                transactionReference: period.PeriodCode,
                oldValues: AuditTrailService.Snapshot(new { Status = oldStatus }),
                newValues: AuditTrailService.Snapshot(new { Status = period.Status }),
                branchId: period.BranchId);

            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return period;
        }

        public async Task<PayrollPeriod> AdminReviewAsync(int periodId, string decisionAction, string? remarks, Actor actor)
        {
            string act = string.IsNullOrWhiteSpace(decisionAction) ? "Approve" : decisionAction.Trim();
            if ((act.Equals("Reject", StringComparison.OrdinalIgnoreCase) || act.Equals("Return", StringComparison.OrdinalIgnoreCase)) &&
                string.IsNullOrWhiteSpace(remarks))
                throw new BusinessRuleException($"Remarks are required when returning or rejecting a payroll period.");

            await using var tx = await _db.Database.BeginTransactionAsync();
            var period = await _db.PayrollPeriods.Include(p => p.Records)
                .FirstOrDefaultAsync(p => p.PayrollPeriodId == periodId)
                ?? throw BusinessRuleException.NotFound("Payroll period not found.");

            if (period.Status != PayrollStatus.PendingAdminApproval &&
                period.Status != PayrollStatus.Computed &&
                period.Status != PayrollStatus.Draft)
                throw BusinessRuleException.Conflict($"Payroll period '{period.PeriodCode}' is not awaiting Admin approval (current: {period.Status}).");

            string prevStatus = period.Status;
            string approvalStatus;
            string? nextRole = null;
            int? nextStage = null;

            if (act.Equals("Approve", StringComparison.OrdinalIgnoreCase))
            {
                period.Status = PayrollStatus.PendingFinanceRelease;
                period.ApprovedAt = DateTime.UtcNow;
                period.ApprovedByUserId = actor.UserId;
                period.ApprovedBy = actor.Name;
                approvalStatus = ApprovalStatuses.UnderReview;
                nextRole = "Finance Manager";
                nextStage = 2;
            }
            else if (act.Equals("Return", StringComparison.OrdinalIgnoreCase))
            {
                period.Status = PayrollStatus.Returned;
                period.ReturnedAt = DateTime.UtcNow;
                period.ReturnedBy = actor.Name;
                period.ReturnRemarks = remarks!.Trim();
                approvalStatus = ApprovalStatuses.ReturnedForCorrection;
            }
            else if (act.Equals("Reject", StringComparison.OrdinalIgnoreCase))
            {
                period.Status = PayrollStatus.Rejected;
                period.RejectedAt = DateTime.UtcNow;
                period.RejectedBy = actor.Name;
                period.RejectionReason = remarks!.Trim();
                approvalStatus = ApprovalStatuses.Rejected;
            }
            else
            {
                throw new BusinessRuleException("Action must be Approve, Return, or Reject.");
            }

            foreach (var r in period.Records) r.Status = period.Status;

            int totalStages = 2;
            await _approvals.RecordDecisionAsync(
                _db, "Payroll", "PayrollPeriod", period.PayrollPeriodId.ToString(), period.PeriodCode,
                $"Payroll {period.PeriodCode} • Net ₱{period.TotalNet:#,##0.00}",
                act, remarks, actor,
                requireRemarksOnRejectOrReturn: true,
                enforceSeparateUser: false,
                requestedByUserIdFallback: period.SubmittedByUserId ?? period.ComputedByUserId,
                requestedByNameFallback: period.SubmittedBy ?? period.ComputedBy,
                submittedAtFallback: period.SubmittedAt ?? period.CreatedAt,
                totalStages: totalStages,
                nextStage: nextStage ?? 1,
                nextResponsibleRole: nextRole,
                explicitNewStatus: approvalStatus,
                branchId: period.BranchId);

            AuditTrailService.Record(_db, actor, $"Payroll Admin {act}", "PayrollPeriod", periodId.ToString(),
                $"{period.PeriodCode} • {prevStatus} -> {period.Status}", module: "Payroll",
                transactionReference: period.PeriodCode,
                oldValues: AuditTrailService.Snapshot(new { Status = prevStatus }),
                newValues: AuditTrailService.Snapshot(new { Status = period.Status, Remarks = remarks }),
                reason: remarks, branchId: period.BranchId);

            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return period;
        }

        public async Task<PayrollPeriod> ReleasePeriodAsync(int periodId, ReleasePayrollDto req, Actor actor)
        {
            if (string.IsNullOrWhiteSpace(req.ReleaseReference))
                throw new BusinessRuleException("A payment release reference number is required.");

            await using var tx = await _db.Database.BeginTransactionAsync();
            var period = await _db.PayrollPeriods.Include(p => p.Records)
                .FirstOrDefaultAsync(p => p.PayrollPeriodId == periodId)
                ?? throw BusinessRuleException.NotFound("Payroll period not found.");

            if (period.Status == PayrollStatus.Released || period.Status == PayrollStatus.Finalized)
                throw BusinessRuleException.Conflict($"Payroll period '{period.PeriodCode}' has already been released.");

            if (period.Status != PayrollStatus.PendingFinanceRelease && period.Status != PayrollStatus.Approved)
                throw BusinessRuleException.Conflict($"Payroll period must pass Administrator Approval (status: Pending Finance Release) before funds can be released (current: {period.Status}).");

            // Strict Separation of Duties: preparer/submitter cannot release their own payroll
            if ((!string.IsNullOrEmpty(period.ComputedByUserId) && period.ComputedByUserId == actor.UserId) ||
                (!string.IsNullOrEmpty(period.SubmittedByUserId) && period.SubmittedByUserId == actor.UserId))
            {
                throw new BusinessRuleException(
                    "Separation of duties: the user who prepared or submitted this payroll cannot also release funds. Have another Administrator or Finance-authorized Manager release it.",
                    403);
            }

            string prevStatus = period.Status;
            DateTime releaseDt = (req.ReleaseDate ?? DateTime.UtcNow).ToUniversalTime();

            period.Status = PayrollStatus.Released;
            period.ReleasedAt = releaseDt;
            period.ReleasedByUserId = actor.UserId;
            period.ReleasedBy = actor.Name;
            period.FinalizedAt = releaseDt;
            period.FinalizedBy = actor.Name;
            period.ReleasePaymentMethod = string.IsNullOrWhiteSpace(req.PaymentMethod) ? PaymentMethods.BankTransfer : req.PaymentMethod.Trim();
            period.ReleaseReference = req.ReleaseReference.Trim();
            period.ReleaseNotes = req.Notes?.Trim();

            foreach (var r in period.Records) r.Status = PayrollStatus.Released;

            // Apply scheduled loan payments against active employee loans
            var empIdsWithLoans = period.Records.Where(r => r.LoanDeductions > 0).Select(r => r.EmployeeId).ToList();
            if (empIdsWithLoans.Count > 0)
            {
                var loans = await _db.EmployeeLoans
                    .Where(l => empIdsWithLoans.Contains(l.EmployeeId) && l.Status == "Active" && l.RemainingBalance > 0)
                    .OrderBy(l => l.GrantedDate)
                    .ToListAsync();

                foreach (var rec in period.Records.Where(r => r.LoanDeductions > 0))
                {
                    decimal toApply = rec.LoanDeductions;
                    foreach (var loan in loans.Where(l => l.EmployeeId == rec.EmployeeId && l.RemainingBalance > 0))
                    {
                        if (toApply <= 0m) break;
                        decimal pay = Math.Min(toApply, loan.RemainingBalance);
                        loan.RemainingBalance -= pay;
                        toApply -= pay;
                        if (loan.RemainingBalance <= 0m)
                        {
                            loan.RemainingBalance = 0m;
                            loan.Status = "Paid";
                        }
                    }
                }
            }

            // Total company payroll expense = Gross Salaries + Employer Statutory Contributions
            decimal totalCompanyPayrollCost = Math.Round(period.TotalGross + period.TotalEmployerContributions, 2, MidpointRounding.AwayFromZero);

            _db.FinancialTransactions.Add(new FinancialTransaction
            {
                TransactionDate = releaseDt,
                TransactionType = FinancialTransactionTypes.Expense,
                Category = "Payroll & Salaries",
                Amount = totalCompanyPayrollCost,
                PaymentMethod = period.ReleasePaymentMethod,
                SourceType = SourcePayroll,
                SourceId = period.PayrollPeriodId,
                Reference = period.ReleaseReference,
                Description = $"Released payroll {period.PeriodCode} ({period.Records.Count} employees • Gross ₱{period.TotalGross:N2} + ER Contrib ₱{period.TotalEmployerContributions:N2})",
                BranchId = period.BranchId,
                CreatedByUserId = actor.UserId,
                CreatedBy = actor.Name
            });

            await _approvals.RecordDecisionAsync(
                _db, "Payroll", "PayrollPeriod", period.PayrollPeriodId.ToString(), period.PeriodCode,
                $"Payroll {period.PeriodCode} • Released ₱{totalCompanyPayrollCost:#,##0.00}",
                "Approve", $"Ref: {period.ReleaseReference} ({period.ReleasePaymentMethod}) {req.Notes}".Trim(), actor,
                requireRemarksOnRejectOrReturn: false,
                enforceSeparateUser: true,
                requestedByUserIdFallback: period.SubmittedByUserId ?? period.ComputedByUserId,
                requestedByNameFallback: period.SubmittedBy ?? period.ComputedBy,
                submittedAtFallback: period.SubmittedAt ?? period.CreatedAt,
                totalStages: 2,
                nextStage: 2,
                explicitNewStatus: ApprovalStatuses.Completed,
                branchId: period.BranchId);

            AuditTrailService.Record(_db, actor, "Payroll Released", "PayrollPeriod", periodId.ToString(),
                $"{period.PeriodCode} • Net ₱{period.TotalNet:N2} • Total Company Cost ₱{totalCompanyPayrollCost:N2} • Ref {period.ReleaseReference}",
                module: "Payroll", transactionReference: period.PeriodCode,
                oldValues: AuditTrailService.Snapshot(new { Status = prevStatus }),
                newValues: AuditTrailService.Snapshot(new { Status = PayrollStatus.Released, period.ReleaseReference, period.ReleasePaymentMethod, totalCompanyPayrollCost }),
                branchId: period.BranchId);

            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return period;
        }

        public async Task DeleteUnreleasedPeriodAsync(int periodId, Actor actor)
        {
            var period = await _db.PayrollPeriods.FirstOrDefaultAsync(p => p.PayrollPeriodId == periodId)
                ?? throw BusinessRuleException.NotFound("Payroll period not found.");

            if (period.Status == PayrollStatus.PendingFinanceRelease ||
                period.Status == PayrollStatus.Approved ||
                period.Status == PayrollStatus.Released ||
                period.Status == PayrollStatus.Finalized)
                throw BusinessRuleException.Conflict($"Cannot delete payroll period '{period.PeriodCode}' once approved or released (current: {period.Status}).");

            AuditTrailService.Record(_db, actor, "Payroll Period Deleted", "PayrollPeriod", periodId.ToString(),
                $"Deleted unreleased payroll {period.PeriodCode} (was {period.Status})",
                module: "Payroll", transactionReference: period.PeriodCode, branchId: period.BranchId);

            _db.PayrollPeriods.Remove(period);
            await _db.SaveChangesAsync();
        }

        // Legacy wrappers preserved cleanly for compatibility
        public Task<PayrollPeriod> ApprovePeriodAsync(int periodId, Actor actor) =>
            AdminReviewAsync(periodId, "Approve", "Administrator approval", actor);

        public Task<PayrollPeriod> FinalizePeriodAsync(int periodId, Actor actor) =>
            ReleasePeriodAsync(periodId, new ReleasePayrollDto
            {
                PaymentMethod = PaymentMethods.BankTransfer,
                ReleaseReference = $"REL-{DateTime.UtcNow:yyyyMMdd}-{periodId:D4}",
                Notes = "Released via payroll finalization"
            }, actor);

        // ------------------------------------------------------------------ REMITTANCE & PAYSLIPS

        public async Task<object> GetRemittanceSummaryAsync(DateTime? fromUtc, DateTime? toUtc, int? branchId = null)
        {
            var q = _db.PayrollPeriods.AsNoTracking()
                .Include(p => p.Records)
                .Where(p => p.Status == PayrollStatus.Released || p.Status == PayrollStatus.Finalized || p.Status == PayrollStatus.PendingFinanceRelease);

            if (fromUtc.HasValue) q = q.Where(p => p.EndDate >= fromUtc.Value.Date);
            if (toUtc.HasValue) q = q.Where(p => p.StartDate <= toUtc.Value.Date);
            if (branchId.HasValue) q = q.Where(p => p.BranchId == branchId.Value);

            var periods = await q.OrderByDescending(p => p.EndDate).ToListAsync();
            var empLookup = await _db.Employees.AsNoTracking()
                .ToDictionaryAsync(e => e.EmployeeId, e => new { e.SssNumber, e.PhilHealthNumber, e.PagIbigNumber, e.TinNumber });

            var lines = periods.SelectMany(p => p.Records.Select(r =>
            {
                empLookup.TryGetValue(r.EmployeeId, out var ids);
                return new
                {
                    p.PayrollPeriodId,
                    p.PeriodCode,
                    p.EndDate,
                    p.Status,
                    r.EmployeeId,
                    r.EmployeeCode,
                    r.EmployeeName,
                    SssNumber = ids?.SssNumber ?? "—",
                    PhilHealthNumber = ids?.PhilHealthNumber ?? "—",
                    PagIbigNumber = ids?.PagIbigNumber ?? "—",
                    TinNumber = ids?.TinNumber ?? "—",
                    r.GrossSalary,
                    r.SssEmployee,
                    r.SssEmployer,
                    r.EcEmployer,
                    SssTotal = r.SssEmployee + r.SssEmployer + r.EcEmployer,
                    r.PhilHealthEmployee,
                    r.PhilHealthEmployer,
                    PhilHealthTotal = r.PhilHealthEmployee + r.PhilHealthEmployer,
                    r.PagIbigEmployee,
                    r.PagIbigEmployer,
                    PagIbigTotal = r.PagIbigEmployee + r.PagIbigEmployer,
                    r.WithholdingTax,
                    r.LoanDeductions,
                    r.NetSalary
                };
            })).ToList();

            return new
            {
                PeriodCount = periods.Count,
                TotalSssEmployee = lines.Sum(x => x.SssEmployee),
                TotalSssEmployer = lines.Sum(x => x.SssEmployer),
                TotalEcEmployer = lines.Sum(x => x.EcEmployer),
                TotalSssRemittance = lines.Sum(x => x.SssTotal),
                TotalPhilHealthEmployee = lines.Sum(x => x.PhilHealthEmployee),
                TotalPhilHealthEmployer = lines.Sum(x => x.PhilHealthEmployer),
                TotalPhilHealthRemittance = lines.Sum(x => x.PhilHealthTotal),
                TotalPagIbigEmployee = lines.Sum(x => x.PagIbigEmployee),
                TotalPagIbigEmployer = lines.Sum(x => x.PagIbigEmployer),
                TotalPagIbigRemittance = lines.Sum(x => x.PagIbigTotal),
                TotalWithholdingTax = lines.Sum(x => x.WithholdingTax),
                Lines = lines
            };
        }

        private static decimal ComputeTrainMonthlyWithholdingTax(decimal monthlyTaxable, decimal exemptThreshold)
        {
            if (monthlyTaxable <= exemptThreshold) return 0m;

            // PH TRAIN monthly withholding tax schedule starting from configurable tax-exempt threshold (default 20,833.33)
            if (monthlyTaxable <= 33333.33m)
                return Math.Round((monthlyTaxable - exemptThreshold) * 0.15m, 2, MidpointRounding.AwayFromZero);
            if (monthlyTaxable <= 66666.67m)
                return Math.Round(1875.00m + (monthlyTaxable - 33333.33m) * 0.20m, 2, MidpointRounding.AwayFromZero);
            if (monthlyTaxable <= 166666.67m)
                return Math.Round(8541.80m + (monthlyTaxable - 66666.67m) * 0.25m, 2, MidpointRounding.AwayFromZero);
            if (monthlyTaxable <= 666666.67m)
                return Math.Round(33541.80m + (monthlyTaxable - 166666.67m) * 0.30m, 2, MidpointRounding.AwayFromZero);

            return Math.Round(183541.80m + (monthlyTaxable - 666666.67m) * 0.35m, 2, MidpointRounding.AwayFromZero);
        }
    }
}


