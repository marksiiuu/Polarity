using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Polarity.api.Security;
using Polarity.domain.entities;
using Polarity.infrastructure.data;
using Polarity.infrastructure.services;

namespace Polarity.api.Controllers
{
    [ApiController]
    [Route("tenant/{companyId:int}")]
    [Authorize(Policy = Policies.TenantAccess)]
    public class MyAttendanceController : ControllerBase
    {
        private static readonly SemaphoreSlim _provisionLock = new(1, 1);
        private readonly ITenantDbContextFactory _factory;
        private readonly MasterErpDbContext _masterDb;

        public MyAttendanceController(ITenantDbContextFactory factory, MasterErpDbContext masterDb)
        {
            _factory = factory;
            _masterDb = masterDb;
        }

        private async Task<Employee> ResolveEmployeeAsync(TenantErpDbContext db, int companyId)
        {
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            var user = !string.IsNullOrEmpty(userId)
                ? await _masterDb.Users.FirstOrDefaultAsync(u => u.Id == userId)
                : null;

            if (user?.EmployeeId != null)
            {
                var byId = await db.Employees.FirstOrDefaultAsync(e => e.EmployeeId == user.EmployeeId.Value);
                if (byId != null)
                {
                    if (!byId.IsActive)
                        throw new BusinessRuleException("Your employee profile is inactive or separated.", 403);
                    return byId;
                }
            }

            var email = User.FindFirst(ClaimTypes.Email)?.Value ?? user?.Email;
            if (!string.IsNullOrWhiteSpace(email))
            {
                var byEmail = await db.Employees.FirstOrDefaultAsync(e =>
                    e.EmailAddress != null && e.EmailAddress.ToLower() == email.Trim().ToLower());
                if (byEmail != null)
                {
                    if (user != null && user.EmployeeId != byEmail.EmployeeId)
                    {
                        user.EmployeeId = byEmail.EmployeeId;
                        await _masterDb.SaveChangesAsync();
                    }
                    return byEmail;
                }
            }

            var fullName = User.FindFirst("FullName")?.Value ?? user?.FullName;
            if (!string.IsNullOrWhiteSpace(fullName))
            {
                var byName = await db.Employees.FirstOrDefaultAsync(e =>
                    e.FullName.ToLower() == fullName.Trim().ToLower());
                if (byName != null)
                {
                    if (user != null && user.EmployeeId != byName.EmployeeId)
                    {
                        user.EmployeeId = byName.EmployeeId;
                        await _masterDb.SaveChangesAsync();
                    }
                    return byName;
                }
            }

            if (user == null)
                throw new BusinessRuleException("Unable to identify signed-in user.");

            await _provisionLock.WaitAsync();
            try
            {
                // Re-check inside lock in case a concurrent request already provisioned the profile
                var existingEmp = !string.IsNullOrWhiteSpace(user.Email)
                    ? await db.Employees.FirstOrDefaultAsync(e =>
                        e.EmailAddress != null && e.EmailAddress.ToLower() == user.Email.Trim().ToLower())
                    : null;
                if (existingEmp != null)
                {
                    if (user.EmployeeId != existingEmp.EmployeeId)
                    {
                        user.EmployeeId = existingEmp.EmployeeId;
                        await _masterDb.SaveChangesAsync();
                    }
                    return existingEmp;
                }

                string role = User.IsInRole(Roles.Administrator) ? "Administrator"
                    : User.IsInRole(Roles.Manager) ? "Manager"
                    : "Staff";

                string empCode = await CodeGeneratorService.NextCodeAsync(db, "Employee", "EMP");
                var created = new Employee
                {
                    EmployeeCode = empCode,
                    FullName = string.IsNullOrWhiteSpace(user.FullName) ? (user.Email ?? "Employee") : user.FullName.Trim(),
                    EmailAddress = user.Email?.Trim(),
                    Position = role,
                    EmploymentStatus = EmploymentStatus.Active,
                    DateHired = DateTime.UtcNow,
                    BasicSalary = 0m,
                    DefaultAllowance = 0m,
                    DefaultDeduction = 0m,
                    IsActive = true
                };
                db.Employees.Add(created);
                await db.SaveChangesAsync();

                user.EmployeeId = created.EmployeeId;
                await _masterDb.SaveChangesAsync();

                return created;
            }
            finally
            {
                _provisionLock.Release();
            }
        }

        private static DateTime GetLocalToday(int utcOffsetMinutes)
        {
            var offset = TimeSpan.FromMinutes(Math.Clamp(utcOffsetMinutes, -14 * 60, 14 * 60));
            return (DateTime.UtcNow + offset).Date;
        }

        [HttpGet("my-attendance")]
        public async Task<IActionResult> GetMyAttendance(int companyId, [FromQuery] int utcOffsetMinutes = 480)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var emp = await ResolveEmployeeAsync(db, companyId);
            var today = GetLocalToday(utcOffsetMinutes);

            var records = await db.AttendanceRecords.AsNoTracking()
                .Where(a => a.EmployeeId == emp.EmployeeId)
                .OrderByDescending(a => a.WorkDate)
                .Take(90)
                .ToListAsync();

            var todayRec = records.FirstOrDefault(r => r.WorkDate.Date == today);

            return Ok(new
            {
                emp.EmployeeId,
                EmployeeName = emp.FullName,
                TodayDate = today,
                HasTimedIn = todayRec?.TimeIn != null,
                HasTimedOut = todayRec?.TimeOut != null,
                TodayRecord = todayRec,
                Records = records
            });
        }

        [HttpPost("my-attendance/time-in")]
        public async Task<IActionResult> TimeIn(int companyId, [FromQuery] int utcOffsetMinutes = 480)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var emp = await ResolveEmployeeAsync(db, companyId);
            var today = GetLocalToday(utcOffsetMinutes);
            var now = DateTime.UtcNow;

            var existing = await db.AttendanceRecords
                .FirstOrDefaultAsync(a => a.EmployeeId == emp.EmployeeId && a.WorkDate == today);

            if (existing?.TimeIn != null)
                throw new BusinessRuleException("You have already timed in today.");

            if (existing == null)
            {
                existing = new AttendanceRecord
                {
                    EmployeeId = emp.EmployeeId,
                    EmployeeName = emp.FullName,
                    WorkDate = today,
                    TimeIn = now,
                    HoursWorked = 0m,
                    OvertimeHours = 0m,
                    Status = "Present",
                    Notes = "Daily Time In"
                };
                db.AttendanceRecords.Add(existing);
            }
            else
            {
                existing.EmployeeName = emp.FullName;
                existing.TimeIn = now;
                existing.Status = "Present";
            }

            StockLedger.Audit(db, User.ToActor(), "Time In", "AttendanceRecord", emp.EmployeeId.ToString(),
                $"{emp.FullName} • {today:yyyy-MM-dd}");
            await db.SaveChangesAsync();
            return Ok(existing);
        }

        [HttpPost("my-attendance/time-out")]
        public async Task<IActionResult> TimeOut(int companyId, [FromQuery] int utcOffsetMinutes = 480)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var emp = await ResolveEmployeeAsync(db, companyId);
            var today = GetLocalToday(utcOffsetMinutes);
            var now = DateTime.UtcNow;

            var existing = await db.AttendanceRecords
                .FirstOrDefaultAsync(a => a.EmployeeId == emp.EmployeeId && a.WorkDate == today);

            if (existing == null || existing.TimeIn == null)
                throw new BusinessRuleException("You must time in first before timing out.");
            if (existing.TimeOut != null)
                throw new BusinessRuleException("You have already timed out today.");

            existing.TimeOut = now;
            decimal totalHours = Math.Max(0m, Math.Round((decimal)(now - existing.TimeIn.Value).TotalHours, 2));
            existing.HoursWorked = totalHours;
            existing.OvertimeHours = Math.Max(0m, Math.Round(totalHours - 8m, 2));
            existing.Status = totalHours < 5m ? "Half-Day" : "Present";
            if (string.IsNullOrWhiteSpace(existing.Notes) || existing.Notes == "Daily Time In")
                existing.Notes = "Daily Time In/Out";

            StockLedger.Audit(db, User.ToActor(), "Time Out", "AttendanceRecord", emp.EmployeeId.ToString(),
                $"{emp.FullName} • {today:yyyy-MM-dd} • {existing.HoursWorked:0.##}h (OT {existing.OvertimeHours:0.##}h)");
            await db.SaveChangesAsync();
            return Ok(existing);
        }

        [HttpGet("my-leaves")]
        public async Task<IActionResult> GetMyLeaves(int companyId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var emp = await ResolveEmployeeAsync(db, companyId);
            var leaves = await db.LeaveRequests.AsNoTracking()
                .Where(l => l.EmployeeId == emp.EmployeeId)
                .OrderByDescending(l => l.CreatedAt)
                .Take(200)
                .ToListAsync();
            return Ok(leaves);
        }

        [HttpPost("my-leaves")]
        public async Task<IActionResult> SubmitMyLeave(int companyId, [FromBody] LeaveRequest req)
        {
            if (req.EndDate.Date < req.StartDate.Date)
                throw new BusinessRuleException("End date cannot be earlier than start date.");
            if (string.IsNullOrWhiteSpace(req.Reason))
                throw new BusinessRuleException("Please provide a reason for your leave request.");

            await using var db = await _factory.CreateAsync(companyId);
            var emp = await ResolveEmployeeAsync(db, companyId);
            var actor = User.ToActor();
            var days = req.DaysCount > 0
                ? req.DaysCount
                : (decimal)(req.EndDate.Date - req.StartDate.Date).TotalDays + 1m;

            int? leaveBranchId = await ReferenceSyncService.ResolveEffectiveBranchIdAsync(db, emp.BranchId, actor.BranchId);
            var entity = new LeaveRequest
            {
                EmployeeId = emp.EmployeeId,
                EmployeeCode = emp.EmployeeCode,
                EmployeeName = emp.FullName,
                DepartmentName = emp.DepartmentName,
                LeaveType = string.IsNullOrWhiteSpace(req.LeaveType) ? "Vacation Leave" : req.LeaveType.Trim(),
                StartDate = req.StartDate.Date,
                EndDate = req.EndDate.Date,
                DaysCount = days,
                Reason = req.Reason.Trim(),
                Status = LeaveStatus.Pending,
                BranchId = leaveBranchId,
                SubmittedAt = DateTime.UtcNow,
                DueAt = DateTime.UtcNow.AddHours(48),
                CreatedAt = DateTime.UtcNow
            };
            await using var tx = await db.Database.BeginTransactionAsync();
            db.LeaveRequests.Add(entity);
            await db.SaveChangesAsync();

            await new ApprovalService().EnsureSubmittedAsync(
                db, "Leave & Attendance", "LeaveRequest", entity.LeaveRequestId.ToString(),
                $"LR-{entity.LeaveRequestId:D4}", $"{emp.FullName} • {entity.LeaveType} ({entity.DaysCount:0.##}d)",
                actor, totalStages: 1, responsibleRole: "Manager", dueAt: entity.DueAt, branchId: entity.BranchId, remarks: entity.Reason);

            string leaveDateStr = entity.StartDate.Date == entity.EndDate.Date
                ? $"{entity.StartDate:yyyy-MM-dd}"
                : $"{entity.StartDate:yyyy-MM-dd} to {entity.EndDate:yyyy-MM-dd}";
            AuditTrailService.Record(db, actor, "Leave Requested", "LeaveRequest", entity.LeaveRequestId.ToString(),
                $"{emp.FullName} • {entity.LeaveType} ({leaveDateStr}, {entity.DaysCount:0.##}d)",
                module: "Leave & Attendance", transactionReference: $"LR-{entity.LeaveRequestId:D4}", branchId: entity.BranchId);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Created($"/tenant/{companyId}/my-leaves/{entity.LeaveRequestId}", entity);
        }
    }
}

