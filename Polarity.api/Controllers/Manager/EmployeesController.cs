using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Polarity.api.Security;
using Polarity.domain.entities;
using Polarity.infrastructure.data;
using Polarity.infrastructure.services;

namespace Polarity.api.Controllers
{
    public record TerminateEmployeeRequest(
        string EventType,
        DateTime SeparationDate,
        string TerminationReason,
        string Explanation,
        string? ApprovedBy = null,
        string? SupportingDocumentName = null);

    [ApiController]
    [Route("tenant/{companyId:int}")]
    [Authorize(Policy = Policies.TenantAccess)]
    [Authorize(Policy = Policies.ManagerOrAbove)]
    public class EmployeesController : ControllerBase
    {
        private readonly ITenantDbContextFactory _factory;
        private readonly MasterErpDbContext _masterDb;

        public EmployeesController(ITenantDbContextFactory factory, MasterErpDbContext masterDb)
        {
            _factory = factory;
            _masterDb = masterDb;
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
            if (string.IsNullOrWhiteSpace(dept.DepartmentName))
                throw new BusinessRuleException("Department name is required.");

            string cleanName = dept.DepartmentName.Trim();
            await using var db = await _factory.CreateAsync(companyId);
            if (await db.Departments.AsNoTracking().AnyAsync(d => d.DepartmentName == cleanName))
                throw BusinessRuleException.Conflict($"Department '{cleanName}' already exists.");
            var branch = await ReferenceSyncService.ResolveOptionalBranchAsync(db, dept.BranchId);

            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            var entity = new Department
            {
                DepartmentCode = await CodeGeneratorService.NextCodeAsync(db, "Department", "DEPT"),
                DepartmentName = cleanName,
                Description = dept.Description?.Trim(),
                BranchId = branch?.BranchId,
                IsActive = true
            };
            db.Departments.Add(entity);
            StockLedger.Audit(db, User.ToActor(), "Department Created", "Department", entity.DepartmentCode, entity.DepartmentName, branchId: entity.BranchId);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Created($"/tenant/{companyId}/departments/{entity.DepartmentId}", entity);
        }

        [HttpPut("departments/{deptId:int}")]
        public async Task<IActionResult> UpdateDepartment(int companyId, int deptId, [FromBody] Department update)
        {
            if (string.IsNullOrWhiteSpace(update.DepartmentName))
                return BadRequest(new ProblemDetails { Status = StatusCodes.Status400BadRequest, Title = "Validation failed", Detail = "Department name is required." });

            string cleanName = update.DepartmentName.Trim();
            await using var db = await _factory.CreateAsync(companyId);
            var entity = await db.Departments.FindAsync(deptId);
            if (entity == null)
                return NotFound(new ProblemDetails { Status = StatusCodes.Status404NotFound, Title = "Not found", Detail = "Department not found." });

            if (await db.Departments.AsNoTracking().AnyAsync(d => d.DepartmentName == cleanName && d.DepartmentId != deptId))
                throw BusinessRuleException.Conflict($"Department '{cleanName}' already exists.");

            if (entity.IsActive && !update.IsActive && await HasActiveEmployeesInDepartmentAsync(db, entity))
            {
                return BadRequest(new ProblemDetails
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "Validation failed",
                    Detail = "Cannot archive a department that still has active employees assigned. Reassign active employees first."
                });
            }

            var branch = await ReferenceSyncService.ResolveOptionalBranchAsync(db, update.BranchId);
            string oldName = entity.DepartmentName;
            var oldSnap = AuditTrailService.Snapshot(new { entity.DepartmentName, entity.Description, entity.BranchId, entity.IsActive });

            await using var tx = await db.Database.BeginTransactionAsync();
            entity.DepartmentName = cleanName;
            entity.Description = update.Description?.Trim();
            entity.BranchId = branch?.BranchId;
            entity.IsActive = update.IsActive;
            AuditTrailService.Record(db, User.ToActor(), "Department Updated", "Department", deptId.ToString(), entity.DepartmentName,
                module: "HR", oldValues: oldSnap,
                newValues: AuditTrailService.Snapshot(new { entity.DepartmentName, entity.Description, entity.BranchId, entity.IsActive }),
                branchId: entity.BranchId);
            await db.SaveChangesAsync();
            if (!string.Equals(oldName, entity.DepartmentName, StringComparison.Ordinal))
                await ReferenceSyncService.SyncDepartmentNameAsync(db, entity.DepartmentId, entity.DepartmentName);
            await tx.CommitAsync();
            return Ok(entity);
        }

        [HttpPut("departments/{deptId:int}/toggle-active")]
        public async Task<IActionResult> ToggleDepartmentActive(int companyId, int deptId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var entity = await db.Departments.FindAsync(deptId);
            if (entity == null)
                return NotFound(new ProblemDetails { Status = StatusCodes.Status404NotFound, Title = "Not found", Detail = "Department not found." });

            if (entity.IsActive && await HasActiveEmployeesInDepartmentAsync(db, entity))
            {
                return BadRequest(new ProblemDetails
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "Validation failed",
                    Detail = "Cannot archive a department that still has active employees assigned. Reassign active employees first."
                });
            }

            var oldSnap = AuditTrailService.Snapshot(new { entity.IsActive });
            entity.IsActive = !entity.IsActive;
            AuditTrailService.Record(db, User.ToActor(),
                entity.IsActive ? "Department Restored" : "Department Archived",
                "Department", deptId.ToString(), entity.DepartmentName,
                module: "HR", transactionReference: entity.DepartmentCode,
                oldValues: oldSnap,
                newValues: AuditTrailService.Snapshot(new { entity.IsActive }));
            await db.SaveChangesAsync();
            return Ok(entity);
        }

        private static Task<bool> HasActiveEmployeesInDepartmentAsync(TenantErpDbContext db, Department entity)
        {
            string deptName = entity.DepartmentName.Trim();
            return db.Employees.AsNoTracking().AnyAsync(e =>
                e.IsActive &&
                (e.DepartmentId == entity.DepartmentId ||
                 (e.DepartmentId == null && e.DepartmentName != null && e.DepartmentName == deptName)));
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
            var actor = User.ToActor();
            var oldSnap = AuditTrailService.Snapshot(new { setting.DefaultBasicSalary, setting.DefaultAllowance, setting.DefaultDeduction, setting.CorporateTaxRatePercent });
            setting.DefaultBasicSalary = Math.Round(req.DefaultBasicSalary, 2);
            setting.DefaultAllowance = Math.Round(req.DefaultAllowance, 2);
            setting.DefaultDeduction = Math.Round(req.DefaultDeduction, 2);
            setting.CorporateTaxRatePercent = Math.Round(req.CorporateTaxRatePercent, 2);
            setting.UpdatedAt = DateTime.UtcNow;
            AuditTrailService.Record(db, actor, "Compensation Defaults Updated", "CompensationSetting", "Default",
                $"Basic ₱{setting.DefaultBasicSalary:N2} • Allow ₱{setting.DefaultAllowance:N2} • Ded ₱{setting.DefaultDeduction:N2} • Tax {setting.CorporateTaxRatePercent:0.##}%",
                module: "HR & Attendance", oldValues: oldSnap, newValues: AuditTrailService.Snapshot(setting));
            await db.SaveChangesAsync();
            return Ok(setting);
        }

        [HttpPost("employees")]
        public async Task<IActionResult> CreateEmployee(int companyId, [FromBody] Employee emp)
        {
            string fullNameClean = PersonNameValidator.NormalizeOrThrow(emp.FullName, "Full name");
            if (string.IsNullOrWhiteSpace(emp.Position))
                throw new BusinessRuleException("Full name and position are required.");
            if (emp.BasicSalary <= 0 || emp.DefaultAllowance < 0 || emp.DefaultDeduction < 0)
                throw new BusinessRuleException("Basic salary must be greater than zero, and allowances/deductions cannot be negative.");

            string posTrimmed = emp.Position.Trim();
            bool requiresDept = posTrimmed.StartsWith("Manager", StringComparison.OrdinalIgnoreCase)
                             || posTrimmed.StartsWith("Staff", StringComparison.OrdinalIgnoreCase);

            await using var db = await _factory.CreateAsync(companyId);
            var dept = await ReferenceSyncService.ResolveOptionalDepartmentAsync(db, emp.DepartmentId);
            if (requiresDept && dept == null)
                throw new BusinessRuleException("Department assignment is required for Manager and Staff positions.");

            string? deptName = dept?.DepartmentName;

            // Normalize formatted position like "Manager – Finance" or "Staff – Sales"
            if (requiresDept && deptName != null && !posTrimmed.Contains("–") && !posTrimmed.Contains("-"))
                posTrimmed = $"{posTrimmed} – {deptName}";

            var actor = User.ToActor();
            var branch = await ReferenceSyncService.ResolveOptionalBranchAsync(db, emp.BranchId);
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);

            string empCode = string.IsNullOrWhiteSpace(emp.EmployeeCode) || emp.EmployeeCode.Equals("AUTO", StringComparison.OrdinalIgnoreCase)
                ? await CodeGeneratorService.NextCodeAsync(db, "Employee", "EMP")
                : emp.EmployeeCode.Trim();

            string? emailTrimmed = emp.EmailAddress?.Trim();
            if (!string.IsNullOrWhiteSpace(emailTrimmed) && !emailTrimmed.EndsWith("@polarity.com", StringComparison.OrdinalIgnoreCase))
                throw new BusinessRuleException("Employee email must use the @polarity.com domain.");

            string? branchName = branch?.BranchName;

            var entity = new Employee
            {
                EmployeeCode = empCode,
                FullName = fullNameClean,
                ContactNumber = ContactValidator.NormalizeOrThrow(emp.ContactNumber),
                EmailAddress = emailTrimmed,
                Address = emp.Address?.Trim(),
                DepartmentId = dept?.DepartmentId,
                DepartmentName = deptName,
                BranchId = branch?.BranchId,
                BranchName = branchName,
                Position = posTrimmed,
                EmploymentType = string.IsNullOrWhiteSpace(emp.EmploymentType) ? "Regular" : emp.EmploymentType.Trim(),
                EmploymentStatus = string.IsNullOrWhiteSpace(emp.EmploymentStatus) ? EmploymentStatus.Active : emp.EmploymentStatus,
                DateHired = emp.DateHired.ToUniversalTime(),
                RecordedBy = actor.Name,
                SssNumber = emp.SssNumber?.Trim(),
                PhilHealthNumber = emp.PhilHealthNumber?.Trim(),
                PagIbigNumber = emp.PagIbigNumber?.Trim(),
                TinNumber = emp.TinNumber?.Trim(),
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
                BranchName = entity.BranchName,
                BasicSalary = entity.BasicSalary,
                Notes = $"Hired ({entity.EmploymentType})",
                ProcessedBy = actor.Name,
                RecordedBy = actor.Name
            });
            AuditTrailService.Record(db, actor, "Employee Created", "Employee", entity.EmployeeId.ToString(),
                $"{entity.EmployeeCode} • {entity.FullName} ({entity.Position})",
                module: "HR", transactionReference: entity.EmployeeCode, branchId: entity.BranchId);

            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Created($"/tenant/{companyId}/employees/{entity.EmployeeId}", entity);
        }

        [HttpPut("employees/{empId:int}")]
        public async Task<IActionResult> UpdateEmployee(int companyId, int empId, [FromBody] Employee update)
        {
            string fullNameClean = PersonNameValidator.NormalizeOrThrow(update.FullName, "Full name");
            if (string.IsNullOrWhiteSpace(update.EmployeeCode) || string.IsNullOrWhiteSpace(update.Position))
                throw new BusinessRuleException("Employee ID, full name, and position are required.");
            if (update.BasicSalary < 0 || update.DefaultAllowance < 0 || update.DefaultDeduction < 0)
                throw new BusinessRuleException("Salary values cannot be negative.");
            string? emailTrimmed = update.EmailAddress?.Trim();
            if (!string.IsNullOrWhiteSpace(emailTrimmed) && !emailTrimmed.EndsWith("@polarity.com", StringComparison.OrdinalIgnoreCase))
                throw new BusinessRuleException("Employee email must use the @polarity.com domain.");

            await using var db = await _factory.CreateAsync(companyId);
            var entity = await db.Employees.FindAsync(empId)
                ?? throw BusinessRuleException.NotFound("Employee not found.");
            if (entity.EmploymentStatus == EmploymentStatus.Terminated)
                throw BusinessRuleException.Conflict("Terminated employees cannot be reactivated via status toggle.");

            var resolvedDept = await ReferenceSyncService.ResolveOptionalDepartmentAsync(db, update.DepartmentId);
            var resolvedBranch = await ReferenceSyncService.ResolveOptionalBranchAsync(db, update.BranchId);
            int? normalizedDeptId = resolvedDept?.DepartmentId;
            string? deptName = resolvedDept?.DepartmentName;
            int? normalizedBranchId = resolvedBranch?.BranchId;
            string? branchName = resolvedBranch?.BranchName;

            string prevName = entity.FullName;
            string? prevDept = entity.DepartmentName;
            string prevPos = entity.Position;
            string? prevBranch = entity.BranchName;
            decimal prevSalary = entity.BasicSalary;

            string newPos = update.Position.Trim();
            decimal newSalary = Math.Round(update.BasicSalary, 2);

            bool posChanged = prevPos != newPos;
            bool deptChanged = entity.DepartmentId != normalizedDeptId;
            bool branchChanged = entity.BranchId != normalizedBranchId;
            bool salaryChanged = prevSalary != newSalary;
            bool anyHistoryChange = posChanged || deptChanged || branchChanged || salaryChanged;

            string? oldSnap = AuditTrailService.Snapshot(new { entity.Position, entity.DepartmentName, entity.BranchName, entity.BasicSalary, entity.EmploymentType, entity.EmploymentStatus });

            await using var tx = await db.Database.BeginTransactionAsync();
            entity.FullName = fullNameClean;
            entity.ContactNumber = ContactValidator.NormalizeOrThrow(update.ContactNumber);
            entity.EmailAddress = emailTrimmed;
            entity.Address = update.Address?.Trim();
            entity.DepartmentId = normalizedDeptId;
            entity.DepartmentName = deptName;
            entity.BranchId = normalizedBranchId;
            entity.BranchName = branchName;
            entity.Position = newPos;
            if (!string.IsNullOrWhiteSpace(update.EmploymentType))
                entity.EmploymentType = update.EmploymentType.Trim();
            entity.EmploymentStatus = entity.EmploymentStatus == EmploymentStatus.Terminated
                ? EmploymentStatus.Terminated
                : update.EmploymentStatus;
            entity.IsActive = entity.EmploymentStatus != EmploymentStatus.Terminated && entity.EmploymentStatus != EmploymentStatus.Inactive;
            entity.DateHired = update.DateHired.ToUniversalTime();
            entity.SssNumber = update.SssNumber?.Trim();
            entity.PhilHealthNumber = update.PhilHealthNumber?.Trim();
            entity.PagIbigNumber = update.PagIbigNumber?.Trim();
            entity.TinNumber = update.TinNumber?.Trim();
            entity.BasicSalary = newSalary;
            entity.DefaultAllowance = Math.Round(update.DefaultAllowance, 2);
            entity.DefaultDeduction = Math.Round(update.DefaultDeduction, 2);

            var actor = User.ToActor();
            if (anyHistoryChange)
            {
                string evtType = (salaryChanged && newSalary > prevSalary && posChanged) ? "Promotion"
                    : (salaryChanged && newSalary < prevSalary && posChanged) ? "Demotion"
                    : deptChanged ? "Department Transfer"
                    : branchChanged ? "Branch Transfer"
                    : posChanged ? "Position Change"
                    : "Salary Adjustment";

                db.EmploymentHistories.Add(new EmploymentHistory
                {
                    EmployeeId = entity.EmployeeId,
                    EventDate = DateTime.UtcNow,
                    EventType = evtType,
                    PreviousDepartmentName = prevDept,
                    DepartmentName = entity.DepartmentName,
                    PreviousPosition = prevPos,
                    Position = entity.Position,
                    PreviousBranchName = prevBranch,
                    BranchName = entity.BranchName,
                    PreviousBasicSalary = prevSalary,
                    BasicSalary = entity.BasicSalary,
                    Notes = update.TerminationReason,
                    ProcessedBy = actor.Name,
                    RecordedBy = actor.Name
                });
            }

            AuditTrailService.Record(db, actor, "Employee Updated", "Employee", empId.ToString(),
                $"{entity.EmployeeCode} • {entity.FullName}",
                module: "HR", transactionReference: entity.EmployeeCode,
                oldValues: oldSnap,
                newValues: AuditTrailService.Snapshot(new { entity.Position, entity.DepartmentName, entity.BranchName, entity.BasicSalary, entity.EmploymentType, entity.EmploymentStatus }),
                branchId: entity.BranchId);
            await db.SaveChangesAsync();
            if (!string.Equals(prevName, entity.FullName, StringComparison.Ordinal) ||
                !string.Equals(prevDept, entity.DepartmentName, StringComparison.Ordinal) ||
                !string.Equals(prevPos, entity.Position, StringComparison.Ordinal))
            {
                await ReferenceSyncService.SyncEmployeeSnapshotAsync(db, entity);
            }
            await tx.CommitAsync();
            return Ok(entity);
        }

        [HttpPost("employees/{empId:int}/terminate")]
        public async Task<IActionResult> TerminateEmployee(int companyId, int empId, [FromBody] TerminateEmployeeRequest req)
        {
            if (string.IsNullOrWhiteSpace(req.TerminationReason) || string.IsNullOrWhiteSpace(req.Explanation))
                throw new BusinessRuleException("Termination/separation reason and explanation are required.");

            string evtType = string.Equals(req.EventType, "Resignation", StringComparison.OrdinalIgnoreCase)
                ? "Resignation"
                : "Termination";

            await using var db = await _factory.CreateAsync(companyId);
            var entity = await db.Employees.FindAsync(empId)
                ?? throw BusinessRuleException.NotFound("Employee not found.");
            if (entity.EmploymentStatus == EmploymentStatus.Terminated)
                throw BusinessRuleException.Conflict("Terminated employees cannot be reactivated via status toggle.");

            if (entity.EmploymentStatus == EmploymentStatus.Terminated && !entity.IsActive)
                throw BusinessRuleException.Conflict($"Employee '{entity.FullName}' is already separated/terminated.");

            var actor = User.ToActor();
            string prevStatus = entity.EmploymentStatus;
            DateTime sepDateUtc = (req.SeparationDate == default ? DateTime.UtcNow : req.SeparationDate).ToUniversalTime();

            entity.IsActive = false;
            entity.EmploymentStatus = EmploymentStatus.Terminated;
            entity.SeparationDate = sepDateUtc;
            entity.TerminationReason = req.TerminationReason.Trim();

            db.EmploymentHistories.Add(new EmploymentHistory
            {
                EmployeeId = entity.EmployeeId,
                EventDate = sepDateUtc,
                EventType = evtType,
                PreviousDepartmentName = entity.DepartmentName,
                DepartmentName = entity.DepartmentName,
                PreviousPosition = entity.Position,
                Position = entity.Position,
                PreviousBranchName = entity.BranchName,
                BranchName = entity.BranchName,
                PreviousBasicSalary = entity.BasicSalary,
                BasicSalary = entity.BasicSalary,
                TerminationReason = req.TerminationReason.Trim(),
                Explanation = req.Explanation.Trim(),
                ProcessedBy = actor.Name,
                ApprovedBy = string.IsNullOrWhiteSpace(req.ApprovedBy) ? actor.Name : req.ApprovedBy.Trim(),
                ApprovedAt = DateTime.UtcNow,
                SupportingDocumentName = req.SupportingDocumentName?.Trim(),
                Notes = $"{evtType}: {req.TerminationReason.Trim()}",
                RecordedBy = actor.Name
            });

            AuditTrailService.Record(db, actor, $"Employee {evtType}", "Employee", empId.ToString(),
                $"{entity.EmployeeCode} • {entity.FullName} • Reason: {entity.TerminationReason}",
                module: "HR", transactionReference: entity.EmployeeCode,
                oldValues: AuditTrailService.Snapshot(new { Status = prevStatus, IsActive = true }),
                newValues: AuditTrailService.Snapshot(new { Status = EmploymentStatus.Terminated, IsActive = false, Reason = entity.TerminationReason }),
                reason: req.Explanation.Trim(), branchId: entity.BranchId);

            await db.SaveChangesAsync();

            var linkedUsers = await _masterDb.Users
                .Where(u => u.CompanyId == companyId && u.EmployeeId == empId && u.IsActive)
                .ToListAsync();
            if (linkedUsers.Count > 0)
            {
                foreach (var lu in linkedUsers)
                {
                    lu.IsActive = false;
                    AuditTrailService.RecordMaster(
                        _masterDb, actor, "User Access Revoked (Employee Separated)", "Security",
                        "ApplicationUser", lu.Id, lu.Email,
                        oldValues: AuditTrailService.Snapshot(new { IsActive = true }),
                        newValues: AuditTrailService.Snapshot(new { IsActive = false, EmployeeCode = entity.EmployeeCode }),
                        reason: req.TerminationReason.Trim());
                }
                await _masterDb.SaveChangesAsync();
            }

            return Ok(entity);
        }

        [HttpGet("employees/lifecycle-history")]
        public async Task<IActionResult> GetLifecycleHistory(
            int companyId, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string? eventType)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var q =
                from h in db.EmploymentHistories.AsNoTracking()
                join e in db.Employees.AsNoTracking() on h.EmployeeId equals e.EmployeeId
                select new
                {
                    h.EmploymentHistoryId,
                    h.EmployeeId,
                    e.EmployeeCode,
                    EmployeeName = e.FullName,
                    h.EventDate,
                    h.EventType,
                    h.PreviousPosition,
                    h.Position,
                    h.PreviousDepartmentName,
                    h.DepartmentName,
                    h.PreviousBranchName,
                    h.BranchName,
                    h.PreviousBasicSalary,
                    h.BasicSalary,
                    h.TerminationReason,
                    h.Explanation,
                    h.ProcessedBy,
                    h.ApprovedBy,
                    h.ApprovedAt,
                    h.SupportingDocumentName,
                    h.RecordedBy,
                    h.Notes
                };

            if (from.HasValue) q = q.Where(x => x.EventDate >= from.Value.ToUniversalTime());
            if (to.HasValue) q = q.Where(x => x.EventDate < to.Value.ToUniversalTime());
            if (!string.IsNullOrWhiteSpace(eventType)) q = q.Where(x => x.EventType == eventType.Trim());

            return Ok(await q.OrderByDescending(x => x.EventDate).Take(500).ToListAsync());
        }

        [HttpPut("employees/{empId:int}/toggle-active")]
        public async Task<IActionResult> ToggleEmployeeActive(int companyId, int empId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var entity = await db.Employees.FindAsync(empId)
                ?? throw BusinessRuleException.NotFound("Employee not found.");
            if (entity.EmploymentStatus == EmploymentStatus.Terminated)
                throw BusinessRuleException.Conflict("Terminated employees cannot be reactivated via status toggle.");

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
                existing.EmployeeName = emp.FullName;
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

            var actor = User.ToActor();
            if (string.IsNullOrWhiteSpace(req.Reason))
                throw new BusinessRuleException("Please provide a reason for the leave request.");
            int? leaveBranchId = await ReferenceSyncService.ResolveEffectiveBranchIdAsync(db, req.BranchId ?? emp.BranchId, actor.BranchId);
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
                module: "Leave & Attendance", transactionReference: $"LR-{entity.LeaveRequestId:D4}");
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Created($"/tenant/{companyId}/hr/leaves/{entity.LeaveRequestId}", entity);
        }

        [HttpPost("hr/leaves/{leaveId:int}/approve")]
        public async Task<IActionResult> ApproveLeaveRequest(int companyId, int leaveId, [FromBody] Polarity.domain.contracts.ApprovalDecisionRequest? req = null)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var entity = await db.LeaveRequests.FindAsync(leaveId)
                ?? throw BusinessRuleException.NotFound("Leave request not found.");
            if (entity.Status != LeaveStatus.Pending && entity.Status != LeaveStatus.Returned)
                throw new BusinessRuleException("Only pending leave requests can be approved.");

            if ((entity.EndDate.Date - entity.StartDate.Date).TotalDays > 365)
                throw new BusinessRuleException("Leave span cannot exceed 365 days.");

            var actor = User.ToActor();
            await using var tx = await db.Database.BeginTransactionAsync();
            await new ApprovalService().RecordDecisionAsync(
                db, "Leave & Attendance", "LeaveRequest", leaveId.ToString(),
                $"LR-{leaveId:D4}", $"{entity.EmployeeName} • {entity.LeaveType}",
                "Approve", req?.Remarks, actor, requireRemarksOnRejectOrReturn: false,
                requestedByNameFallback: entity.EmployeeName,
                submittedAtFallback: entity.SubmittedAt ?? entity.CreatedAt,
                branchId: entity.BranchId);

            entity.Status = LeaveStatus.Approved;
            entity.ApprovedBy = actor.Name;
            entity.ReviewerRemarks = string.IsNullOrWhiteSpace(req?.Remarks) ? null : req.Remarks.Trim();
            entity.ReviewedAt = DateTime.UtcNow;

            var start = entity.StartDate.Date;
            var end = entity.EndDate.Date;
            var existingDates = (await db.AttendanceRecords.AsNoTracking()
                .Where(a => a.EmployeeId == entity.EmployeeId && a.WorkDate >= start && a.WorkDate <= end)
                .Select(a => a.WorkDate)
                .ToListAsync()).ToHashSet();

            for (var d = start; d <= end; d = d.AddDays(1))
            {
                if (!existingDates.Contains(d))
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

            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Ok(entity);
        }

        [HttpPost("hr/leaves/{leaveId:int}/reject")]
        public async Task<IActionResult> RejectLeaveRequest(int companyId, int leaveId, [FromBody] Polarity.domain.contracts.ApprovalDecisionRequest? req = null)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var entity = await db.LeaveRequests.FindAsync(leaveId)
                ?? throw BusinessRuleException.NotFound("Leave request not found.");
            if (entity.Status != LeaveStatus.Pending && entity.Status != LeaveStatus.Returned)
                throw new BusinessRuleException("Only pending leave requests can be rejected.");

            var actor = User.ToActor();
            string reason = string.IsNullOrWhiteSpace(req?.Remarks) ? "Rejected by manager" : req.Remarks.Trim();
            await using var tx = await db.Database.BeginTransactionAsync();
            await new ApprovalService().RecordDecisionAsync(
                db, "Leave & Attendance", "LeaveRequest", leaveId.ToString(),
                $"LR-{leaveId:D4}", $"{entity.EmployeeName} • {entity.LeaveType}",
                "Reject", reason, actor, requireRemarksOnRejectOrReturn: true,
                requestedByNameFallback: entity.EmployeeName,
                submittedAtFallback: entity.SubmittedAt ?? entity.CreatedAt,
                branchId: entity.BranchId);

            entity.Status = LeaveStatus.Rejected;
            entity.ReviewerRemarks = reason;
            entity.ReviewedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Ok(entity);
        }
    }
}

