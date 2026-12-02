using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Polarity.api.Security;
using Polarity.domain.entities;
using Polarity.infrastructure.services;

namespace Polarity.api.Endpoints
{
    public record CreatePayrollPeriodRequest(DateTime StartDate, DateTime EndDate);

    public static class PayrollEndpoints
    {
        public static void MapPayrollEndpoints(this IEndpointRouteBuilder app)
        {
            var tenant = app.MapGroup("/tenant/{companyId:int}/payroll");

            tenant.MapGet("/periods", async (int companyId, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                return Results.Ok(await db.PayrollPeriods.AsNoTracking()
                    .Include(p => p.Records)
                    .OrderByDescending(p => p.StartDate)
                    .ToListAsync());
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.AdminOrAbove);

            tenant.MapPost("/periods", async (
                int companyId, CreatePayrollPeriodRequest req, ClaimsPrincipal user, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                var period = await new PayrollService(db).CreateAndComputePeriodAsync(req.StartDate, req.EndDate, user.ToActor());
                return Results.Created($"/tenant/{companyId}/payroll/periods/{period.PayrollPeriodId}", period);
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.AdminOrAbove);

            tenant.MapPost("/periods/{periodId:int}/approve", async (
                int companyId, int periodId, ClaimsPrincipal user, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                return Results.Ok(await new PayrollService(db).ApprovePeriodAsync(periodId, user.ToActor()));
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.AdminOrAbove);

            tenant.MapPost("/periods/{periodId:int}/finalize", async (
                int companyId, int periodId, ClaimsPrincipal user, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                return Results.Ok(await new PayrollService(db).FinalizePeriodAsync(periodId, user.ToActor()));
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.AdminOrAbove);

            // ---- Attendance ----
            tenant.MapGet("/attendance", async (int companyId, DateTime? from, DateTime? to, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                var q = db.AttendanceRecords.AsNoTracking().AsQueryable();
                if (from.HasValue) q = q.Where(a => a.WorkDate >= from.Value.Date);
                if (to.HasValue) q = q.Where(a => a.WorkDate <= to.Value.Date);
                return Results.Ok(await q.OrderByDescending(a => a.WorkDate).Take(500).ToListAsync());
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.AdminOrAbove);

            tenant.MapPost("/attendance", async (
                int companyId, AttendanceRecord rec, ClaimsPrincipal user, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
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

                StockLedger.Audit(db, user.ToActor(), "Attendance Logged", "AttendanceRecord", emp.EmployeeId.ToString(),
                    $"{emp.FullName} • {date:yyyy-MM-dd} • {rec.Status} ({rec.HoursWorked}h, OT {rec.OvertimeHours}h)");
                await db.SaveChangesAsync();
                return Results.Ok(existing);
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.AdminOrAbove);
        }
    }
}

