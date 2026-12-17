using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Polarity.api.Security;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.infrastructure.data;
using Polarity.infrastructure.services;

namespace Polarity.api.Controllers
{
    public record CreatePayrollPeriodRequest(DateTime StartDate, DateTime EndDate, string PayFrequency = "Biweekly", int? BranchId = null);
    public record PayrollReviewRequest(string Action, string? Remarks);

    [ApiController]
    [Route("tenant/{companyId:int}/payroll")]
    [Authorize(Policy = Policies.TenantAccess)]
    [RequiresModule(ErpModules.Payroll)]
    public class PayrollController : ControllerBase
    {
        private readonly ITenantDbContextFactory _factory;
        private readonly MasterErpDbContext _masterDb;
        private readonly ApprovalService _approvals;

        public PayrollController(
            ITenantDbContextFactory factory,
            MasterErpDbContext masterDb,
            ApprovalService approvals)
        {
            _factory = factory;
            _masterDb = masterDb;
            _approvals = approvals;
        }

        [HttpGet("periods")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> GetPeriods(int companyId, [FromQuery] int? branchId = null)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var q = db.PayrollPeriods.AsNoTracking().Include(p => p.Records).AsQueryable();
            if (branchId.HasValue) q = q.Where(p => p.BranchId == branchId.Value);
            return Ok(await q
                .OrderByDescending(p => p.StartDate)
                .ThenBy(p => p.BranchId ?? 0)
                .ThenByDescending(p => p.PayrollPeriodId)
                .ToListAsync());
        }

        [HttpPost("periods")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> ComputePeriod(int companyId, [FromBody] CreatePayrollPeriodRequest req)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var period = await new PayrollService(db, _approvals).CreateAndComputePeriodAsync(
                req.StartDate, req.EndDate, User.ToActor(), req.PayFrequency, req.BranchId);
            return Created($"/tenant/{companyId}/payroll/periods/{period.PayrollPeriodId}", period);
        }

        [HttpPost("periods/compute-all-branches")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        [RequiresModule(ErpModules.Branches)]
        public async Task<IActionResult> ComputeAllBranchPeriods(int companyId, [FromBody] CreatePayrollPeriodRequest req)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var (periods, skipped, message) = await new PayrollService(db, _approvals)
                .CreateAndComputeAllBranchesAsync(req.StartDate, req.EndDate, User.ToActor(), req.PayFrequency);
            return Ok(new { Periods = periods, periods.Count, Skipped = skipped, Message = message });
        }

        [HttpPost("periods/{periodId:int}/submit")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> SubmitForApproval(int companyId, int periodId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new PayrollService(db, _approvals).SubmitForApprovalAsync(periodId, User.ToActor()));
        }

        [HttpPost("periods/{periodId:int}/admin-review")]
        [Authorize(Policy = Policies.AdminOrAbove)]
        public async Task<IActionResult> AdminReviewPeriod(int companyId, int periodId, [FromBody] PayrollReviewRequest req)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new PayrollService(db, _approvals).AdminReviewAsync(periodId, req.Action, req.Remarks, User.ToActor()));
        }

        [HttpPost("periods/{periodId:int}/release")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> ReleasePeriod(int companyId, int periodId, [FromBody] ReleasePayrollDto req)
        {
            EnsureFinanceReleaseAuthorized();
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new PayrollService(db, _approvals).ReleasePeriodAsync(periodId, req, User.ToActor()));
        }

        [HttpPost("periods/{periodId:int}/approve")]
        [Authorize(Policy = Policies.AdminOrAbove)]
        public async Task<IActionResult> ApprovePeriod(int companyId, int periodId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new PayrollService(db, _approvals).ApprovePeriodAsync(periodId, User.ToActor()));
        }

        [HttpPost("periods/{periodId:int}/finalize")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> FinalizePeriod(int companyId, int periodId)
        {
            EnsureFinanceReleaseAuthorized();
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new PayrollService(db, _approvals).FinalizePeriodAsync(periodId, User.ToActor()));
        }

        [HttpDelete("periods/{periodId:int}")]
        [Authorize(Policy = Policies.AdminOrAbove)]
        public async Task<IActionResult> DeleteUnreleasedPeriod(int companyId, int periodId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            await new PayrollService(db, _approvals).DeleteUnreleasedPeriodAsync(periodId, User.ToActor());
            return NoContent();
        }

        [HttpGet("contribution-config")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> GetContributionConfig(int companyId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var active = await new PayrollService(db, _approvals).GetEffectiveContributionConfigAsync();
            var history = await db.PayrollContributionConfigs.AsNoTracking()
                .OrderByDescending(c => c.EffectiveFrom).ThenByDescending(c => c.PayrollContributionConfigId).ToListAsync();
            return Ok(new { active, history });
        }

        [HttpPut("contribution-config")]
        [Authorize(Policy = Policies.AdminOrAbove)]
        public async Task<IActionResult> SaveContributionConfig(int companyId, [FromBody] PayrollContributionConfig req)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new PayrollService(db, _approvals).SaveContributionConfigAsync(req, User.ToActor()));
        }

        [HttpGet("loans")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> GetLoans(int companyId, [FromQuery] int? employeeId, [FromQuery] int? branchId = null)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new PayrollService(db, _approvals).GetLoansAsync(employeeId, branchId));
        }

        [HttpPost("loans")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> CreateLoan(int companyId, [FromBody] CreateEmployeeLoanDto req)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var loan = await new PayrollService(db, _approvals).CreateLoanAsync(req, User.ToActor());
            return Created($"/tenant/{companyId}/payroll/loans/{loan.EmployeeLoanId}", loan);
        }

        [HttpPut("loans/{loanId:int}/cancel")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> CancelLoan(int companyId, int loanId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new PayrollService(db, _approvals).CancelLoanAsync(loanId, User.ToActor()));
        }

        [HttpGet("remittance-report")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> GetRemittanceReport(int companyId, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int? branchId = null)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new PayrollService(db, _approvals).GetRemittanceSummaryAsync(from?.ToUniversalTime(), to?.ToUniversalTime(), branchId));
        }

        [HttpGet("my-payslips")]
        [Authorize(Policy = Policies.AnyRole)]
        public async Task<IActionResult> GetMyPayslips(int companyId)
        {
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            var user = string.IsNullOrEmpty(userId) ? null : await _masterDb.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId);
            if (user?.EmployeeId == null)
                throw new BusinessRuleException("Your user account is not linked to an employee profile.");

            await using var db = await _factory.CreateAsync(companyId);
            var list = await (
                from r in db.PayrollRecords.AsNoTracking()
                join p in db.PayrollPeriods.AsNoTracking() on r.PayrollPeriodId equals p.PayrollPeriodId
                where r.EmployeeId == user.EmployeeId.Value &&
                      (p.Status == PayrollStatus.Released || p.Status == PayrollStatus.Finalized)
                orderby p.StartDate descending
                select new
                {
                    p.PayrollPeriodId,
                    p.PeriodCode,
                    p.PayFrequency,
                    p.StartDate,
                    p.EndDate,
                    p.ReleasedAt,
                    p.ReleaseReference,
                    r.PayrollRecordId,
                    r.EmployeeCode,
                    r.EmployeeName,
                    r.Position,
                    r.DaysWorked,
                    r.OvertimeHours,
                    r.BasicSalary,
                    r.Allowances,
                    r.OvertimePay,
                    r.GrossSalary,
                    r.SssEmployee,
                    r.PhilHealthEmployee,
                    r.PagIbigEmployee,
                    r.WithholdingTax,
                    r.LoanDeductions,
                    r.OtherDeductions,
                    r.Deductions,
                    r.NetSalary
                }).ToListAsync();
            return Ok(list);
        }

        [HttpGet("attendance")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> GetAttendance(int companyId, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int? branchId = null)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var q = db.AttendanceRecords.AsNoTracking().AsQueryable();
            if (from.HasValue) q = q.Where(a => a.WorkDate >= from.Value.Date);
            if (to.HasValue) q = q.Where(a => a.WorkDate <= to.Value.Date);
            if (branchId.HasValue)
            {
                q = from a in q
                    join e in db.Employees.AsNoTracking() on a.EmployeeId equals e.EmployeeId
                    where e.BranchId == branchId.Value
                    select a;
            }
            return Ok(await q.OrderByDescending(a => a.WorkDate).Take(500).ToListAsync());
        }

        [HttpPost("attendance")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> LogAttendance(int companyId, [FromBody] AttendanceRecord rec)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var emp = await db.Employees.FindAsync(rec.EmployeeId)
                ?? throw BusinessRuleException.NotFound("Employee not found.");

            var date = rec.WorkDate.Date;
            var existing = await db.AttendanceRecords.FirstOrDefaultAsync(a => a.EmployeeId == rec.EmployeeId && a.WorkDate == date);
            if (existing != null)
            {
                existing.EmployeeName = emp.FullName;
                existing.HoursWorked = rec.HoursWorked;
                existing.OvertimeHours = rec.OvertimeHours;
                existing.Status = rec.Status;
                existing.Notes = rec.Notes?.Trim();
            }
            else
            {
                existing = new AttendanceRecord
                {
                    EmployeeId = emp.EmployeeId,
                    EmployeeName = emp.FullName,
                    WorkDate = date,
                    HoursWorked = rec.HoursWorked,
                    OvertimeHours = rec.OvertimeHours,
                    Status = rec.Status,
                    Notes = rec.Notes?.Trim()
                };
                db.AttendanceRecords.Add(existing);
            }

            StockLedger.Audit(db, User.ToActor(), "Attendance Logged", "AttendanceRecord", emp.EmployeeId.ToString(),
                $"{emp.FullName} • {date:yyyy-MM-dd} • {rec.Status} ({rec.HoursWorked}h, OT {rec.OvertimeHours}h)");
            await db.SaveChangesAsync();
            return Ok(existing);
        }

        private void EnsureFinanceReleaseAuthorized()
        {
            bool isAdmin = User.IsInRole(Roles.Administrator) || User.IsInRole(Roles.SuperAdmin);
            bool hasFinanceClaim = User.HasClaim(c => c.Type == "CanReleaseFinance" && c.Value.Equals("true", StringComparison.OrdinalIgnoreCase));
            if (!isAdmin && !hasFinanceClaim)
                throw new BusinessRuleException("Finance Release permission (CanReleaseFinance) or Administrator role is required to release payroll.", 403);
        }
    }
}
