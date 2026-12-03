using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Polarity.api.Security;
using Polarity.domain.entities;
using Polarity.infrastructure.services;

namespace Polarity.api.Controllers
{
    public record CreatePayrollPeriodRequest(DateTime StartDate, DateTime EndDate);

    [ApiController]
    [Route("tenant/{companyId:int}/payroll")]
    [Authorize(Policy = Policies.TenantAccess)]
    [Authorize(Policy = Policies.ManagerOrAbove)]
    [RequiresModule(ErpModules.Payroll)]
    public class PayrollController : ControllerBase
    {
        private readonly ITenantDbContextFactory _factory;

        public PayrollController(ITenantDbContextFactory factory)
        {
            _factory = factory;
        }

        [HttpGet("periods")]
        public async Task<IActionResult> GetPeriods(int companyId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await db.PayrollPeriods.AsNoTracking().Include(p => p.Records)
                .OrderByDescending(p => p.StartDate).ToListAsync());
        }

        [HttpPost("periods")]
        public async Task<IActionResult> ComputePeriod(int companyId, [FromBody] CreatePayrollPeriodRequest req)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var period = await new PayrollService(db).CreateAndComputePeriodAsync(req.StartDate, req.EndDate, User.ToActor());
            return Created($"/tenant/{companyId}/payroll/periods/{period.PayrollPeriodId}", period);
        }

        [HttpPost("periods/{periodId:int}/approve")]
        public async Task<IActionResult> ApprovePeriod(int companyId, int periodId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new PayrollService(db).ApprovePeriodAsync(periodId, User.ToActor()));
        }

        [HttpPost("periods/{periodId:int}/finalize")]
        public async Task<IActionResult> FinalizePeriod(int companyId, int periodId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new PayrollService(db).FinalizePeriodAsync(periodId, User.ToActor()));
        }

        [HttpGet("attendance")]
        public async Task<IActionResult> GetAttendance(int companyId, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var q = db.AttendanceRecords.AsNoTracking().AsQueryable();
            if (from.HasValue) q = q.Where(a => a.WorkDate >= from.Value.Date);
            if (to.HasValue) q = q.Where(a => a.WorkDate <= to.Value.Date);
            return Ok(await q.OrderByDescending(a => a.WorkDate).Take(500).ToListAsync());
        }

        [HttpPost("attendance")]
        public async Task<IActionResult> LogAttendance(int companyId, [FromBody] AttendanceRecord rec)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var emp = await db.Employees.FindAsync(rec.EmployeeId)
                ?? throw BusinessRuleException.NotFound("Employee not found.");

            var date = rec.WorkDate.Date;
            var existing = await db.AttendanceRecords.FirstOrDefaultAsync(a => a.EmployeeId == rec.EmployeeId && a.WorkDate == date);
            if (existing != null)
            {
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
    }
}

