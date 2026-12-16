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
        string? Notes,
        bool? CompanyIsActive = null,
        string[]? EnabledModuleKeys = null);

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

            if (!string.IsNullOrWhiteSpace(req.AdminEmail) ^ !string.IsNullOrWhiteSpace(req.AdminPassword))
                throw new BusinessRuleException("Both Admin Email and Admin Password are required to create a tenant administrator.");

            if (!string.IsNullOrWhiteSpace(req.AdminEmail) && !string.IsNullOrWhiteSpace(req.AdminPassword))
            {
                if (!req.AdminEmail.Trim().EndsWith("@polarity.com", StringComparison.OrdinalIgnoreCase))
                    throw new BusinessRuleException("Admin email must use the @polarity.com domain.");
                string adminFullName = string.IsNullOrWhiteSpace(req.AdminFullName)
                    ? $"{company.CompanyName} Admin"
                    : PersonNameValidator.NormalizeOrThrow(req.AdminFullName, "Admin full name");
                var admin = new ApplicationUser
                {
                    UserName = req.AdminEmail.Trim(),
                    Email = req.AdminEmail.Trim(),
                    FullName = adminFullName,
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

            AuditTrailService.RecordMaster(
                _masterDb, User.ToActor(), "Tenant Created", "Master Admin", "Company",
                company.CompanyId.ToString(), company.CompanyCode,
                newValues: AuditTrailService.Snapshot(new { company.CompanyCode, company.CompanyName, company.EnterpriseTier, req.ServerName, req.DatabaseName }));
            await _masterDb.SaveChangesAsync();

            return Created($"/admin/tenants/{company.CompanyId}", company);
        }

        [HttpPut("tenants/{companyId:int}")]
        public async Task<IActionResult> UpdateTenant(int companyId, [FromBody] UpdateTenantRequest req)
        {
            if (string.IsNullOrWhiteSpace(req.CompanyName))
                throw new BusinessRuleException("Company name is required.");

            var company = await _masterDb.Companies.FindAsync(companyId)
                ?? throw BusinessRuleException.NotFound("Tenant company not found.");

            var oldSnap = AuditTrailService.Snapshot(new { company.CompanyName, company.EnterpriseTier, company.IsActive });
            company.CompanyName = req.CompanyName.Trim();
            bool planChanged = false;
            if (!string.IsNullOrWhiteSpace(req.EnterpriseTier) && SubscriptionPlans.All.Contains(req.EnterpriseTier.Trim()))
            {
                string targetTier = req.EnterpriseTier.Trim();
                planChanged = !string.Equals(company.EnterpriseTier, targetTier, StringComparison.OrdinalIgnoreCase);
                company.EnterpriseTier = targetTier;
            }
            company.IsActive = req.IsActive;

            var sub = await _masterDb.TenantSubscriptions.FirstOrDefaultAsync(s => s.CompanyId == companyId);
            if (sub != null)
            {
                if (planChanged)
                {
                    sub.PlanName = company.EnterpriseTier;
                    sub.MonthlyPrice = SubscriptionPlans.GetMonthlyPrice(sub.PlanName);
                    sub.MaxUsers = Math.Max(sub.MaxUsers, SubscriptionPlans.GetDefaultMaxUsers(sub.PlanName));
                }
                if (!req.IsActive && sub.Status is "Active" or "Trial" or "Past Due")
                    sub.Status = "Suspended";
                else if (req.IsActive && sub.Status == "Suspended")
                    sub.Status = "Active";
            }

            AuditTrailService.RecordMaster(
                _masterDb, User.ToActor(), "Tenant Updated", "Master Admin", "Company",
                companyId.ToString(), company.CompanyCode,
                oldValues: oldSnap,
                newValues: AuditTrailService.Snapshot(new { company.CompanyName, company.EnterpriseTier, company.IsActive, SubscriptionStatus = sub?.Status }));
            await _masterDb.SaveChangesAsync();
            if (planChanged)
                await _moduleService.ApplyPlanModulesAsync(companyId, company.EnterpriseTier);
            TenantDatabaseResolver.InvalidateCache(companyId);
            return Ok(company);
        }

        // ---------------- Subscriptions ----------------
        [HttpGet("subscriptions")]
        public async Task<IActionResult> GetSubscriptions()
        {
            await _moduleService.EnsureSeededAsync();
            var companies = await _masterDb.Companies.AsNoTracking().ToDictionaryAsync(c => c.CompanyId);
            var subs = await _masterDb.TenantSubscriptions.AsNoTracking().OrderBy(s => s.CompanyId).ToListAsync();
            var modRows = await _masterDb.TenantModules.AsNoTracking()
                .Where(m => m.IsEnabled)
                .ToListAsync();
            var modMap = modRows.GroupBy(m => m.CompanyId)
                .ToDictionary(g => g.Key, g => g.Select(x => x.ModuleKey).ToArray());

            return Ok(subs.Select(s =>
            {
                companies.TryGetValue(s.CompanyId, out var c);
                var enabled = modMap.TryGetValue(s.CompanyId, out var m) ? m : Array.Empty<string>();
                return new
                {
                    s.TenantSubscriptionId,
                    s.CompanyId,
                    CompanyCode = c?.CompanyCode ?? "",
                    CompanyName = c?.CompanyName ?? $"Company #{s.CompanyId}",
                    CompanyIsActive = c?.IsActive ?? false,
                    s.PlanName,
                    s.BillingCycle,
                    s.MonthlyPrice,
                    s.Status,
                    s.StartDate,
                    s.RenewalDate,
                    s.MaxUsers,
                    s.Notes,
                    EnabledModules = enabled,
                    EnabledModuleCount = enabled.Length
                };
            }));
        }

        [HttpPut("subscriptions/{companyId:int}")]
        public async Task<IActionResult> UpdateSubscription(int companyId, [FromBody] UpdateSubscriptionRequest req)
        {
            var company = await _masterDb.Companies.FindAsync(companyId)
                ?? throw BusinessRuleException.NotFound("Tenant company not found.");

            var sub = await _masterDb.TenantSubscriptions.FirstOrDefaultAsync(s => s.CompanyId == companyId);
            var oldModules = await _moduleService.GetEnabledModulesAsync(companyId);
            var oldSnap = sub != null
                ? AuditTrailService.Snapshot(new { sub.PlanName, sub.BillingCycle, sub.MonthlyPrice, sub.Status, sub.MaxUsers, CompanyIsActive = company.IsActive, ModuleCount = oldModules.Length })
                : null;
            if (sub == null)
            {
                sub = new TenantSubscription { CompanyId = companyId };
                _masterDb.TenantSubscriptions.Add(sub);
            }

            string plan = !string.IsNullOrWhiteSpace(req.PlanName) && SubscriptionPlans.All.Contains(req.PlanName)
                ? req.PlanName
                : SubscriptionPlans.MicroEnterprise;
            string cycle = !string.IsNullOrWhiteSpace(req.BillingCycle) &&
                           (req.BillingCycle.Trim().Equals("Annual", StringComparison.OrdinalIgnoreCase) ||
                            req.BillingCycle.Trim().Equals("Monthly", StringComparison.OrdinalIgnoreCase))
                ? (req.BillingCycle.Trim().Equals("Annual", StringComparison.OrdinalIgnoreCase) ? "Annual" : "Monthly")
                : "Monthly";
            string status = string.IsNullOrWhiteSpace(req.Status) ? "Active" : req.Status.Trim();
            var allowedStatuses = new[] { "Active", "Trial", "Past Due", "Suspended", "Cancelled" };
            if (!allowedStatuses.Contains(status, StringComparer.OrdinalIgnoreCase))
                throw new BusinessRuleException("Invalid subscription status.");

            sub.PlanName = plan;
            sub.BillingCycle = cycle;
            sub.MonthlyPrice = req.MonthlyPrice > 0m ? req.MonthlyPrice : SubscriptionPlans.GetMonthlyPrice(plan);
            sub.Status = allowedStatuses.First(x => x.Equals(status, StringComparison.OrdinalIgnoreCase));
            sub.RenewalDate = req.RenewalDate == default ? DateTime.UtcNow.AddMonths(cycle == "Annual" ? 12 : 1) : req.RenewalDate.ToUniversalTime();
            sub.MaxUsers = req.MaxUsers > 0 ? req.MaxUsers : SubscriptionPlans.GetDefaultMaxUsers(plan);
            sub.Notes = req.Notes?.Trim();

            company.EnterpriseTier = sub.PlanName;
            bool desiredCompanyActive = req.CompanyIsActive ?? company.IsActive;
            if (sub.Status is "Suspended" or "Cancelled")
            {
                company.IsActive = false;
            }
            else if (!desiredCompanyActive)
            {
                company.IsActive = false;
                if (sub.Status is "Active" or "Trial")
                    sub.Status = "Suspended";
            }
            else if (req.CompanyIsActive == true)
            {
                company.IsActive = true;
            }

            if (req.EnabledModuleKeys != null)
                await _moduleService.SetEnabledModulesAsync(companyId, req.EnabledModuleKeys);
            else
                await _moduleService.ApplyPlanModulesAsync(companyId, sub.PlanName);

            var newModules = await _moduleService.GetEnabledModulesAsync(companyId);

            AuditTrailService.RecordMaster(
                _masterDb, User.ToActor(), "Subscription Updated", "Subscriptions", "TenantSubscription",
                companyId.ToString(), company.CompanyCode,
                oldValues: oldSnap,
                newValues: AuditTrailService.Snapshot(new { sub.PlanName, sub.BillingCycle, sub.MonthlyPrice, sub.Status, sub.MaxUsers, CompanyIsActive = company.IsActive, ModuleCount = newModules.Length }),
                reason: sub.Notes);

            await _masterDb.SaveChangesAsync();
            TenantDatabaseResolver.InvalidateCache(companyId);
            return Ok(sub);
        }

        // ---------------- Master Business Intelligence & Audit ----------------

        [HttpGet("bi")]
        public async Task<IActionResult> GetMasterBi()
        {
            await _moduleService.EnsureSeededAsync();
            var companies = await _masterDb.Companies.AsNoTracking().OrderBy(c => c.CompanyId).ToListAsync();
            var subs = await _masterDb.TenantSubscriptions.AsNoTracking().ToListAsync();
            var modCounts = await _masterDb.TenantModules.AsNoTracking()
                .Where(m => m.IsEnabled)
                .GroupBy(m => m.CompanyId)
                .Select(g => new { CompanyId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.CompanyId, x => x.Count);
            var userCounts = await _masterDb.Users.AsNoTracking()
                .Where(u => u.CompanyId != null)
                .GroupBy(u => u.CompanyId!.Value)
                .Select(g => new { CompanyId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.CompanyId, x => x.Count);

            var subMap = subs.ToDictionary(s => s.CompanyId);
            var metrics = companies.Select(c =>
            {
                subMap.TryGetValue(c.CompanyId, out var sub);
                userCounts.TryGetValue(c.CompanyId, out int uCount);
                modCounts.TryGetValue(c.CompanyId, out int mCount);
                return new MasterTenantHealthDto
                {
                    CompanyId = c.CompanyId,
                    CompanyCode = c.CompanyCode,
                    CompanyName = c.CompanyName,
                    PlanName = sub?.PlanName ?? c.EnterpriseTier,
                    BillingCycle = sub?.BillingCycle ?? "Monthly",
                    Status = sub?.Status ?? (c.IsActive ? "Active" : "Suspended"),
                    MonthlyPrice = sub?.MonthlyPrice ?? SubscriptionPlans.GetMonthlyPrice(c.EnterpriseTier),
                    UserCount = uCount,
                    MaxUsers = sub?.MaxUsers ?? SubscriptionPlans.GetDefaultMaxUsers(c.EnterpriseTier),
                    EnabledModuleCount = mCount,
                    RenewalDate = sub?.RenewalDate ?? c.CreatedAt.AddMonths(1),
                    IsActive = c.IsActive
                };
            }).ToList();

            var billable = metrics.Where(m => m.IsActive && m.Status is "Active" or "Past Due").ToList();
            decimal mrr = billable.Sum(m => m.MonthlyPrice);
            int totalUsers = metrics.Sum(m => m.UserCount);
            int totalCapacity = metrics.Sum(m => m.MaxUsers);

            var planBreakdown = metrics.GroupBy(m => m.PlanName)
                .Select(g => new MasterPlanMetricDto
                {
                    PlanName = g.Key,
                    TenantCount = g.Count(),
                    Mrr = g.Where(x => x.IsActive && x.Status is "Active" or "Past Due").Sum(x => x.MonthlyPrice),
                    ActiveUsers = g.Sum(x => x.UserCount)
                })
                .OrderByDescending(p => p.Mrr)
                .ToList();

            return Ok(new MasterBiDto
            {
                TotalTenants = metrics.Count,
                ActiveTenants = metrics.Count(m => m.IsActive && m.Status == "Active"),
                TrialTenants = metrics.Count(m => m.IsActive && m.Status == "Trial"),
                PastDueTenants = metrics.Count(m => m.IsActive && m.Status == "Past Due"),
                SuspendedOrCancelledTenants = metrics.Count(m => m.Status is "Suspended" or "Cancelled" || !m.IsActive),
                MonthlyRecurringRevenue = mrr,
                AnnualRunRate = mrr * 12m,
                TotalUsers = totalUsers,
                TotalSeatCapacity = totalCapacity,
                SeatUtilizationPercent = totalCapacity > 0 ? Math.Round(totalUsers * 100m / totalCapacity, 1) : 0m,
                PlanBreakdown = planBreakdown,
                TenantMetrics = metrics
            });
        }

        [HttpGet("audit-logs")]
        public async Task<IActionResult> GetMasterAuditLogs(
            [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string? search, [FromQuery] int? take)
        {
            var q = _masterDb.MasterAuditLogs.AsNoTracking().AsQueryable();
            if (from.HasValue) q = q.Where(a => a.Timestamp >= from.Value.ToUniversalTime());
            if (to.HasValue) q = q.Where(a => a.Timestamp < to.Value.ToUniversalTime());
            if (!string.IsNullOrWhiteSpace(search))
            {
                var s = search.Trim();
                q = q.Where(a => a.Action.Contains(s) ||
                                 a.Module.Contains(s) ||
                                 (a.UserName != null && a.UserName.Contains(s)) ||
                                 (a.TransactionReference != null && a.TransactionReference.Contains(s)) ||
                                 (a.EntityId != null && a.EntityId.Contains(s)) ||
                                 (a.Reason != null && a.Reason.Contains(s)));
            }
            return Ok(await q.OrderByDescending(a => a.Timestamp).Take(Math.Clamp(take ?? 250, 1, 1000)).ToListAsync());
        }

        [HttpGet("backup/cloud-status")]
        public async Task<IActionResult> GetMasterCloudStatus([FromQuery] bool checkConnection = false) =>
            Ok(await _cloudBackup.GetMasterStatusAsync(checkConnection));

        [HttpPost("backup/sync-master")]
        public async Task<IActionResult> SyncMasterToCloud() =>
            Ok(await _cloudBackup.SyncMasterToCloudAsync(User.ToActor()));
    }
}

