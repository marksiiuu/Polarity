using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Polarity.api.Security;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.infrastructure.data;
using Polarity.infrastructure.services;

namespace Polarity.api.Controllers
{
    [ApiController]
    [Route("tenant/{companyId:int}/subscription")]
    [Authorize(Policy = Policies.TenantAccess)]
    [Authorize(Policy = Policies.AdminOrAbove)]
    [RequiresModule(ErpModules.Settings)]
    public class TenantSubscriptionController : ControllerBase
    {
        private readonly MasterErpDbContext _masterDb;
        private readonly ITenantDbContextFactory _tenantFactory;
        private readonly TenantModuleService _moduleService;
        private readonly ILogger<TenantSubscriptionController> _logger;

        public TenantSubscriptionController(
            MasterErpDbContext masterDb,
            ITenantDbContextFactory tenantFactory,
            TenantModuleService moduleService,
            ILogger<TenantSubscriptionController> logger)
        {
            _masterDb = masterDb;
            _tenantFactory = tenantFactory;
            _moduleService = moduleService;
            _logger = logger;
        }

        [HttpGet]
        public async Task<ActionResult<TenantSubscriptionOverviewDto>> GetSubscription(int companyId)
        {
            await _moduleService.EnsureSeededAsync();

            var company = await _masterDb.Companies
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.CompanyId == companyId);
            if (company == null)
                return Problem(detail: "Tenant company was not found.", statusCode: StatusCodes.Status404NotFound);

            var sub = await _masterDb.TenantSubscriptions
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.CompanyId == companyId);

            string currentPlan = SubscriptionPlans.NormalizePlan(sub?.PlanName ?? company.EnterpriseTier);
            int currentRank = SubscriptionPlans.GetPlanRank(currentPlan);

            var enabledModules = await _moduleService.GetEnabledModulesAsync(companyId);
            var enabledSet = new HashSet<string>(enabledModules, StringComparer.OrdinalIgnoreCase);

            int activeUsers = await _masterDb.Users
                .AsNoTracking()
                .CountAsync(u => u.CompanyId == companyId && u.IsActive);

            var plans = SubscriptionPlans.All.Select(planName =>
            {
                int rank = SubscriptionPlans.GetPlanRank(planName);
                var included = SubscriptionPlans.GetDefaultModules(planName).ToList();
                bool canUpgradeTo = rank > currentRank;
                var newlyUnlocked = canUpgradeTo
                    ? included.Where(m => !enabledSet.Contains(m)).ToList()
                    : new List<string>();

                return new PlanUpgradeOptionDto
                {
                    PlanName = planName,
                    Rank = rank,
                    MonthlyPrice = SubscriptionPlans.GetMonthlyPrice(planName),
                    DefaultMaxUsers = SubscriptionPlans.GetDefaultMaxUsers(planName),
                    Description = SubscriptionPlans.GetDescription(planName),
                    IncludedModules = included,
                    NewlyUnlockedModules = newlyUnlocked,
                    IsCurrentPlan = rank == currentRank,
                    CanUpgradeTo = canUpgradeTo
                };
            }).ToList();

            var dto = new TenantSubscriptionOverviewDto
            {
                CompanyId = company.CompanyId,
                CompanyCode = company.CompanyCode,
                CompanyName = company.CompanyName,
                CurrentPlan = currentPlan,
                PlanRank = currentRank,
                IsTopPlan = SubscriptionPlans.IsTopPlan(currentPlan),
                BillingCycle = sub?.BillingCycle ?? "Monthly",
                Status = sub?.Status ?? (company.IsActive ? "Active" : "Suspended"),
                MonthlyPrice = sub?.MonthlyPrice ?? SubscriptionPlans.GetMonthlyPrice(currentPlan),
                ActiveUsers = activeUsers,
                MaxUsers = sub?.MaxUsers ?? SubscriptionPlans.GetDefaultMaxUsers(currentPlan),
                StartDate = sub?.StartDate ?? company.CreatedAt,
                RenewalDate = sub?.RenewalDate ?? DateTime.UtcNow.AddMonths(1),
                Notes = sub?.Notes,
                EnabledModules = enabledModules.ToList(),
                Plans = plans
            };

            return Ok(dto);
        }

        [HttpPost("upgrade")]
        public async Task<ActionResult<UpgradeSubscriptionResultDto>> UpgradeSubscription(
            int companyId,
            [FromBody] UpgradeSubscriptionRequest req)
        {
            await _moduleService.EnsureSeededAsync();

            if (!SubscriptionPlans.TryNormalizePlan(req.TargetPlan, out var targetPlan))
            {
                return Problem(
                    detail: $"Invalid target plan '{req.TargetPlan}'. Valid plans are {string.Join(", ", SubscriptionPlans.All)}.",
                    statusCode: StatusCodes.Status400BadRequest);
            }

            string rawCycle = string.IsNullOrWhiteSpace(req.BillingCycle) ? "Monthly" : req.BillingCycle.Trim();
            string cycle;
            if (rawCycle.Equals("Monthly", StringComparison.OrdinalIgnoreCase))
                cycle = "Monthly";
            else if (rawCycle.Equals("Annual", StringComparison.OrdinalIgnoreCase))
                cycle = "Annual";
            else
                return Problem(detail: "Billing cycle must be Monthly or Annual.", statusCode: StatusCodes.Status400BadRequest);

            var company = await _masterDb.Companies
                .FirstOrDefaultAsync(c => c.CompanyId == companyId);
            if (company == null)
                return Problem(detail: "Tenant company was not found.", statusCode: StatusCodes.Status404NotFound);

            if (!company.IsActive)
                return Problem(detail: "This tenant account is inactive and cannot be upgraded.", statusCode: StatusCodes.Status409Conflict);

            var sub = await _masterDb.TenantSubscriptions
                .FirstOrDefaultAsync(s => s.CompanyId == companyId);

            string previousPlan = SubscriptionPlans.NormalizePlan(sub?.PlanName ?? company.EnterpriseTier);

            if (sub != null &&
                (sub.Status.Equals("Suspended", StringComparison.OrdinalIgnoreCase) ||
                 sub.Status.Equals("Cancelled", StringComparison.OrdinalIgnoreCase)))
            {
                return Problem(detail: $"Subscription is {sub.Status} and cannot be upgraded.", statusCode: StatusCodes.Status409Conflict);
            }

            if (SubscriptionPlans.IsTopPlan(previousPlan))
            {
                return Problem(
                    detail: $"Your organization is already on the highest subscription plan ({SubscriptionPlans.MediumEnterprise}). No higher plan is available.",
                    statusCode: StatusCodes.Status409Conflict);
            }

            if (string.Equals(previousPlan, targetPlan, StringComparison.OrdinalIgnoreCase))
                return Problem(detail: $"Your organization is already subscribed to {previousPlan}.", statusCode: StatusCodes.Status409Conflict);

            if (!SubscriptionPlans.CanUpgradeTo(previousPlan, targetPlan))
            {
                return Problem(
                    detail: $"Self-service plan changes are upgrade-only. You cannot switch from {previousPlan} to {targetPlan}.",
                    statusCode: StatusCodes.Status409Conflict);
            }

            var oldSnap = sub != null
                ? AuditTrailService.Snapshot(new
                {
                    sub.PlanName,
                    sub.BillingCycle,
                    sub.MonthlyPrice,
                    sub.Status,
                    sub.MaxUsers,
                    sub.RenewalDate
                })
                : null;

            var now = DateTime.UtcNow;
            if (sub == null)
            {
                sub = new TenantSubscription
                {
                    CompanyId = companyId,
                    StartDate = now
                };
                _masterDb.TenantSubscriptions.Add(sub);
            }

            decimal newPrice = SubscriptionPlans.GetMonthlyPrice(targetPlan);
            int newMaxUsers = Math.Max(sub.MaxUsers, SubscriptionPlans.GetDefaultMaxUsers(targetPlan));
            DateTime newRenewal = cycle == "Annual" ? now.AddYears(1) : now.AddMonths(1);

            var noteParts = new List<string>
            {
                $"Upgraded {previousPlan} -> {targetPlan} ({cycle}) on {now:yyyy-MM-dd}"
            };
            if (!string.IsNullOrWhiteSpace(req.PaymentReference))
                noteParts.Add($"Ref: {req.PaymentReference.Trim()}");
            if (!string.IsNullOrWhiteSpace(req.Notes))
                noteParts.Add(req.Notes.Trim());
            string noteText = string.Join(" | ", noteParts);
            if (noteText.Length > 450)
                noteText = noteText[..450];

            sub.PlanName = targetPlan;
            sub.BillingCycle = cycle;
            sub.MonthlyPrice = newPrice;
            sub.MaxUsers = newMaxUsers;
            sub.Status = "Active";
            sub.RenewalDate = newRenewal;
            sub.Notes = noteText;

            company.EnterpriseTier = targetPlan;

            var actor = User.ToActor();
            string txRef = !string.IsNullOrWhiteSpace(req.PaymentReference)
                ? req.PaymentReference.Trim()
                : company.CompanyCode;
            var newSnap = AuditTrailService.Snapshot(new
            {
                sub.PlanName,
                sub.BillingCycle,
                sub.MonthlyPrice,
                sub.Status,
                sub.MaxUsers,
                sub.RenewalDate
            });

            AuditTrailService.RecordMaster(
                _masterDb,
                actor,
                "Subscription Upgraded",
                "Subscriptions",
                "TenantSubscription",
                companyId.ToString(),
                txRef,
                oldValues: oldSnap,
                newValues: newSnap,
                reason: noteText);

            await _masterDb.SaveChangesAsync();

            var newlyUnlocked = await _moduleService.EnableModulesForUpgradeAsync(companyId, targetPlan);
            TenantModuleService.InvalidateSeedCache();
            TenantDatabaseResolver.InvalidateCache(companyId);
            var enabledModules = await _moduleService.GetEnabledModulesAsync(companyId);

            try
            {
                await using var tenantDb = await _tenantFactory.CreateAsync(companyId);
                AuditTrailService.Record(
                    tenantDb,
                    actor,
                    "Subscription Upgraded",
                    "TenantSubscription",
                    companyId.ToString(),
                    $"Upgraded plan from {previousPlan} to {targetPlan} ({cycle}). Unlocked modules: {(newlyUnlocked.Count == 0 ? "None" : string.Join(", ", newlyUnlocked))}.",
                    module: "Settings",
                    transactionReference: txRef,
                    oldValues: oldSnap,
                    newValues: newSnap,
                    reason: req.Notes?.Trim());
                await tenantDb.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Subscription upgrade succeeded for CompanyId {CompanyId}, but writing tenant audit log failed.", companyId);
            }

            return Ok(new UpgradeSubscriptionResultDto
            {
                Message = $"Successfully upgraded from {previousPlan} to {targetPlan}.",
                PreviousPlan = previousPlan,
                NewPlan = targetPlan,
                MonthlyPrice = newPrice,
                MaxUsers = newMaxUsers,
                RenewalDate = newRenewal,
                EnabledModules = enabledModules.ToList(),
                NewlyUnlockedModules = newlyUnlocked
            });
        }
    }
}

