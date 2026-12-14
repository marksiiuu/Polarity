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
    public record CreateTenantRequest(
        string CompanyCode,
        string CompanyName,
        string EnterpriseTier,
        string ServerName,
        string DatabaseName,
        string CredentialKey,
        string PlanName,
        string BillingCycle,
        decimal MonthlyPrice,
        int MaxUsers,
        string? AdminFullName,
        string? AdminEmail,
        string? AdminPassword);

    public record UpdateTenantRequest(string CompanyName, string EnterpriseTier, bool IsActive);

    public record UpdateSubscriptionRequest(
        string PlanName,
        string BillingCycle,
        decimal MonthlyPrice,
        string Status,
        DateTime RenewalDate,
        int MaxUsers,
        string? Notes);

    [ApiController]
    [Route("admin")]
    [Authorize(Roles = Roles.SuperAdmin)]
    public class SubscriptionsController : ControllerBase
    {
        private readonly MasterErpDbContext _masterDb;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly TenantModuleService _moduleService;
        private readonly CloudBackupService _cloudBackup;

        public SubscriptionsController(
            MasterErpDbContext masterDb,
            UserManager<ApplicationUser> userManager,
            TenantModuleService moduleService,
            CloudBackupService cloudBackup)
        {
            _masterDb = masterDb;
            _userManager = userManager;
            _moduleService = moduleService;
            _cloudBackup = cloudBackup;
        }

        // ---------------- Tenants ----------------
        [HttpGet("tenants")]
        public async Task<IActionResult> GetTenants()
        {
            await _moduleService.EnsureSeededAsync();
            var companies = await _masterDb.Companies.AsNoTracking().OrderBy(c => c.CompanyId).ToListAsync();
            var dbs = await _masterDb.CompanyDatabases.AsNoTracking().ToListAsync();
            var subs = await _masterDb.TenantSubscriptions.AsNoTracking().ToListAsync();
            var userCounts = await _masterDb.Users.AsNoTracking()
                .Where(u => u.CompanyId != null)
                .GroupBy(u => u.CompanyId!.Value)
                .Select(g => new { CompanyId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.CompanyId, x => x.Count);

            var result = companies.Select(c =>
            {
                var db = dbs.FirstOrDefault(d => d.CompanyId == c.CompanyId);
                var sub = subs.FirstOrDefault(s => s.CompanyId == c.CompanyId);
                userCounts.TryGetValue(c.CompanyId, out int uCount);
                return new
                {
                    c.CompanyId,
                    c.CompanyCode,
                    c.CompanyName,
                    c.EnterpriseTier,
                    c.IsActive,
                    c.CreatedAt,
                    ServerName = db?.ServerName ?? "—",
                    DatabaseName = db?.DatabaseName ?? "—",
                    CredentialKey = db?.CredentialKey ?? "—",
                    PlanName = sub?.PlanName ?? c.EnterpriseTier,
                    SubscriptionStatus = sub?.Status ?? "Active",
                    MonthlyPrice = sub?.MonthlyPrice ?? 0m,
                    RenewalDate = sub?.RenewalDate,
                    UserCount = uCount
                };
            });

            return Ok(result);
        }

        [HttpPost("tenants")]
        public async Task<IActionResult> CreateTenant([FromBody] CreateTenantRequest req)
        {
            if (string.IsNullOrWhiteSpace(req.CompanyCode) || string.IsNullOrWhiteSpace(req.CompanyName))
                throw new BusinessRuleException("Company code and name are required.");

            string code = req.CompanyCode.Trim().ToUpperInvariant();
            if (await _masterDb.Companies.AnyAsync(c => c.CompanyCode == code))
                throw BusinessRuleException.Conflict($"Company code '{code}' already exists.");

            await using var tx = await _masterDb.Database.BeginTransactionAsync();

            string resolvedTier = SubscriptionPlans.All.Contains(req.EnterpriseTier)
                ? req.EnterpriseTier
                : SubscriptionPlans.MicroEnterprise;

            var company = new Company
            {
                CompanyCode = code,
                CompanyName = req.CompanyName.Trim(),
                EnterpriseTier = resolvedTier,
                IsActive = true,
                CreatedAt = DateTime.UtcNow
            };
            _masterDb.Companies.Add(company);
            await _masterDb.SaveChangesAsync();

            if (!string.IsNullOrWhiteSpace(req.ServerName) && !string.IsNullOrWhiteSpace(req.DatabaseName))
            {
                _masterDb.CompanyDatabases.Add(new CompanyDatabase
                {
                    CompanyId = company.CompanyId,
                    ServerName = req.ServerName.Trim(),
                    DatabaseName = req.DatabaseName.Trim(),
                    CredentialKey = string.IsNullOrWhiteSpace(req.CredentialKey) ? code : req.CredentialKey.Trim(),
                    IsActive = true
                });
            }

            string resolvedPlan = SubscriptionPlans.All.Contains(req.PlanName) ? req.PlanName : resolvedTier;
            _masterDb.TenantSubscriptions.Add(new TenantSubscription
            {
                CompanyId = company.CompanyId,
                PlanName = resolvedPlan,
                BillingCycle = string.IsNullOrWhiteSpace(req.BillingCycle) ? "Monthly" : req.BillingCycle.Trim(),
                MonthlyPrice = SubscriptionPlans.GetMonthlyPrice(resolvedPlan),
                Status = "Active",
                StartDate = DateTime.UtcNow,
                RenewalDate = req.BillingCycle == "Annual" ? DateTime.UtcNow.AddYears(1) : DateTime.UtcNow.AddMonths(1),
                MaxUsers = req.MaxUsers > 0 ? req.MaxUsers : SubscriptionPlans.GetDefaultMaxUsers(resolvedPlan)
            });

            await _masterDb.SaveChangesAsync();
            await tx.CommitAsync();

            TenantModuleService.InvalidateSeedCache();
            await _moduleService.EnsureSeededAsync();

            if (!string.IsNullOrWhiteSpace(req.AdminEmail) && !string.IsNullOrWhiteSpace(req.AdminPassword))
            {
                if (!req.AdminEmail.Trim().EndsWith("@polarity.com", StringComparison.OrdinalIgnoreCase))
                    throw new BusinessRuleException("Admin email must use the @polarity.com domain.");
                var admin = new ApplicationUser
                {
                    UserName = req.AdminEmail.Trim(),
                    Email = req.AdminEmail.Trim(),
                    FullName = string.IsNullOrWhiteSpace(req.AdminFullName) ? $"{company.CompanyName} Admin" : req.AdminFullName.Trim(),
                    CompanyId = company.CompanyId,
                    IsActive = true,
                    EmailConfirmed = true
                };
                var res = await _userManager.CreateAsync(admin, req.AdminPassword);
                if (!res.Succeeded)
                    throw new BusinessRuleException("Tenant created, but failed to create admin user: " +
                        string.Join(" ", res.Errors.Select(e => e.Description)));
                await _userManager.AddToRoleAsync(admin, Roles.Administrator);
            }

            return Created($"/admin/tenants/{company.CompanyId}", company);
        }

        [HttpPut("tenants/{companyId:int}")]
        public async Task<IActionResult> UpdateTenant(int companyId, [FromBody] UpdateTenantRequest req)
        {
            var company = await _masterDb.Companies.FindAsync(companyId)
                ?? throw BusinessRuleException.NotFound("Tenant company not found.");
            company.CompanyName = req.CompanyName.Trim();
            company.EnterpriseTier = req.EnterpriseTier.Trim();
            company.IsActive = req.IsActive;
            await _masterDb.SaveChangesAsync();
            return Ok(company);
        }

        // ---------------- Subscriptions ----------------
        [HttpGet("subscriptions")]
        public async Task<IActionResult> GetSubscriptions()
        {
            await _moduleService.EnsureSeededAsync();
            var companies = await _masterDb.Companies.AsNoTracking().ToDictionaryAsync(c => c.CompanyId);
            var subs = await _masterDb.TenantSubscriptions.AsNoTracking().OrderBy(s => s.CompanyId).ToListAsync();

            return Ok(subs.Select(s =>
            {
                companies.TryGetValue(s.CompanyId, out var c);
                return new
                {
                    s.TenantSubscriptionId,
                    s.CompanyId,
                    CompanyCode = c?.CompanyCode ?? "",
                    CompanyName = c?.CompanyName ?? $"Company #{s.CompanyId}",
                    s.PlanName,
                    s.BillingCycle,
                    s.MonthlyPrice,
                    s.Status,
                    s.StartDate,
                    s.RenewalDate,
                    s.MaxUsers,
                    s.Notes
                };
            }));
        }

        [HttpPut("subscriptions/{companyId:int}")]
        public async Task<IActionResult> UpdateSubscription(int companyId, [FromBody] UpdateSubscriptionRequest req)
        {
            var sub = await _masterDb.TenantSubscriptions.FirstOrDefaultAsync(s => s.CompanyId == companyId);
            if (sub == null)
            {
                sub = new TenantSubscription { CompanyId = companyId };
                _masterDb.TenantSubscriptions.Add(sub);
            }

            string plan = SubscriptionPlans.All.Contains(req.PlanName) ? req.PlanName : SubscriptionPlans.MicroEnterprise;
            sub.PlanName = plan;
            sub.BillingCycle = req.BillingCycle.Trim();
            sub.MonthlyPrice = SubscriptionPlans.GetMonthlyPrice(plan);
            sub.Status = req.Status.Trim();
            sub.RenewalDate = req.RenewalDate.ToUniversalTime();
            sub.MaxUsers = req.MaxUsers > 0 ? req.MaxUsers : SubscriptionPlans.GetDefaultMaxUsers(plan);
            sub.Notes = req.Notes?.Trim();

            var company = await _masterDb.Companies.FindAsync(companyId);
            if (company != null)
            {
                company.EnterpriseTier = sub.PlanName;
                if (sub.Status == "Suspended" || sub.Status == "Cancelled")
                    company.IsActive = false;
                else if (sub.Status == "Active" || sub.Status == "Trial")
                    company.IsActive = true;
            }

            await _masterDb.SaveChangesAsync();
            await _moduleService.ApplyPlanModulesAsync(companyId, sub.PlanName);
            return Ok(sub);
        }

        [HttpGet("backup/cloud-status")]
        public async Task<IActionResult> GetMasterCloudStatus([FromQuery] bool checkConnection = false) =>
            Ok(await _cloudBackup.GetMasterStatusAsync(checkConnection));

        [HttpPost("backup/sync-master")]
        public async Task<IActionResult> SyncMasterToCloud() =>
            Ok(await _cloudBackup.SyncMasterToCloudAsync(User.ToActor()));
    }
}

