using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Polarity.api.Security;
using Polarity.domain.entities;
using Polarity.infrastructure.services;

namespace Polarity.api.Endpoints
{
    public static class HrEndpoints
    {
        public static void MapHrEndpoints(this IEndpointRouteBuilder app)
        {
            var tenant = app.MapGroup("/tenant/{companyId:int}");

            // ---------------- Departments ----------------
            tenant.MapGet("/departments", async (int companyId, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                return Results.Ok(await db.Departments.AsNoTracking().OrderBy(d => d.DepartmentName).ToListAsync());
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);

            tenant.MapPost("/departments", async (
                int companyId, Department dept, ClaimsPrincipal user, ITenantDbContextFactory factory) =>
            {
                if (string.IsNullOrWhiteSpace(dept.DepartmentCode) || string.IsNullOrWhiteSpace(dept.DepartmentName))
                    throw new BusinessRuleException("Department code and name are required.");

                await using var db = await factory.CreateAsync(companyId);
                var entity = new Department
                {
                    DepartmentCode = dept.DepartmentCode.Trim(),
                    DepartmentName = dept.DepartmentName.Trim(),
                    Description = dept.Description?.Trim(),
                    IsActive = true
                };
                db.Departments.Add(entity);
                StockLedger.Audit(db, user.ToActor(), "Department Created", "Department", entity.DepartmentCode, entity.DepartmentName);
                await db.SaveChangesAsync();
                return Results.Created($"/tenant/{companyId}/departments/{entity.DepartmentId}", entity);
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);

            tenant.MapPut("/departments/{deptId:int}", async (
                int companyId, int deptId, Department update, ClaimsPrincipal user, ITenantDbContextFactory factory) =>
            {
                if (string.IsNullOrWhiteSpace(update.DepartmentCode) || string.IsNullOrWhiteSpace(update.DepartmentName))
                    throw new BusinessRuleException("Department code and name are required.");

                await using var db = await factory.CreateAsync(companyId);
                var entity = await db.Departments.FindAsync(deptId)
                    ?? throw BusinessRuleException.NotFound("Department not found.");
                entity.DepartmentCode = update.DepartmentCode.Trim();
                entity.DepartmentName = update.DepartmentName.Trim();
                entity.Description = update.Description?.Trim();
                entity.IsActive = update.IsActive;
                StockLedger.Audit(db, user.ToActor(), "Department Updated", "Department", deptId.ToString(), entity.DepartmentName);
                await db.SaveChangesAsync();
                return Results.Ok(entity);
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);

            // ---------------- Employees ----------------
            tenant.MapGet("/employees", async (
                int companyId, string? search, int? departmentId, bool? activeOnly, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                var q = db.Employees.AsNoTracking().AsQueryable();
                if (departmentId.HasValue) q = q.Where(e => e.DepartmentId == departmentId);
                if (activeOnly == true) q = q.Where(e => e.IsActive);
                if (!string.IsNullOrWhiteSpace(search))
                {
                    var t = search.Trim();
                    q = q.Where(e => e.FullName.Contains(t) || e.EmployeeCode.Contains(t) ||
                                     e.Position.Contains(t) || (e.DepartmentName != null && e.DepartmentName.Contains(t)));
                }
                return Results.Ok(await q.OrderBy(e => e.FullName).ToListAsync());
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);

            tenant.MapPost("/employees", async (
                int companyId, Employee emp, ClaimsPrincipal user, ITenantDbContextFactory factory) =>
            {
                if (string.IsNullOrWhiteSpace(emp.EmployeeCode) || string.IsNullOrWhiteSpace(emp.FullName) || string.IsNullOrWhiteSpace(emp.Position))
                    throw new BusinessRuleException("Employee ID, full name, and position are required.");
                if (emp.BasicSalary < 0 || emp.DefaultAllowance < 0 || emp.DefaultDeduction < 0)
                    throw new BusinessRuleException("Salary values cannot be negative.");

                await using var db = await factory.CreateAsync(companyId);
                string? deptName = emp.DepartmentName;
                if (emp.DepartmentId.HasValue)
                {
                    var dept = await db.Departments.FindAsync(emp.DepartmentId.Value);
                    if (dept != null) deptName = dept.DepartmentName;
                }

                var actor = user.ToActor();
                var entity = new Employee
                {
                    EmployeeCode = emp.EmployeeCode.Trim(),
                    FullName = emp.FullName.Trim(),
                    ContactNumber = emp.ContactNumber?.Trim(),
                    EmailAddress = emp.EmailAddress?.Trim(),
                    Address = emp.Address?.Trim(),
                    DepartmentId = emp.DepartmentId,
                    DepartmentName = deptName,
                    Position = emp.Position.Trim(),
                    EmploymentStatus = string.IsNullOrWhiteSpace(emp.EmploymentStatus) ? EmploymentStatus.Active : emp.EmploymentStatus,
                    DateHired = emp.DateHired.ToUniversalTime(),
                    BasicSalary = Math.Round(emp.BasicSalary, 2),
                    DefaultAllowance = Math.Round(emp.DefaultAllowance, 2),
                    DefaultDeduction = Math.Round(emp.DefaultDeduction, 2),
                    IsActive = true
                };

                await using var tx = await db.Database.BeginTransactionAsync();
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
                return Results.Created($"/tenant/{companyId}/employees/{entity.EmployeeId}", entity);
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);

            tenant.MapPut("/employees/{empId:int}", async (
                int companyId, int empId, Employee update, ClaimsPrincipal user, ITenantDbContextFactory factory) =>
            {
                if (string.IsNullOrWhiteSpace(update.EmployeeCode) || string.IsNullOrWhiteSpace(update.FullName) || string.IsNullOrWhiteSpace(update.Position))
                    throw new BusinessRuleException("Employee ID, full name, and position are required.");
                if (update.BasicSalary < 0 || update.DefaultAllowance < 0 || update.DefaultDeduction < 0)
                    throw new BusinessRuleException("Salary values cannot be negative.");

                await using var db = await factory.CreateAsync(companyId);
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

                var actor = user.ToActor();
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

                StockLedger.Audit(db, actor, "Employee Updated", "Employee", empId.ToString(),
                    $"{entity.EmployeeCode} • {entity.FullName}");
                await db.SaveChangesAsync();
                return Results.Ok(entity);
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);

            tenant.MapPut("/employees/{empId:int}/toggle-active", async (
                int companyId, int empId, ClaimsPrincipal user, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                var entity = await db.Employees.FindAsync(empId)
                    ?? throw BusinessRuleException.NotFound("Employee not found.");

                entity.IsActive = !entity.IsActive;
                entity.EmploymentStatus = entity.IsActive ? EmploymentStatus.Active : EmploymentStatus.Inactive;

                var actor = user.ToActor();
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
                return Results.Ok(entity);
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);

            tenant.MapGet("/employees/{empId:int}/history", async (int companyId, int empId, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                return Results.Ok(await db.EmploymentHistories.AsNoTracking()
                    .Where(h => h.EmployeeId == empId)
                    .OrderByDescending(h => h.EventDate)
                    .ToListAsync());
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);
        }
    }
}

