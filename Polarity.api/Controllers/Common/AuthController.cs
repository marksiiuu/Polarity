using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Polarity.api.DTOs;
using Polarity.api.Security;
using Polarity.domain.entities;
using Polarity.infrastructure.data;
using Polarity.infrastructure.services;

namespace Polarity.api.Controllers
{
    public record ChangePasswordRequest(string CurrentPassword, string NewPassword);

    [ApiController]
    [Route("auth")]
    public class AuthController : ControllerBase
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IConfiguration _configuration;
        private readonly TenantModuleService _moduleService;
        private readonly MasterErpDbContext _masterDb;
        private readonly ITenantDbContextFactory _tenantFactory;

        public AuthController(
            UserManager<ApplicationUser> userManager,
            IConfiguration configuration,
            TenantModuleService moduleService,
            MasterErpDbContext masterDb,
            ITenantDbContextFactory tenantFactory)
        {
            _userManager = userManager;
            _configuration = configuration;
            _moduleService = moduleService;
            _masterDb = masterDb;
            _tenantFactory = tenantFactory;
        }

        [HttpPost("login")]
        public async Task<IActionResult> Login([FromBody] LoginRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
                return BadRequest("Email and password are required.");

            var user = await _userManager.FindByEmailAsync(request.Email.Trim());
            if (user == null || !user.IsActive)
                return Unauthorized();

            bool passwordValid = await _userManager.CheckPasswordAsync(user, request.Password);
            if (!passwordValid)
                return Unauthorized();

            var roles = await _userManager.GetRolesAsync(user);
            var userClaims = await _userManager.GetClaimsAsync(user);

            string? companyName = null;
            string subscriptionStatus = "Active";
            bool isCancelledAdminOnly = false;
            if (user.CompanyId.HasValue)
            {
                var company = await _masterDb.Companies.AsNoTracking().FirstOrDefaultAsync(c => c.CompanyId == user.CompanyId.Value);
                if (company == null || !company.IsActive)
                    throw new BusinessRuleException("Your company account is currently inactive. Please contact the Super Admin.", 403);
                companyName = company.CompanyName;

                var activeSub = await _masterDb.TenantSubscriptions.AsNoTracking()
                    .FirstOrDefaultAsync(s => s.CompanyId == user.CompanyId.Value);
                if (activeSub != null)
                {
                    subscriptionStatus = activeSub.Status;
                    if (activeSub.Status.Equals("Suspended", StringComparison.OrdinalIgnoreCase))
                        throw new BusinessRuleException("Your subscription is Suspended. Please contact the Super Admin.", 403);

                    if (activeSub.Status.Equals("Cancelled", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!roles.Contains(Roles.Administrator))
                            throw new BusinessRuleException("Your subscription is Cancelled. Please contact your Administrator or Super Admin to reactivate a plan.", 403);
                        isCancelledAdminOnly = true;
                    }
                }
            }

            string? jwtKey = _configuration["Jwt:Key"];
            if (string.IsNullOrWhiteSpace(jwtKey))
                return Problem("JWT key is not configured.");

            var enabledModules = !user.CompanyId.HasValue
                ? ErpModules.AllModules
                : isCancelledAdminOnly
                    ? new[] { ErpModules.Subscription }
                    : await _moduleService.GetEnabledModulesAsync(user.CompanyId.Value);

            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, user.Id),
                new Claim(ClaimTypes.Email, user.Email ?? ""),
                new Claim("FullName", user.FullName)
            };

            if (user.CompanyId.HasValue)
                claims.Add(new Claim("CompanyId", user.CompanyId.Value.ToString()));

            string? branchClaim = userClaims.FirstOrDefault(c => c.Type == "Branch")?.Value;
            if (!string.IsNullOrWhiteSpace(branchClaim))
                claims.Add(new Claim("Branch", branchClaim));
            foreach (var extraClaim in userClaims.Where(c => c.Type is "BranchId" or "CanReleaseFinance"))
                claims.Add(new Claim(extraClaim.Type, extraClaim.Value));

            foreach (var role in roles)
                claims.Add(new Claim(ClaimTypes.Role, role));

            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey));
            var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
            var expiration = DateTime.UtcNow.AddHours(8);

            var token = new JwtSecurityToken(
                issuer: _configuration["Jwt:Issuer"],
                audience: _configuration["Jwt:Audience"],
                claims: claims,
                expires: expiration,
                signingCredentials: credentials);

            string tokenString = new JwtSecurityTokenHandler().WriteToken(token);

            int? branchIdVal = int.TryParse(userClaims.FirstOrDefault(c => c.Type == "BranchId")?.Value, out int bId) ? bId : null;
            bool canReleaseFinance = userClaims.Any(c => c.Type == "CanReleaseFinance" && c.Value.Equals("true", StringComparison.OrdinalIgnoreCase));

            var loginActor = new Actor(user.Id, user.FullName, roles.FirstOrDefault() ?? "User", branchIdVal);
            AuditTrailService.RecordMaster(
                _masterDb, loginActor, "User Signed In", "Security", "ApplicationUser", user.Id, user.Email,
                newValues: AuditTrailService.Snapshot(new { user.CompanyId, Roles = roles, Branch = branchClaim }));
            await _masterDb.SaveChangesAsync();

            if (user.CompanyId.HasValue && !isCancelledAdminOnly)
            {
                try
                {
                    await using var tenantDb = await _tenantFactory.CreateAsync(user.CompanyId.Value);
                    AuditTrailService.Record(
                        tenantDb, loginActor, "User Signed In", "ApplicationUser", user.Id,
                        $"{user.FullName} ({user.Email}) signed in",
                        module: "Security", transactionReference: user.Email, branchId: branchIdVal);
                    await tenantDb.SaveChangesAsync();
                }
                catch { }
            }

            return Ok(new
            {
                token = tokenString,
                expiration,
                userId = user.Id,
                fullName = user.FullName,
                email = user.Email,
                companyId = user.CompanyId,
                companyName,
                branch = branchClaim,
                branchId = branchIdVal,
                canReleaseFinance,
                roles,
                mustChangePassword = user.MustChangePassword,
                subscriptionStatus,
                enabledModules
            });
        }

        [HttpPost("change-password")]
        [Authorize]
        public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest req)
        {
            if (string.IsNullOrWhiteSpace(req.CurrentPassword) || string.IsNullOrWhiteSpace(req.NewPassword))
                throw new BusinessRuleException("Current password and new password are required.");

            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrWhiteSpace(userId)) return Unauthorized();

            var user = await _userManager.FindByIdAsync(userId);
            if (user == null) return Unauthorized();

            var res = await _userManager.ChangePasswordAsync(user, req.CurrentPassword, req.NewPassword);
            if (!res.Succeeded)
                throw new BusinessRuleException(string.Join(" ", res.Errors.Select(e => e.Description)));

            user.MustChangePassword = false;
            await _userManager.UpdateAsync(user);

            var pwdRoles = await _userManager.GetRolesAsync(user);
            var pwdActor = new Actor(user.Id, user.FullName, pwdRoles.FirstOrDefault() ?? "User", null);
            AuditTrailService.RecordMaster(
                _masterDb, pwdActor, "Password Changed", "Security", "ApplicationUser", user.Id, user.Email);
            await _masterDb.SaveChangesAsync();
            if (user.CompanyId.HasValue)
            {
                try
                {
                    await using var tenantDb = await _tenantFactory.CreateAsync(user.CompanyId.Value);
                    AuditTrailService.Record(
                        tenantDb, pwdActor, "Password Changed", "ApplicationUser", user.Id,
                        $"{user.FullName} updated their account password",
                        module: "Security", transactionReference: user.Email);
                    await tenantDb.SaveChangesAsync();
                }
                catch { }
            }
            return NoContent();
        }
    }
}
