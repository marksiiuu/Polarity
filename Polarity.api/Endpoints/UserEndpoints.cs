using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Polarity.api.Security;
using Polarity.domain.entities;
using Polarity.infrastructure.data;
using Polarity.infrastructure.services;

namespace Polarity.api.Endpoints
{
    public record UserDto(
        string Id,
        string FullName,
        string Email,
        int? CompanyId,
        string? Branch,
        bool IsActive,
        string[] Roles,
        DateTime CreatedAt);

    public record CreateUserRequest(
        string FullName,
        string Email,
        string Password,
        string Role,
        int? CompanyId,
        string? Branch);

    public record UpdateUserRequest(
        string FullName,
        string Role,
        int? CompanyId,
        string? Branch,
        bool IsActive);

    public record ResetPasswordRequest(string NewPassword);

    public static class UserEndpoints
    {
        public static void MapUserEndpoints(this IEndpointRouteBuilder app)
        {
            var group = app.MapGroup("/users").RequireAuthorization(Policies.AdminOrAbove);

            group.MapGet("/", async (
                ClaimsPrincipal caller,
                UserManager<ApplicationUser> userManager,
                MasterErpDbContext masterDb) =>
            {
                bool isSuperAdmin = caller.IsInRole(Roles.SuperAdmin);
                int.TryParse(caller.FindFirst("CompanyId")?.Value, out int callerCompanyId);

                var q = userManager.Users.AsNoTracking().AsQueryable();
                if (!isSuperAdmin && callerCompanyId > 0)
                    q = q.Where(u => u.CompanyId == callerCompanyId);

                var users = await q.OrderBy(u => u.FullName).ToListAsync();
                var result = new List<UserDto>();

                foreach (var u in users)
                {
                    var roles = await userManager.GetRolesAsync(u);
                    var claims = await userManager.GetClaimsAsync(u);
                    var branch = claims.FirstOrDefault(c => c.Type == "Branch")?.Value;
                    result.Add(new UserDto(u.Id, u.FullName, u.Email ?? "", u.CompanyId, branch, u.IsActive, roles.ToArray(), u.CreatedAt));
                }
                return Results.Ok(result);
            });

            group.MapGet("/companies", async (MasterErpDbContext masterDb) =>
                Results.Ok(await masterDb.Companies.AsNoTracking().Where(c => c.IsActive)
                    .Select(c => new { c.CompanyId, c.CompanyCode, c.CompanyName }).ToListAsync()));

            group.MapPost("/", async (
                CreateUserRequest req,
                ClaimsPrincipal caller,
                UserManager<ApplicationUser> userManager,
                ITenantDbContextFactory tenantFactory) =>
            {
                if (string.IsNullOrWhiteSpace(req.FullName) || string.IsNullOrWhiteSpace(req.Email) || string.IsNullOrWhiteSpace(req.Password))
                    throw new BusinessRuleException("Full name, email, and password are required.");
                if (!Roles.All.Contains(req.Role))
                    throw new BusinessRuleException("Invalid role specified.");

                bool isSuperAdmin = caller.IsInRole(Roles.SuperAdmin);
                if (!isSuperAdmin && req.Role == Roles.SuperAdmin)
                    throw new BusinessRuleException("Only a Super Admin can assign the Super Admin role.", 403);

                int.TryParse(caller.FindFirst("CompanyId")?.Value, out int callerCompanyId);
                int? companyId = isSuperAdmin ? (req.CompanyId ?? callerCompanyId) : callerCompanyId;

                var user = new ApplicationUser
                {
                    UserName = req.Email.Trim(),
                    Email = req.Email.Trim(),
                    FullName = req.FullName.Trim(),
                    CompanyId = companyId,
                    IsActive = true,
                    EmailConfirmed = true
                };

                var createRes = await userManager.CreateAsync(user, req.Password);
                if (!createRes.Succeeded)
                    throw new BusinessRuleException(string.Join(" ", createRes.Errors.Select(e => e.Description)));

                await userManager.AddToRoleAsync(user, req.Role);
                if (!string.IsNullOrWhiteSpace(req.Branch))
                    await userManager.AddClaimAsync(user, new Claim("Branch", req.Branch.Trim()));

                if (companyId.HasValue)
                {
                    try
                    {
                        await using var tdb = await tenantFactory.CreateAsync(companyId.Value);
                        StockLedger.Audit(tdb, caller.ToActor(), "User Created", "ApplicationUser", user.Id,
                            $"{user.FullName} ({user.Email}) • Role: {req.Role}");
                        await tdb.SaveChangesAsync();
                    }
                    catch { }
                }

                return Results.Created($"/users/{user.Id}", new UserDto(
                    user.Id, user.FullName, user.Email ?? "", user.CompanyId, req.Branch?.Trim(), user.IsActive, new[] { req.Role }, user.CreatedAt));
            });

            group.MapPut("/{userId}", async (
                string userId,
                UpdateUserRequest req,
                ClaimsPrincipal caller,
                UserManager<ApplicationUser> userManager,
                ITenantDbContextFactory tenantFactory) =>
            {
                var user = await userManager.FindByIdAsync(userId)
                    ?? throw BusinessRuleException.NotFound("User not found.");

                bool isSuperAdmin = caller.IsInRole(Roles.SuperAdmin);
                int.TryParse(caller.FindFirst("CompanyId")?.Value, out int callerCompanyId);
                if (!isSuperAdmin && user.CompanyId != callerCompanyId)
                    throw new BusinessRuleException("You can only manage users in your own company.", 403);

                if (!Roles.All.Contains(req.Role))
                    throw new BusinessRuleException("Invalid role specified.");
                if (!isSuperAdmin && req.Role == Roles.SuperAdmin)
                    throw new BusinessRuleException("Only a Super Admin can assign the Super Admin role.", 403);

                user.FullName = req.FullName.Trim();
                user.IsActive = req.IsActive;
                if (isSuperAdmin && req.CompanyId.HasValue) user.CompanyId = req.CompanyId;

                var upd = await userManager.UpdateAsync(user);
                if (!upd.Succeeded)
                    throw new BusinessRuleException(string.Join(" ", upd.Errors.Select(e => e.Description)));

                var currentRoles = await userManager.GetRolesAsync(user);
                if (currentRoles.Count > 0) await userManager.RemoveFromRolesAsync(user, currentRoles);
                await userManager.AddToRoleAsync(user, req.Role);

                var claims = await userManager.GetClaimsAsync(user);
                var existingBranch = claims.FirstOrDefault(c => c.Type == "Branch");
                if (existingBranch != null) await userManager.RemoveClaimAsync(user, existingBranch);
                if (!string.IsNullOrWhiteSpace(req.Branch))
                    await userManager.AddClaimAsync(user, new Claim("Branch", req.Branch.Trim()));

                if (user.CompanyId.HasValue)
                {
                    try
                    {
                        await using var tdb = await tenantFactory.CreateAsync(user.CompanyId.Value);
                        StockLedger.Audit(tdb, caller.ToActor(), "User Updated", "ApplicationUser", user.Id,
                            $"{user.FullName} • Role: {req.Role} • Active: {user.IsActive}");
                        await tdb.SaveChangesAsync();
                    }
                    catch { }
                }

                return Results.Ok(new UserDto(
                    user.Id, user.FullName, user.Email ?? "", user.CompanyId, req.Branch?.Trim(), user.IsActive, new[] { req.Role }, user.CreatedAt));
            });

            group.MapPost("/{userId}/reset-password", async (
                string userId,
                ResetPasswordRequest req,
                ClaimsPrincipal caller,
                UserManager<ApplicationUser> userManager,
                ITenantDbContextFactory tenantFactory) =>
            {
                if (string.IsNullOrWhiteSpace(req.NewPassword))
                    throw new BusinessRuleException("New password is required.");

                var user = await userManager.FindByIdAsync(userId)
                    ?? throw BusinessRuleException.NotFound("User not found.");

                bool isSuperAdmin = caller.IsInRole(Roles.SuperAdmin);
                int.TryParse(caller.FindFirst("CompanyId")?.Value, out int callerCompanyId);
                if (!isSuperAdmin && user.CompanyId != callerCompanyId)
                    throw new BusinessRuleException("You can only reset passwords for users in your own company.", 403);

                var token = await userManager.GeneratePasswordResetTokenAsync(user);
                var res = await userManager.ResetPasswordAsync(user, token, req.NewPassword);
                if (!res.Succeeded)
                    throw new BusinessRuleException(string.Join(" ", res.Errors.Select(e => e.Description)));

                if (user.CompanyId.HasValue)
                {
                    try
                    {
                        await using var tdb = await tenantFactory.CreateAsync(user.CompanyId.Value);
                        StockLedger.Audit(tdb, caller.ToActor(), "Password Reset", "ApplicationUser", user.Id, user.Email);
                        await tdb.SaveChangesAsync();
                    }
                    catch { }
                }

                return Results.NoContent();
            });

            // Activity logs for the tenant
            app.MapGet("/tenant/{companyId:int}/audit-logs", async (
                int companyId, int? take, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                return Results.Ok(await db.AuditLogs.AsNoTracking()
                    .OrderByDescending(a => a.Timestamp)
                    .Take(Math.Clamp(take ?? 500, 1, 2000))
                    .ToListAsync());
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.AdminOrAbove);
        }
    }
}

