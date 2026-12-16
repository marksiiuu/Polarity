using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Polarity.api.Security;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.infrastructure.data;
using Polarity.infrastructure.services;

namespace Polarity.api.Controllers
{
    public record UserDto(string Id, string FullName, string Email, int? CompanyId, string? Branch, bool IsActive, string[] Roles, DateTime CreatedAt, int? EmployeeId, bool MustChangePassword, bool CanReleaseFinance = false);
    public record CreateUserRequest(string FullName, string Email, string Password, string Role, int? CompanyId, string? Branch, int? EmployeeId, bool CanReleaseFinance = false);
    public record UpdateUserRequest(string FullName, string Role, int? CompanyId, string? Branch, bool IsActive, bool CanReleaseFinance = false);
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
        private readonly AuditTrailService _audit;
        private readonly ILogger<UsersController> _logger;

        public UsersController(
            UserManager<ApplicationUser> userManager,
            MasterErpDbContext masterDb,
            ITenantDbContextFactory tenantFactory,
            AuditTrailService audit,
            ILogger<UsersController> logger)
        {
            _userManager = userManager;
            _masterDb = masterDb;
            _tenantFactory = tenantFactory;
            _audit = audit;
            _logger = logger;
        }

        private static bool IsPlatformUserRole(string? role) =>
            string.Equals(role, Roles.Administrator, StringComparison.OrdinalIgnoreCase)
            || string.Equals(role, Roles.SuperAdmin, StringComparison.OrdinalIgnoreCase);

        [HttpGet("users")]
        [Authorize(Policy = Policies.AdminOrAbove)]
        public async Task<IActionResult> GetUsers()
        {
            bool isSuperAdmin = User.IsInRole(Roles.SuperAdmin);
            int.TryParse(User.FindFirst("CompanyId")?.Value, out int callerCompanyId);
            if (!isSuperAdmin && callerCompanyId <= 0)
                return Forbid();

            var q = _masterDb.Users.AsNoTracking().AsQueryable();
            if (!isSuperAdmin)
                q = q.Where(u => u.CompanyId == callerCompanyId);

            var users = await q.OrderBy(u => u.FullName).ToListAsync();
            var userIds = users.Select(u => u.Id).ToList();

            var rolePairs = await (
                from ur in _masterDb.UserRoles.AsNoTracking()
                join r in _masterDb.Roles.AsNoTracking() on ur.RoleId equals r.Id
                where userIds.Contains(ur.UserId)
                select new { ur.UserId, r.Name }).ToListAsync();
            var roleMap = rolePairs.GroupBy(x => x.UserId)
                .ToDictionary(g => g.Key, g => g.Select(x => x.Name ?? "").Where(x => x != "").ToArray());

            if (isSuperAdmin)
            {
                users = users
                    .Where(u => roleMap.TryGetValue(u.Id, out var rls) && rls.Any(IsPlatformUserRole))
                    .ToList();
                userIds = users.Select(u => u.Id).ToList();
            }

            var branchPairs = await _masterDb.UserClaims.AsNoTracking()
                .Where(c => userIds.Contains(c.UserId) && (c.ClaimType == "Branch" || c.ClaimType == "CanReleaseFinance"))
                .Select(c => new { c.UserId, c.ClaimType, c.ClaimValue })
                .ToListAsync();
            var branchMap = branchPairs.Where(c => c.ClaimType == "Branch").GroupBy(x => x.UserId)
                .ToDictionary(g => g.Key, g => g.First().ClaimValue);
            var finReleaseSet = branchPairs
                .Where(c => c.ClaimType == "CanReleaseFinance" && c.ClaimValue == "true")
                .Select(c => c.UserId)
                .ToHashSet();

            var result = users.Select(u => new UserDto(
                u.Id,
                u.FullName,
                u.Email ?? "",
                u.CompanyId,
                branchMap.TryGetValue(u.Id, out var br) ? br : null,
                u.IsActive,
                roleMap.TryGetValue(u.Id, out var rls) ? rls : Array.Empty<string>(),
                u.CreatedAt,
                u.EmployeeId,
                u.MustChangePassword,
                finReleaseSet.Contains(u.Id))).ToList();

            return Ok(result);
        }

        [HttpGet("users/employees-status")]
        [Authorize(Policy = Policies.AdminOrAbove)]
        public async Task<IActionResult> GetEmployeeAccountsStatus([FromQuery] int? companyId)
        {
            bool isSuperAdmin = User.IsInRole(Roles.SuperAdmin);
            int.TryParse(User.FindFirst("CompanyId")?.Value, out int callerCompanyId);
            int targetCompanyId = isSuperAdmin && companyId.HasValue ? companyId.Value : callerCompanyId;
            if (targetCompanyId <= 0)
                return Forbid();

            await using var tdb = await _tenantFactory.CreateAsync(targetCompanyId);
            var employees = await tdb.Employees.AsNoTracking().OrderBy(e => e.EmployeeCode).ToListAsync();
            var users = await _masterDb.Users.AsNoTracking()
                .Where(u => u.CompanyId == targetCompanyId)
                .ToListAsync();
            var userIds = users.Select(u => u.Id).ToList();
            var rolePairs = userIds.Count == 0
                ? new Dictionary<string, string?>()
                : (await (from ur in _masterDb.UserRoles.AsNoTracking()
                          join r in _masterDb.Roles.AsNoTracking() on ur.RoleId equals r.Id
                          where userIds.Contains(ur.UserId)
                          select new { ur.UserId, r.Name }).ToListAsync())
                    .GroupBy(x => x.UserId)
                    .ToDictionary(g => g.Key, g => (string?)g.First().Name);

            var list = new List<EmployeeAccountStatusDto>();
            foreach (var emp in employees)
            {
                var linked = users.FirstOrDefault(u => u.EmployeeId == emp.EmployeeId)
                          ?? (!string.IsNullOrWhiteSpace(emp.EmailAddress)
                              ? users.FirstOrDefault(u => string.Equals(u.Email, emp.EmailAddress, StringComparison.OrdinalIgnoreCase))
                              : null);

                string? role = linked != null && rolePairs.TryGetValue(linked.Id, out var rn) ? rn : null;

                list.Add(new EmployeeAccountStatusDto(
                    emp.EmployeeId, emp.EmployeeCode, emp.FullName, emp.DepartmentName, emp.Position,
                    emp.EmailAddress, linked != null, linked?.Id, linked?.Email, role,
                    linked?.IsActive ?? false, linked?.MustChangePassword ?? false));
            }
            return Ok(list);
        }

        [HttpGet("users/companies")]
        [Authorize(Policy = Policies.AdminOrAbove)]
        public async Task<IActionResult> GetCompanies()
        {
            bool isSuperAdmin = User.IsInRole(Roles.SuperAdmin);
            int.TryParse(User.FindFirst("CompanyId")?.Value, out int callerCompanyId);
            if (!isSuperAdmin && callerCompanyId <= 0)
                return Forbid();

            var q = _masterDb.Companies.AsNoTracking().Where(c => c.IsActive);
            if (!isSuperAdmin)
                q = q.Where(c => c.CompanyId == callerCompanyId);

            return Ok(await q.Select(c => new { c.CompanyId, c.CompanyCode, c.CompanyName }).ToListAsync());
        }

        [HttpPost("users")]
        [Authorize(Policy = Policies.AdminOrAbove)]
        public async Task<IActionResult> CreateUser([FromBody] CreateUserRequest req)
        {
            string fullNameClean = PersonNameValidator.NormalizeOrThrow(req.FullName, "Full name");
            if (string.IsNullOrWhiteSpace(req.Email) || string.IsNullOrWhiteSpace(req.Password))
                throw new BusinessRuleException("Full name, email, and password are required.");
            if (!req.Email.Trim().EndsWith("@polarity.com", StringComparison.OrdinalIgnoreCase))
                throw new BusinessRuleException("User email must use the @polarity.com domain.");
            if (!Roles.All.Contains(req.Role))
                throw new BusinessRuleException("Invalid role specified.");

            bool isSuperAdmin = User.IsInRole(Roles.SuperAdmin);
            if (!isSuperAdmin && req.Role == Roles.SuperAdmin)
                throw new BusinessRuleException("Only a Super Admin can assign the Super Admin role.", 403);
            if (isSuperAdmin && !IsPlatformUserRole(req.Role))
                throw new BusinessRuleException("Super Admin Platform Users can only create Administrator or Super Admin accounts. Create Manager or Staff users inside each tenant.", 403);

            int.TryParse(User.FindFirst("CompanyId")?.Value, out int callerCompanyId);
            if (!isSuperAdmin && callerCompanyId <= 0)
                return Forbid();
            int? companyId = isSuperAdmin ? req.CompanyId : callerCompanyId;

            if (companyId.HasValue)
            {
                var sub = await _masterDb.TenantSubscriptions.AsNoTracking()
                    .FirstOrDefaultAsync(s => s.CompanyId == companyId.Value);
                if (sub != null && sub.MaxUsers > 0)
                {
                    int activeUserCount = await _masterDb.Users.AsNoTracking()
                        .CountAsync(u => u.CompanyId == companyId.Value && u.IsActive);
                    if (activeUserCount >= sub.MaxUsers)
                        throw new BusinessRuleException($"Subscription seat limit reached ({activeUserCount}/{sub.MaxUsers} users). Upgrade your plan to add more accounts.");
                }
            }

            int? resolvedBranchId = null;
            if (req.EmployeeId.HasValue && companyId.HasValue)
            {
                bool alreadyLinked = await _userManager.Users
                    .AnyAsync(u => u.CompanyId == companyId && u.EmployeeId == req.EmployeeId.Value);
                if (alreadyLinked)
                    throw BusinessRuleException.Conflict("This employee already has a registered system account.");

                await using var checkDb = await _tenantFactory.CreateAsync(companyId.Value);
                var empExists = await checkDb.Employees.AsNoTracking()
                    .AnyAsync(e => e.EmployeeId == req.EmployeeId.Value);
                if (!empExists)
                    throw BusinessRuleException.NotFound($"Employee #{req.EmployeeId.Value} was not found in company #{companyId.Value}.");
            }

            if (!string.IsNullOrWhiteSpace(req.Branch) && companyId.HasValue)
            {
                await using var bdb = await _tenantFactory.CreateAsync(companyId.Value);
                string brKey = req.Branch.Trim();
                var br = await bdb.Branches.AsNoTracking()
                    .FirstOrDefaultAsync(b => b.BranchName == brKey || b.BranchCode == brKey);
                if (br == null && brKey.Equals("Main Branch", StringComparison.OrdinalIgnoreCase))
                    br = await bdb.Branches.AsNoTracking().OrderByDescending(b => b.IsHeadOffice).ThenBy(b => b.BranchId).FirstOrDefaultAsync();
                resolvedBranchId = br?.BranchId;
            }

            var user = new ApplicationUser
            {
                UserName = req.Email.Trim(),
                Email = req.Email.Trim(),
                FullName = fullNameClean,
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
            if (resolvedBranchId.HasValue)
                await _userManager.AddClaimAsync(user, new Claim("BranchId", resolvedBranchId.Value.ToString()));
            if (req.CanReleaseFinance)
                await _userManager.AddClaimAsync(user, new Claim("CanReleaseFinance", "true"));

            var actor = User.ToActor();
            AuditTrailService.RecordMaster(_masterDb, actor, "User Created", "User Management", "ApplicationUser",
                user.Id, user.Email, newValues: AuditTrailService.Snapshot(new { user.FullName, user.Email, req.Role, CompanyId = companyId, req.Branch }));
            await _masterDb.SaveChangesAsync();

            if (companyId.HasValue)
            {
                try
                {
                    await using var tdb = await _tenantFactory.CreateAsync(companyId.Value);
                    AuditTrailService.Record(tdb, actor, "User Created", "ApplicationUser", user.Id,
                        $"{user.FullName} ({user.Email}) • Role: {req.Role}",
                        module: "User Management", transactionReference: user.Email,
                        newValues: AuditTrailService.Snapshot(new { user.FullName, user.Email, req.Role, req.Branch, user.EmployeeId }),
                        branchId: resolvedBranchId);
                    await tdb.SaveChangesAsync();
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed writing tenant audit log after user creation for CompanyId {CompanyId}.", companyId);
                }
            }

            return Created($"/users/{user.Id}", new UserDto(
                user.Id, user.FullName, user.Email ?? "", user.CompanyId, req.Branch?.Trim(), user.IsActive, new[] { req.Role }, user.CreatedAt, user.EmployeeId, user.MustChangePassword, req.CanReleaseFinance));
        }

        [HttpPut("users/{userId}")]
        [Authorize(Policy = Policies.AdminOrAbove)]
        public async Task<IActionResult> UpdateUser(string userId, [FromBody] UpdateUserRequest req)
        {
            string fullNameClean = PersonNameValidator.NormalizeOrThrow(req.FullName, "Full name");

            var user = await _userManager.FindByIdAsync(userId)
                ?? throw BusinessRuleException.NotFound("User not found.");

            bool isSuperAdmin = User.IsInRole(Roles.SuperAdmin);
            int.TryParse(User.FindFirst("CompanyId")?.Value, out int callerCompanyId);
            if (!isSuperAdmin && (callerCompanyId <= 0 || user.CompanyId != callerCompanyId))
                throw new BusinessRuleException("You can only manage users in your own company.", 403);

            var currentRoles = await _userManager.GetRolesAsync(user);
            if (!isSuperAdmin && currentRoles.Contains(Roles.SuperAdmin))
                throw new BusinessRuleException("You do not have permission to modify a Super Admin account.", 403);
            if (isSuperAdmin && currentRoles.Count > 0 && !currentRoles.Any(IsPlatformUserRole))
                throw new BusinessRuleException("Super Admin Platform Users only manages Administrator and Super Admin accounts.", 403);

            if (!Roles.All.Contains(req.Role)) throw new BusinessRuleException("Invalid role specified.");
            if (!isSuperAdmin && req.Role == Roles.SuperAdmin)
                throw new BusinessRuleException("Only a Super Admin can assign the Super Admin role.", 403);
            if (isSuperAdmin && !IsPlatformUserRole(req.Role))
                throw new BusinessRuleException("Super Admin Platform Users only assigns Administrator or Super Admin roles.", 403);

            string? callerId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (string.Equals(callerId, user.Id, StringComparison.OrdinalIgnoreCase) && !req.IsActive)
                throw new BusinessRuleException("You cannot deactivate your own active account.");

            var oldSnap = AuditTrailService.Snapshot(new { user.FullName, user.IsActive, Roles = currentRoles });
            user.FullName = fullNameClean;
            user.IsActive = req.IsActive;
            if (isSuperAdmin) user.CompanyId = req.CompanyId;

            var upd = await _userManager.UpdateAsync(user);
            if (!upd.Succeeded)
                throw new BusinessRuleException(string.Join(" ", upd.Errors.Select(e => e.Description)));

            if (currentRoles.Count > 0) await _userManager.RemoveFromRolesAsync(user, currentRoles);
            await _userManager.AddToRoleAsync(user, req.Role);

            var claims = await _userManager.GetClaimsAsync(user);
            foreach (var c in claims.Where(c => c.Type is "Branch" or "BranchId" or "CanReleaseFinance").ToList())
                await _userManager.RemoveClaimAsync(user, c);

            if (req.CanReleaseFinance)
                await _userManager.AddClaimAsync(user, new Claim("CanReleaseFinance", "true"));

            int? resolvedBranchId = null;
            if (!string.IsNullOrWhiteSpace(req.Branch))
            {
                await _userManager.AddClaimAsync(user, new Claim("Branch", req.Branch.Trim()));
                if (user.CompanyId.HasValue)
                {
                    await using var bdb = await _tenantFactory.CreateAsync(user.CompanyId.Value);
                    string brKey = req.Branch.Trim();
                    var br = await bdb.Branches.AsNoTracking()
                        .FirstOrDefaultAsync(b => b.BranchName == brKey || b.BranchCode == brKey);
                    if (br == null && brKey.Equals("Main Branch", StringComparison.OrdinalIgnoreCase))
                        br = await bdb.Branches.AsNoTracking().OrderByDescending(b => b.IsHeadOffice).ThenBy(b => b.BranchId).FirstOrDefaultAsync();
                    if (br != null)
                    {
                        resolvedBranchId = br.BranchId;
                        await _userManager.AddClaimAsync(user, new Claim("BranchId", br.BranchId.ToString()));
                    }
                }
            }

            var actor = User.ToActor();
            var newSnap = AuditTrailService.Snapshot(new { user.FullName, user.IsActive, Role = req.Role, req.Branch });
            AuditTrailService.RecordMaster(_masterDb, actor, "User Updated", "User Management", "ApplicationUser",
                user.Id, user.Email, oldValues: oldSnap, newValues: newSnap);
            await _masterDb.SaveChangesAsync();

            if (user.CompanyId.HasValue)
            {
                try
                {
                    await using var tdb = await _tenantFactory.CreateAsync(user.CompanyId.Value);
                    AuditTrailService.Record(tdb, actor, "User Updated", "ApplicationUser", user.Id,
                        $"{user.FullName} • Role: {req.Role} • Active: {user.IsActive}",
                        module: "User Management", transactionReference: user.Email,
                        oldValues: oldSnap, newValues: newSnap, branchId: resolvedBranchId);
                    await tdb.SaveChangesAsync();
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed writing tenant audit log after user update for CompanyId {CompanyId}.", user.CompanyId);
                }
            }

            return Ok(new UserDto(
                user.Id, user.FullName, user.Email ?? "", user.CompanyId, req.Branch?.Trim(), user.IsActive, new[] { req.Role }, user.CreatedAt, user.EmployeeId, user.MustChangePassword, req.CanReleaseFinance));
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
            if (isSuperAdmin)
            {
                var targetRoles = await _userManager.GetRolesAsync(user);
                if (targetRoles.Count > 0 && !targetRoles.Any(IsPlatformUserRole))
                    throw new BusinessRuleException("Super Admin Platform Users only resets passwords for Administrator or Super Admin accounts.", 403);
            }

            var token = await _userManager.GeneratePasswordResetTokenAsync(user);
            var res = await _userManager.ResetPasswordAsync(user, token, req.NewPassword);
            if (!res.Succeeded)
                throw new BusinessRuleException(string.Join(" ", res.Errors.Select(e => e.Description)));

            user.MustChangePassword = true;
            await _userManager.UpdateAsync(user);

            var actor = User.ToActor();
            AuditTrailService.RecordMaster(_masterDb, actor, "Password Reset", "User Management", "ApplicationUser",
                user.Id, user.Email, reason: "Administrator password reset");
            await _masterDb.SaveChangesAsync();

            if (user.CompanyId.HasValue)
            {
                try
                {
                    await using var tdb = await _tenantFactory.CreateAsync(user.CompanyId.Value);
                    AuditTrailService.Record(tdb, actor, "Password Reset", "ApplicationUser", user.Id, user.Email,
                        module: "User Management", transactionReference: user.Email, reason: "Administrator password reset");
                    await tdb.SaveChangesAsync();
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed writing tenant audit log after password reset for CompanyId {CompanyId}.", user.CompanyId);
                }
            }

            return NoContent();
        }

        [HttpGet("tenant/{companyId:int}/audit-logs")]
        [Authorize(Policy = Policies.TenantAccess)]
        [Authorize(Policy = Policies.AdminOrAbove)]
        public async Task<IActionResult> GetAuditLogs(
            int companyId,
            [FromQuery] DateTime? from,
            [FromQuery] DateTime? to,
            [FromQuery] string? user,
            [FromQuery] string? module,
            [FromQuery] string? action,
            [FromQuery] int? branchId,
            [FromQuery] string? transactionRef,
            [FromQuery] string? search,
            [FromQuery] int? take)
        {
            await using var db = await _tenantFactory.CreateAsync(companyId);
            var items = await _audit.QueryAsync(
                db,
                from?.ToUniversalTime(),
                to?.ToUniversalTime(),
                user, module, action, branchId, transactionRef, search,
                take ?? 500);
            return Ok(items);
        }

        [HttpGet("tenant/{companyId:int}/audit-logs/entity/{entityType}/{entityId}")]
        [Authorize(Policy = Policies.TenantAccess)]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> GetTransactionTimeline(
            int companyId, string entityType, string entityId, [FromQuery] string? transactionRef)
        {
            await using var db = await _tenantFactory.CreateAsync(companyId);
            return Ok(await _audit.GetTimelineAsync(db, entityType, entityId, transactionRef));
        }
    }
}

