using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Polarity.api.Security;
using Polarity.domain.entities;
using Polarity.infrastructure.services;

namespace Polarity.api.Controllers
{
    [ApiController]
    [Route("tenant/{companyId:int}")]
    [Authorize(Policy = Policies.TenantAccess)]
    [Authorize(Policy = Policies.ManagerOrAbove)]
    public class EmployeesController : ControllerBase
    {
        private readonly ITenantDbContextFactory _factory;

        public EmployeesController(ITenantDbContextFactory factory)
        {
            _factory = factory;
        }

        // ---------------- Departments ----------------
        [HttpGet("departments")]
        public async Task<IActionResult> GetDepartments(int companyId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await db.Departments.AsNoTracking().OrderBy(d => d.DepartmentName).ToListAsync());
        }

        [HttpPost("departments")]
        public async Task<IActionResult> CreateDepartment(int companyId, [FromBody] Department dept)
        {
            if (string.IsNullOrWhiteSpace(dept.DepartmentCode) || string.IsNullOrWhiteSpace(dept.DepartmentName))
                throw new BusinessRuleException("Department code and name are required.");

            await using var db = await _factory.CreateAsync(companyId);
            var entity = new Department
            {
                DepartmentCode = dept.DepartmentCode.Trim(),
                DepartmentName = dept.DepartmentName.Trim(),
                Description = dept.Description?.Trim(),
                IsActive = true
            };
            db.Departments.Add(entity);
            StockLedger.Audit(db, User.ToActor(), "Department Created", "Department", entity.DepartmentCode, entity.DepartmentName);
            await db.SaveChangesAsync();
            return Created($"/tenant/{companyId}/departments/{entity.DepartmentId}", entity);
        }

        [HttpPut("departments/{deptId:int}")]
        public async Task<IActionResult> UpdateDepartment(int companyId, int deptId, [FromBody] Department update)
        {
            if (string.IsNullOrWhiteSpace(update.DepartmentCode) || string.IsNullOrWhiteSpace(update.DepartmentName))
                throw new BusinessRuleException("Department code and name are required.");

            await using var db = await _factory.CreateAsync(companyId);
            var entity = await db.Departments.FindAsync(deptId)
                ?? throw BusinessRuleException.NotFound("Department not found.");
            entity.DepartmentCode = update.DepartmentCode.Trim();
            entity.DepartmentName = update.DepartmentName.Trim();
            entity.Description = update.Description?.Trim();
            entity.IsActive = update.IsActive;
            StockLedger.Audit(db, User.ToActor(), "Department Updated", "Department", deptId.ToString(), entity.DepartmentName);
            await db.SaveChangesAsync();
            return Ok(entity);
        }

        // ---------------- Employees ----------------
        [HttpGet("employees")]
        public async Task<IActionResult> GetEmployees(int companyId, [FromQuery] string? search, [FromQuery] int? departmentId, [FromQuery] bool? activeOnly)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var q = db.Employees.AsNoTracking().AsQueryable();
            if (departmentId.HasValue) q = q.Where(e => e.DepartmentId == departmentId);
            if (activeOnly == true) q = q.Where(e => e.IsActive);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var t = search.Trim();
                q = q.Where(e => e.FullName.Contains(t) || e.EmployeeCode.Contains(t) ||
                                 e.Position.Contains(t) || (e.DepartmentName != null && e.DepartmentName.Contains(t)));
            }
            return Ok(await q.OrderBy(e => e.FullName).ToListAsync());
        }

        [HttpGet("employees/compensation-defaults")]
        public async Task<IActionResult> GetCompensationDefaults(int companyId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var setting = await db.CompensationSettings.AsNoTracking().FirstOrDefaultAsync();
            if (setting == null)
            {
                setting = new CompensationSetting();
                db.CompensationSettings.Add(setting);
                await db.SaveChangesAsync();
            }
            return Ok(setting);
        }

        [HttpPut("employees/compensation-defaults")]
        [Authorize(Policy = Policies.AdminOrAbove)]
        public async Task<IActionResult> UpdateCompensationDefaults(int companyId, [FromBody] CompensationSetting req)
        {
            if (req.DefaultBasicSalary <= 0 || req.DefaultAllowance < 0 || req.DefaultDeduction < 0 || req.CorporateTaxRatePercent < 0 || req.CorporateTaxRatePercent > 100)
                throw new BusinessRuleException("Invalid compensation or tax rate values.");

            await using var db = await _factory.CreateAsync(companyId);
            var setting = await db.CompensationSettings.FirstOrDefaultAsync();
            if (setting == null)
            {
                setting = new CompensationSetting();
                db.CompensationSettings.Add(setting);
            }
            setting.DefaultBasicSalary = Math.Round(req.DefaultBasicSalary, 2);
            setting.DefaultAllowance = Math.Round(req.DefaultAllowance, 2);
            setting.DefaultDeduction = Math.Round(req.DefaultDeduction, 2);
            setting.CorporateTaxRatePercent = Math.Round(req.CorporateTaxRatePercent, 2);
            setting.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            return Ok(setting);
        }

        [HttpPost("employees")]
        public async Task<IActionResult> CreateEmployee(int companyId, [FromBody] Employee emp)
        {
            if (string.IsNullOrWhiteSpace(emp.FullName) || string.IsNullOrWhiteSpace(emp.Position))
                throw new BusinessRuleException("Full name and position are required.");
            if (emp.BasicSalary <= 0 || emp.DefaultAllowance < 0 || emp.DefaultDeduction < 0)
                throw new BusinessRuleException("Basic salary must be greater than zero, and allowances/deductions cannot be negative.");

            string posTrimmed = emp.Position.Trim();
            bool requiresDept = posTrimmed.StartsWith("Manager", StringComparison.OrdinalIgnoreCase)
                             || posTrimmed.StartsWith("Staff", StringComparison.OrdinalIgnoreCase);

            await using var db = await _factory.CreateAsync(companyId);
            if (requiresDept && !emp.DepartmentId.HasValue)
                throw new BusinessRuleException("Department assignment is required for Manager and Staff positions.");

            string? deptName = null;
            if (emp.DepartmentId.HasValue)
            {
                var dept = await db.Departments.FindAsync(emp.DepartmentId.Value)
                    ?? throw new BusinessRuleException("Selected department does not exist.");
                deptName = dept.DepartmentName;
            }

            // Normalize formatted position like "Manager – Finance" or "Staff – Sales"
            if (requiresDept && deptName != null && !posTrimmed.Contains("–") && !posTrimmed.Contains("-"))
                posTrimmed = $"{posTrimmed} – {deptName}";

            var actor = User.ToActor();
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);

            string empCode = string.IsNullOrWhiteSpace(emp.EmployeeCode) || emp.EmployeeCode.Equals("AUTO", StringComparison.OrdinalIgnoreCase)
                ? await CodeGeneratorService.NextCodeAsync(db, "Employee", "EMP")
                : emp.EmployeeCode.Trim();

            string? emailTrimmed = emp.EmailAddress?.Trim();
            if (!string.IsNullOrWhiteSpace(emailTrimmed) && !emailTrimmed.EndsWith("@polarity.com", StringComparison.OrdinalIgnoreCase))
                throw new BusinessRuleException("Employee email must use the @polarity.com domain.");

            var entity = new Employee
            {
                EmployeeCode = empCode,
                FullName = emp.FullName.Trim(),
                ContactNumber = emp.ContactNumber?.Trim(),
                EmailAddress = emailTrimmed,
                Address = emp.Address?.Trim(),
                DepartmentId = emp.DepartmentId,
                DepartmentName = deptName,
                Position = posTrimmed,
                EmploymentStatus = string.IsNullOrWhiteSpace(emp.EmploymentStatus) ? EmploymentStatus.Active : emp.EmploymentStatus,
                DateHired = emp.DateHired.ToUniversalTime(),
                BasicSalary = Math.Round(emp.BasicSalary, 2),
                DefaultAllowance = Math.Round(emp.DefaultAllowance, 2),
                DefaultDeduction = Math.Round(emp.DefaultDeduction, 2),
                IsActive = true
            };

            db.Employees.Add(entity);
            await db.SaveChangesAsync();

            db.EmploymentHistories.Add(new EmploymentHistory
            {
                EmployeeId = entity.EmployeeId,
                EventDate = entity.DateHired,
                EventType = "Hired",
                DepartmentName = entity.DepartmentName,
                Position = entity.Position,
                BasicSalary = entity.BasicSalary,
                Notes = "Initial employment record",
                RecordedBy = actor.Name
            });
            StockLedger.Audit(db, actor, "Employee Created", "Employee", entity.EmployeeId.ToString(),
                $"{entity.EmployeeCode} • {entity.FullName} ({entity.Position})");

            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Created($"/tenant/{companyId}/employees/{entity.EmployeeId}", entity);
        }

        [HttpPut("employees/{empId:int}")]
        public async Task<IActionResult> UpdateEmployee(int companyId, int empId, [FromBody] Employee update)
        {
            if (string.IsNullOrWhiteSpace(update.EmployeeCode) || string.IsNullOrWhiteSpace(update.FullName) || string.IsNullOrWhiteSpace(update.Position))
                throw new BusinessRuleException("Employee ID, full name, and position are required.");
            if (update.BasicSalary < 0 || update.DefaultAllowance < 0 || update.DefaultDeduction < 0)
                throw new BusinessRuleException("Salary values cannot be negative.");
            string? emailTrimmed = update.EmailAddress?.Trim();
            if (!string.IsNullOrWhiteSpace(emailTrimmed) && !emailTrimmed.EndsWith("@polarity.com", StringComparison.OrdinalIgnoreCase))
                throw new BusinessRuleException("Employee email must use the @polarity.com domain.");

            await using var db = await _factory.CreateAsync(companyId);
            var entity = await db.Employees.FindAsync(empId)
                ?? throw BusinessRuleException.NotFound("Employee not found.");

            string? deptName = update.DepartmentName;
            if (update.DepartmentId.HasValue)
            {
                var dept = await db.Departments.FindAsync(update.DepartmentId.Value);
                if (dept != null) deptName = dept.DepartmentName;
            }

            bool roleOrSalaryChanged = entity.Position != update.Position.Trim()
                || entity.DepartmentId != update.DepartmentId
                || entity.BasicSalary != Math.Round(update.BasicSalary, 2);

            entity.EmployeeCode = update.EmployeeCode.Trim();
            entity.FullName = update.FullName.Trim();
            entity.ContactNumber = update.ContactNumber?.Trim();
            entity.EmailAddress = update.EmailAddress?.Trim();
            entity.Address = update.Address?.Trim();
            entity.DepartmentId = update.DepartmentId;
            entity.DepartmentName = deptName;
            entity.Position = update.Position.Trim();
            entity.EmploymentStatus = update.EmploymentStatus;
            entity.DateHired = update.DateHired.ToUniversalTime();
            entity.BasicSalary = Math.Round(update.BasicSalary, 2);
            entity.DefaultAllowance = Math.Round(update.DefaultAllowance, 2);
            entity.DefaultDeduction = Math.Round(update.DefaultDeduction, 2);

            var actor = User.ToActor();
            if (roleOrSalaryChanged)
            {
                db.EmploymentHistories.Add(new EmploymentHistory
                {
                    EmployeeId = entity.EmployeeId,
                    EventDate = DateTime.UtcNow,
                    EventType = "Position / Salary Update",
                    DepartmentName = entity.DepartmentName,
                    Position = entity.Position,
                    BasicSalary = entity.BasicSalary,
                    RecordedBy = actor.Name
                });
            }

            StockLedger.Audit(db, actor, "Employee Updated", "Employee", empId.ToString(), $"{entity.EmployeeCode} • {entity.FullName}");
            await db.SaveChangesAsync();
            return Ok(entity);
        }

        [HttpPut("employees/{empId:int}/toggle-active")]
        public async Task<IActionResult> ToggleEmployeeActive(int companyId, int empId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var entity = await db.Employees.FindAsync(empId)
                ?? throw BusinessRuleException.NotFound("Employee not found.");

            entity.IsActive = !entity.IsActive;
            entity.EmploymentStatus = entity.IsActive ? EmploymentStatus.Active : EmploymentStatus.Inactive;

            var actor = User.ToActor();
            db.EmploymentHistories.Add(new EmploymentHistory
            {
                EmployeeId = entity.EmployeeId,
                EventDate = DateTime.UtcNow,
                EventType = entity.IsActive ? "Reactivated" : "Deactivated",
                DepartmentName = entity.DepartmentName,
                Position = entity.Position,
                BasicSalary = entity.BasicSalary,
                RecordedBy = actor.Name
            });
            StockLedger.Audit(db, actor, entity.IsActive ? "Employee Reactivated" : "Employee Deactivated",
                "Employee", empId.ToString(), entity.FullName);

            await db.SaveChangesAsync();
            return Ok(entity);
        }

        [HttpGet("employees/{empId:int}/history")]
        public async Task<IActionResult> GetEmployeeHistory(int companyId, int empId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await db.EmploymentHistories.AsNoTracking()
                .Where(h => h.EmployeeId == empId).OrderByDescending(h => h.EventDate).ToListAsync());
        }

        // ---------------- HR Attendance ----------------
        [HttpGet("hr/attendance")]
        public async Task<IActionResult> GetHrAttendance(int companyId, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int? employeeId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var q = db.AttendanceRecords.AsNoTracking().AsQueryable();
            if (from.HasValue) q = q.Where(a => a.WorkDate >= from.Value.Date);
            if (to.HasValue) q = q.Where(a => a.WorkDate <= to.Value.Date);
            if (employeeId.HasValue) q = q.Where(a => a.EmployeeId == employeeId.Value);
            return Ok(await q.OrderByDescending(a => a.WorkDate).Take(500).ToListAsync());
        }

        [HttpPost("hr/attendance")]
        public async Task<IActionResult> LogHrAttendance(int companyId, [FromBody] AttendanceRecord rec)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var emp = await db.Employees.FindAsync(rec.EmployeeId)
                ?? throw BusinessRuleException.NotFound("Employee not found.");

            var date = rec.WorkDate.Date;
            var existing = await db.AttendanceRecords.FirstOrDefaultAsync(a => a.EmployeeId == rec.EmployeeId && a.WorkDate == date);
            if (existing != null)
            {
                existing.TimeIn = rec.TimeIn ?? existing.TimeIn;
                existing.TimeOut = rec.TimeOut ?? existing.TimeOut;
                existing.HoursWorked = rec.HoursWorked;
                existing.OvertimeHours = rec.OvertimeHours;
                existing.Status = string.IsNullOrWhiteSpace(rec.Status) ? "Present" : rec.Status.Trim();
                existing.Notes = rec.Notes?.Trim();
            }
            else
            {
                existing = new AttendanceRecord
                {
                    EmployeeId = emp.EmployeeId,
                    EmployeeName = emp.FullName,
                    WorkDate = date,
                    TimeIn = rec.TimeIn,
                    TimeOut = rec.TimeOut,
                    HoursWorked = rec.HoursWorked,
                    OvertimeHours = rec.OvertimeHours,
                    Status = string.IsNullOrWhiteSpace(rec.Status) ? "Present" : rec.Status.Trim(),
                    Notes = rec.Notes?.Trim()
                };
                db.AttendanceRecords.Add(existing);
            }

            StockLedger.Audit(db, User.ToActor(), "Attendance Logged", "AttendanceRecord", emp.EmployeeId.ToString(),
                $"{emp.FullName} • {date:yyyy-MM-dd} • {existing.Status} ({existing.HoursWorked}h, OT {existing.OvertimeHours}h)");
            await db.SaveChangesAsync();
            return Ok(existing);
        }

        // ---------------- Leave Requests ----------------
        [HttpGet("hr/leaves")]
        public async Task<IActionResult> GetLeaveRequests(int companyId, [FromQuery] string? status, [FromQuery] int? employeeId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var q = db.LeaveRequests.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(status)) q = q.Where(l => l.Status == status.Trim());
            if (employeeId.HasValue) q = q.Where(l => l.EmployeeId == employeeId.Value);
            return Ok(await q.OrderByDescending(l => l.CreatedAt).Take(500).ToListAsync());
        }

        [HttpPost("hr/leaves")]
        public async Task<IActionResult> CreateLeaveRequest(int companyId, [FromBody] LeaveRequest req)
        {
            if (req.EndDate.Date < req.StartDate.Date)
                throw new BusinessRuleException("End date cannot be earlier than start date.");

            await using var db = await _factory.CreateAsync(companyId);
            var emp = await db.Employees.FindAsync(req.EmployeeId)
                ?? throw BusinessRuleException.NotFound("Employee not found.");

            var days = req.DaysCount > 0
                ? req.DaysCount
                : (decimal)(req.EndDate.Date - req.StartDate.Date).TotalDays + 1m;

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
                Reason = req.Reason?.Trim() ?? string.Empty,
                Status = LeaveStatus.Pending,
                CreatedAt = DateTime.UtcNow
            };
            db.LeaveRequests.Add(entity);
            StockLedger.Audit(db, User.ToActor(), "Leave Requested", "LeaveRequest", emp.EmployeeId.ToString(),
                $"{emp.FullName} • {entity.LeaveType} ({entity.StartDate:yyyy-MM-dd} to {entity.EndDate:yyyy-MM-dd}, {entity.DaysCount}d)");
            await db.SaveChangesAsync();
            return Created($"/tenant/{companyId}/hr/leaves/{entity.LeaveRequestId}", entity);
        }

        [HttpPost("hr/leaves/{leaveId:int}/approve")]
        public async Task<IActionResult> ApproveLeaveRequest(int companyId, int leaveId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var entity = await db.LeaveRequests.FindAsync(leaveId)
                ?? throw BusinessRuleException.NotFound("Leave request not found.");
            if (entity.Status != LeaveStatus.Pending)
                throw new BusinessRuleException("Only pending leave requests can be approved.");

            var actor = User.ToActor();
            entity.Status = LeaveStatus.Approved;
            entity.ApprovedBy = actor.Name;

            for (var d = entity.StartDate.Date; d <= entity.EndDate.Date; d = d.AddDays(1))
            {
                var existing = await db.AttendanceRecords.FirstOrDefaultAsync(a => a.EmployeeId == entity.EmployeeId && a.WorkDate == d);
                if (existing == null)
                {
                    db.AttendanceRecords.Add(new AttendanceRecord
                    {
                        EmployeeId = entity.EmployeeId,
                        EmployeeName = entity.EmployeeName,
                        WorkDate = d,
                        HoursWorked = 0,
                        OvertimeHours = 0,
                        Status = "On Leave",
                        Notes = $"{entity.LeaveType}: {entity.Reason}"
                    });
                }
            }

            StockLedger.Audit(db, actor, "Leave Approved", "LeaveRequest", leaveId.ToString(),
                $"{entity.EmployeeName} • {entity.LeaveType}");
            await db.SaveChangesAsync();
            return Ok(entity);
        }

        [HttpPost("hr/leaves/{leaveId:int}/reject")]
        public async Task<IActionResult> RejectLeaveRequest(int companyId, int leaveId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var entity = await db.LeaveRequests.FindAsync(leaveId)
                ?? throw BusinessRuleException.NotFound("Leave request not found.");
            if (entity.Status != LeaveStatus.Pending)
                throw new BusinessRuleException("Only pending leave requests can be rejected.");

            var actor = User.ToActor();
            entity.Status = LeaveStatus.Rejected;
            entity.ApprovedBy = actor.Name;
            StockLedger.Audit(db, actor, "Leave Rejected", "LeaveRequest", leaveId.ToString(),
                $"{entity.EmployeeName} • {entity.LeaveType}");
            await db.SaveChangesAsync();
            return Ok(entity);
        }
    }
}

