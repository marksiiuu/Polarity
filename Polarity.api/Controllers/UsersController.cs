using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Polarity.api.Security;
using Polarity.domain.entities;
using Polarity.infrastructure.data;
using Polarity.infrastructure.services;

namespace Polarity.api.Controllers
{
    public record UserDto(string Id, string FullName, string Email, int? CompanyId, string? Branch, bool IsActive, string[] Roles, DateTime CreatedAt, int? EmployeeId, bool MustChangePassword);
    public record CreateUserRequest(string FullName, string Email, string Password, string Role, int? CompanyId, string? Branch, int? EmployeeId);
    public record UpdateUserRequest(string FullName, string Role, int? CompanyId, string? Branch, bool IsActive);
    public record ResetPasswordRequest(string NewPassword);
    public record EmployeeAccountStatusDto(
        int EmployeeId, string EmployeeCode, string FullName, string? DepartmentName, string Position,
        string? EmailAddress, bool HasAccount, string? UserId, string? AccountEmail, string? Role,
        bool AccountIsActive, bool MustChangePassword);

    [ApiController]
    public class UsersController : ControllerBase
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly MasterErpDbContext _masterDb;
        private readonly ITenantDbContextFactory _tenantFactory;

        public UsersController(
            UserManager<ApplicationUser> userManager,
            MasterErpDbContext masterDb,
            ITenantDbContextFactory tenantFactory)
        {
            _userManager = userManager;
            _masterDb = masterDb;
            _tenantFactory = tenantFactory;
        }

        [HttpGet("users")]
        [Authorize(Policy = Policies.AdminOrAbove)]
        public async Task<IActionResult> GetUsers()
        {
            bool isSuperAdmin = User.IsInRole(Roles.SuperAdmin);
            int.TryParse(User.FindFirst("CompanyId")?.Value, out int callerCompanyId);

            var q = _userManager.Users.AsNoTracking().AsQueryable();
            if (!isSuperAdmin && callerCompanyId > 0)
                q = q.Where(u => u.CompanyId == callerCompanyId);

            var users = await q.OrderBy(u => u.FullName).ToListAsync();
            var result = new List<UserDto>();
            foreach (var u in users)
            {
                var roles = await _userManager.GetRolesAsync(u);
                var claims = await _userManager.GetClaimsAsync(u);
                var branch = claims.FirstOrDefault(c => c.Type == "Branch")?.Value;
                result.Add(new UserDto(u.Id, u.FullName, u.Email ?? "", u.CompanyId, branch, u.IsActive, roles.ToArray(), u.CreatedAt, u.EmployeeId, u.MustChangePassword));
            }
            return Ok(result);
        }

        [HttpGet("users/employees-status")]
        [Authorize(Policy = Policies.AdminOrAbove)]
        public async Task<IActionResult> GetEmployeeAccountsStatus([FromQuery] int? companyId)
        {
            bool isSuperAdmin = User.IsInRole(Roles.SuperAdmin);
            int.TryParse(User.FindFirst("CompanyId")?.Value, out int callerCompanyId);
            int targetCompanyId = isSuperAdmin && companyId.HasValue ? companyId.Value : callerCompanyId;

            await using var tdb = await _tenantFactory.CreateAsync(targetCompanyId);
            var employees = await tdb.Employees.AsNoTracking().OrderBy(e => e.EmployeeCode).ToListAsync();
            var users = await _userManager.Users.AsNoTracking()
                .Where(u => u.CompanyId == targetCompanyId)
                .ToListAsync();

            var list = new List<EmployeeAccountStatusDto>();
            foreach (var emp in employees)
            {
                var linked = users.FirstOrDefault(u => u.EmployeeId == emp.EmployeeId)
                          ?? (!string.IsNullOrWhiteSpace(emp.EmailAddress)
                              ? users.FirstOrDefault(u => string.Equals(u.Email, emp.EmailAddress, StringComparison.OrdinalIgnoreCase))
                              : null);

                string? role = null;
                if (linked != null)
                {
                    var roles = await _userManager.GetRolesAsync(linked);
                    role = roles.FirstOrDefault();
                }

                list.Add(new EmployeeAccountStatusDto(
                    emp.EmployeeId, emp.EmployeeCode, emp.FullName, emp.DepartmentName, emp.Position,
                    emp.EmailAddress, linked != null, linked?.Id, linked?.Email, role,
                    linked?.IsActive ?? false, linked?.MustChangePassword ?? false));
            }
            return Ok(list);
        }

        [HttpGet("users/companies")]
        [Authorize(Policy = Policies.AdminOrAbove)]
        public async Task<IActionResult> GetCompanies() =>
            Ok(await _masterDb.Companies.AsNoTracking().Where(c => c.IsActive)
                .Select(c => new { c.CompanyId, c.CompanyCode, c.CompanyName }).ToListAsync());

        [HttpPost("users")]
        [Authorize(Policy = Policies.AdminOrAbove)]
        public async Task<IActionResult> CreateUser([FromBody] CreateUserRequest req)
        {
            if (string.IsNullOrWhiteSpace(req.FullName) || string.IsNullOrWhiteSpace(req.Email) || string.IsNullOrWhiteSpace(req.Password))
                throw new BusinessRuleException("Full name, email, and password are required.");
            if (!req.Email.Trim().EndsWith("@polarity.com", StringComparison.OrdinalIgnoreCase))
                throw new BusinessRuleException("User email must use the @polarity.com domain.");
            if (!Roles.All.Contains(req.Role))
                throw new BusinessRuleException("Invalid role specified.");

            bool isSuperAdmin = User.IsInRole(Roles.SuperAdmin);
            if (!isSuperAdmin && req.Role == Roles.SuperAdmin)
                throw new BusinessRuleException("Only a Super Admin can assign the Super Admin role.", 403);

            int.TryParse(User.FindFirst("CompanyId")?.Value, out int callerCompanyId);
            int? companyId = isSuperAdmin ? (req.CompanyId ?? callerCompanyId) : callerCompanyId;

            if (req.EmployeeId.HasValue && companyId.HasValue)
            {
                bool alreadyLinked = await _userManager.Users
                    .AnyAsync(u => u.CompanyId == companyId && u.EmployeeId == req.EmployeeId.Value);
                if (alreadyLinked)
                    throw BusinessRuleException.Conflict("This employee already has a registered system account.");
            }

            var user = new ApplicationUser
            {
                UserName = req.Email.Trim(),
                Email = req.Email.Trim(),
                FullName = req.FullName.Trim(),
                CompanyId = companyId,
                EmployeeId = req.EmployeeId,
                MustChangePassword = true,
                IsActive = true,
                EmailConfirmed = true
            };

            var createRes = await _userManager.CreateAsync(user, req.Password);
            if (!createRes.Succeeded)
                throw new BusinessRuleException(string.Join(" ", createRes.Errors.Select(e => e.Description)));

            await _userManager.AddToRoleAsync(user, req.Role);
            if (!string.IsNullOrWhiteSpace(req.Branch))
                await _userManager.AddClaimAsync(user, new Claim("Branch", req.Branch.Trim()));

            if (companyId.HasValue)
            {
                try
                {
                    await using var tdb = await _tenantFactory.CreateAsync(companyId.Value);
                    StockLedger.Audit(tdb, User.ToActor(), "User Created", "ApplicationUser", user.Id,
                        $"{user.FullName} ({user.Email}) • Role: {req.Role}");
                    await tdb.SaveChangesAsync();
                }
                catch { }
            }

            return Created($"/users/{user.Id}", new UserDto(
                user.Id, user.FullName, user.Email ?? "", user.CompanyId, req.Branch?.Trim(), user.IsActive, new[] { req.Role }, user.CreatedAt, user.EmployeeId, user.MustChangePassword));
        }

        [HttpPut("users/{userId}")]
        [Authorize(Policy = Policies.AdminOrAbove)]
        public async Task<IActionResult> UpdateUser(string userId, [FromBody] UpdateUserRequest req)
        {
            var user = await _userManager.FindByIdAsync(userId)
                ?? throw BusinessRuleException.NotFound("User not found.");

            bool isSuperAdmin = User.IsInRole(Roles.SuperAdmin);
            int.TryParse(User.FindFirst("CompanyId")?.Value, out int callerCompanyId);
            if (!isSuperAdmin && user.CompanyId != callerCompanyId)
                throw new BusinessRuleException("You can only manage users in your own company.", 403);

            if (!Roles.All.Contains(req.Role)) throw new BusinessRuleException("Invalid role specified.");
            if (!isSuperAdmin && req.Role == Roles.SuperAdmin)
                throw new BusinessRuleException("Only a Super Admin can assign the Super Admin role.", 403);

            user.FullName = req.FullName.Trim();
            user.IsActive = req.IsActive;
            if (isSuperAdmin && req.CompanyId.HasValue) user.CompanyId = req.CompanyId;

            var upd = await _userManager.UpdateAsync(user);
            if (!upd.Succeeded)
                throw new BusinessRuleException(string.Join(" ", upd.Errors.Select(e => e.Description)));

            var currentRoles = await _userManager.GetRolesAsync(user);
            if (currentRoles.Count > 0) await _userManager.RemoveFromRolesAsync(user, currentRoles);
            await _userManager.AddToRoleAsync(user, req.Role);

            var claims = await _userManager.GetClaimsAsync(user);
            var existingBranch = claims.FirstOrDefault(c => c.Type == "Branch");
            if (existingBranch != null) await _userManager.RemoveClaimAsync(user, existingBranch);
            if (!string.IsNullOrWhiteSpace(req.Branch))
                await _userManager.AddClaimAsync(user, new Claim("Branch", req.Branch.Trim()));

            if (user.CompanyId.HasValue)
            {
                try
                {
                    await using var tdb = await _tenantFactory.CreateAsync(user.CompanyId.Value);
                    StockLedger.Audit(tdb, User.ToActor(), "User Updated", "ApplicationUser", user.Id,
                        $"{user.FullName} • Role: {req.Role} • Active: {user.IsActive}");
                    await tdb.SaveChangesAsync();
                }
                catch { }
            }

            return Ok(new UserDto(
                user.Id, user.FullName, user.Email ?? "", user.CompanyId, req.Branch?.Trim(), user.IsActive, new[] { req.Role }, user.CreatedAt, user.EmployeeId, user.MustChangePassword));
        }

        [HttpPost("users/{userId}/reset-password")]
        [Authorize(Policy = Policies.AdminOrAbove)]
        public async Task<IActionResult> ResetPassword(string userId, [FromBody] ResetPasswordRequest req)
        {
            if (string.IsNullOrWhiteSpace(req.NewPassword))
                throw new BusinessRuleException("New password is required.");

            var user = await _userManager.FindByIdAsync(userId)
                ?? throw BusinessRuleException.NotFound("User not found.");

            bool isSuperAdmin = User.IsInRole(Roles.SuperAdmin);
            int.TryParse(User.FindFirst("CompanyId")?.Value, out int callerCompanyId);
            if (!isSuperAdmin && user.CompanyId != callerCompanyId)
                throw new BusinessRuleException("You can only reset passwords for users in your own company.", 403);

            var token = await _userManager.GeneratePasswordResetTokenAsync(user);
            var res = await _userManager.ResetPasswordAsync(user, token, req.NewPassword);
            if (!res.Succeeded)
                throw new BusinessRuleException(string.Join(" ", res.Errors.Select(e => e.Description)));

            user.MustChangePassword = true;
            await _userManager.UpdateAsync(user);

            if (user.CompanyId.HasValue)
            {
                try
                {
                    await using var tdb = await _tenantFactory.CreateAsync(user.CompanyId.Value);
                    StockLedger.Audit(tdb, User.ToActor(), "Password Reset", "ApplicationUser", user.Id, user.Email);
                    await tdb.SaveChangesAsync();
                }
                catch { }
            }

            return NoContent();
        }

        [HttpGet("tenant/{companyId:int}/audit-logs")]
        [Authorize(Policy = Policies.TenantAccess)]
    [Authorize(Policy = Policies.AdminOrAbove)]
        public async Task<IActionResult> GetAuditLogs(int companyId, [FromQuery] int? take)
        {
            await using var db = await _tenantFactory.CreateAsync(companyId);
            return Ok(await db.AuditLogs.AsNoTracking()
                .OrderByDescending(a => a.Timestamp)
                .Take(Math.Clamp(take ?? 500, 1, 2000))
                .ToListAsync());
        }
    }
}

