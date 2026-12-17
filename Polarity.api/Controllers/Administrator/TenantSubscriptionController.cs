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
    [RequiresModule(ErpModules.Subscription)]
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
            bool isCancelled = sub != null && sub.Status.Equals("Cancelled", StringComparison.OrdinalIgnoreCase);
            bool isSuspended = (sub != null && sub.Status.Equals("Suspended", StringComparison.OrdinalIgnoreCase)) || !company.IsActive;

            var enabledModules = await _moduleService.GetEnabledModulesAsync(companyId);
            var enabledSet = new HashSet<string>(enabledModules, StringComparer.OrdinalIgnoreCase);

            int activeUsers = await _masterDb.Users
                .AsNoTracking()
                .CountAsync(u => u.CompanyId == companyId && u.IsActive);

            var plans = SubscriptionPlans.All.Select(planName =>
            {
                int rank = SubscriptionPlans.GetPlanRank(planName);
                var included = SubscriptionPlans.GetDefaultModules(planName).ToList();
                var includedSet = new HashSet<string>(included, StringComparer.OrdinalIgnoreCase);
                bool isCurrent = !isCancelled && rank == currentRank;
                bool canUpgradeTo = !isSuspended && (isCancelled || rank > currentRank);
                bool isDowngrade = !isCancelled && !isSuspended && rank < currentRank;
                bool canSwitchTo = !isSuspended && (isCancelled || rank != currentRank);

                var newlyUnlocked = canUpgradeTo
                    ? included.Where(m => isCancelled
                        ? !ErpModules.CoreModules.Contains(m, StringComparer.OrdinalIgnoreCase)
                        : !enabledSet.Contains(m)).ToList()
                    : new List<string>();
                var removedOnSwitch = isDowngrade
                    ? enabledSet.Where(m => !ErpModules.CoreModules.Contains(m, StringComparer.OrdinalIgnoreCase) && !includedSet.Contains(m)).ToList()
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
                    RemovedModulesOnSwitch = removedOnSwitch,
                    IsCurrentPlan = isCurrent,
                    CanUpgradeTo = canUpgradeTo,
                    IsDowngrade = isDowngrade,
                    CanSwitchTo = canSwitchTo
                };
            }).ToList();

            var currentIncludedSet = new HashSet<string>(
                SubscriptionPlans.GetDefaultModules(currentPlan),
                StringComparer.OrdinalIgnoreCase);

            var breakdown = SubscriptionPlans.ModuleCatalog.Select(spec =>
            {
                bool isCore = ErpModules.CoreModules.Contains(spec.ModuleKey, StringComparer.OrdinalIgnoreCase);
                bool isIncludedInPlan = !isCancelled && currentIncludedSet.Contains(spec.ModuleKey);
                bool isEnabled = isCore || (!isCancelled && enabledSet.Contains(spec.ModuleKey));
                bool canAdd = !isCancelled && !isSuspended && !isCore && !isEnabled && spec.MonthlyAddOnPrice > 0m;
                string billingStatus = isCancelled
                    ? "Paused (Cancelled)"
                    : isCore
                        ? "Included (Core)"
                        : isIncludedInPlan
                            ? "Included (Plan)"
                            : isEnabled
                                ? $"Active Add-On (+₱{spec.MonthlyAddOnPrice:N0}/mo)"
                                : $"Optional Add-On (+₱{spec.MonthlyAddOnPrice:N0}/mo)";

                return new ModulePricingItemDto
                {
                    ModuleKey = spec.ModuleKey,
                    ModuleName = spec.ModuleName,
                    Category = spec.Category,
                    IncludedInPlan = spec.IncludedInPlan,
                    ProjectLibreTaskName = spec.ProjectLibreTaskName,
                    ProjectLibreHours = spec.ProjectLibreHours,
                    ProjectLibreBuildCost = spec.ProjectLibreBuildCost,
                    MonthlyAddOnPrice = spec.MonthlyAddOnPrice,
                    IsCore = isCore,
                    IsIncludedInCurrentPlan = isIncludedInPlan,
                    IsEnabled = isEnabled,
                    CanAddOptionalModule = canAdd,
                    BillingStatus = billingStatus
                };
            }).ToList();

            decimal basePrice = isCancelled ? 0m : SubscriptionPlans.GetMonthlyPrice(currentPlan);
            decimal addOnPrice = isCancelled
                ? 0m
                : breakdown.Where(m => m.IsEnabled && !m.IsIncludedInCurrentPlan).Sum(m => m.MonthlyAddOnPrice);
            decimal effectiveRate = isCancelled
                ? 0m
                : addOnPrice > 0m
                    ? basePrice + addOnPrice
                    : (sub?.MonthlyPrice > 0m ? sub.MonthlyPrice : basePrice);

            var dto = new TenantSubscriptionOverviewDto
            {
                CompanyId = company.CompanyId,
                CompanyCode = company.CompanyCode,
                CompanyName = company.CompanyName,
                CurrentPlan = currentPlan,
                PlanRank = currentRank,
                IsTopPlan = !isCancelled && SubscriptionPlans.IsTopPlan(currentPlan),
                BillingCycle = sub?.BillingCycle ?? "Monthly",
                Status = sub?.Status ?? (company.IsActive ? "Active" : "Suspended"),
                BasePlanPrice = basePrice,
                AddOnModulesPrice = addOnPrice,
                MonthlyPrice = effectiveRate,
                ActiveUsers = activeUsers,
                MaxUsers = sub?.MaxUsers ?? SubscriptionPlans.GetDefaultMaxUsers(currentPlan),
                StartDate = sub?.StartDate ?? company.CreatedAt,
                RenewalDate = sub?.RenewalDate ?? DateTime.UtcNow.AddMonths(1),
                Notes = sub?.Notes,
                ProjectLibreTotalBuildCost = SubscriptionPlans.ProjectLibreTotalBuildCost,
                ProjectLibreInfraBaseCost = SubscriptionPlans.ProjectLibreInfraBaseCost,
                EnabledModules = isCancelled ? new List<string> { ErpModules.Subscription } : enabledModules.ToList(),
                Plans = plans,
                ModuleBreakdown = breakdown
            };

            return Ok(dto);
        }

        [HttpPost("upgrade")]
        [HttpPost("switch")]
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
                return Problem(detail: "This tenant account is inactive and cannot change subscription plans.", statusCode: StatusCodes.Status409Conflict);

            var sub = await _masterDb.TenantSubscriptions
                .FirstOrDefaultAsync(s => s.CompanyId == companyId);

            string previousPlan = SubscriptionPlans.NormalizePlan(sub?.PlanName ?? company.EnterpriseTier);
            bool isSuspended = sub != null && sub.Status.Equals("Suspended", StringComparison.OrdinalIgnoreCase);
            bool isReactivation = sub != null && sub.Status.Equals("Cancelled", StringComparison.OrdinalIgnoreCase);

            if (isSuspended)
                return Problem(detail: "Subscription is Suspended by Platform Support and cannot be changed.", statusCode: StatusCodes.Status409Conflict);

            if (!isReactivation && string.Equals(previousPlan, targetPlan, StringComparison.OrdinalIgnoreCase))
                return Problem(detail: $"Your organization is already subscribed to {previousPlan}.", statusCode: StatusCodes.Status409Conflict);

            int prevRank = SubscriptionPlans.GetPlanRank(previousPlan);
            int targetRank = SubscriptionPlans.GetPlanRank(targetPlan);
            bool isDowngrade = !isReactivation && targetRank < prevRank;
            bool isUpgrade = !isReactivation && targetRank > prevRank;

            int activeUsers = await _masterDb.Users
                .AsNoTracking()
                .CountAsync(u => u.CompanyId == companyId && u.IsActive);
            int targetDefaultSeats = SubscriptionPlans.GetDefaultMaxUsers(targetPlan);
            int newMaxUsers = (isDowngrade || isReactivation)
                ? targetDefaultSeats
                : Math.Max(sub?.MaxUsers ?? 0, targetDefaultSeats);

            if ((isDowngrade || isReactivation) && activeUsers > newMaxUsers)
            {
                return Problem(
                    detail: $"Cannot switch to {targetPlan} (seat limit {newMaxUsers} users) while {activeUsers} active user account(s) exist. Deactivate at least {activeUsers - newMaxUsers} user(s) first.",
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

            var prevEnabled = await _moduleService.GetEnabledModulesAsync(companyId);

            decimal newPrice = SubscriptionPlans.GetMonthlyPrice(targetPlan);
            DateTime newRenewal = cycle == "Annual" ? now.AddYears(1) : now.AddMonths(1);
            string headline = isReactivation
                ? $"Reactivated {targetPlan} ({cycle}) on {now:yyyy-MM-dd}"
                : isDowngrade
                    ? $"Moved back {previousPlan} -> {targetPlan} ({cycle}) on {now:yyyy-MM-dd}"
                    : $"Upgraded {previousPlan} -> {targetPlan} ({cycle}) on {now:yyyy-MM-dd}";
            string noteText = BuildSubscriptionNote(headline, req.PaymentReference, req.Notes);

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
            string auditAction = isReactivation
                ? "Subscription Reactivated"
                : isDowngrade
                    ? "Subscription Downgraded"
                    : "Subscription Upgraded";

            await _masterDb.SaveChangesAsync();

            List<string> newlyUnlocked;
            List<string> disabledModules;
            string[] enabledModules;

            if (isUpgrade)
            {
                newlyUnlocked = await _moduleService.EnableModulesForUpgradeAsync(companyId, targetPlan);
                disabledModules = new List<string>();
                TenantModuleService.InvalidateSeedCache();
                enabledModules = await _moduleService.GetEnabledModulesAsync(companyId);

                // Reconcile effective rate cleanly so any add-on now covered by the upgraded bundle is absorbed into the bundle price
                decimal reconciledPrice = SubscriptionPlans.CalculateEffectiveMonthlyPrice(targetPlan, enabledModules);
                if (reconciledPrice != sub.MonthlyPrice)
                    sub.MonthlyPrice = reconciledPrice;
            }
            else
            {
                await _moduleService.ApplyPlanModulesAsync(companyId, targetPlan);
                TenantModuleService.InvalidateSeedCache();
                enabledModules = await _moduleService.GetEnabledModulesAsync(companyId);

                newlyUnlocked = isReactivation
                    ? enabledModules.Where(m => !ErpModules.CoreModules.Contains(m, StringComparer.OrdinalIgnoreCase)).ToList()
                    : enabledModules.Where(m => !prevEnabled.Contains(m, StringComparer.OrdinalIgnoreCase)).ToList();
                disabledModules = prevEnabled
                    .Where(m => !enabledModules.Contains(m, StringComparer.OrdinalIgnoreCase))
                    .ToList();
                sub.MonthlyPrice = SubscriptionPlans.GetMonthlyPrice(targetPlan);
            }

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
                auditAction,
                "Subscriptions",
                "TenantSubscription",
                companyId.ToString(),
                txRef,
                oldValues: oldSnap,
                newValues: newSnap,
                reason: noteText);

            await _masterDb.SaveChangesAsync();
            TenantDatabaseResolver.InvalidateCache(companyId);

            string detailMsg = isReactivation
                ? $"Reactivated subscription on {targetPlan} ({cycle}). Restored modules: {(newlyUnlocked.Count == 0 ? "Core modules" : string.Join(", ", newlyUnlocked))}."
                : isDowngrade
                    ? $"Switched plan from {previousPlan} to {targetPlan} ({cycle}). Deactivated modules: {(disabledModules.Count == 0 ? "None" : string.Join(", ", disabledModules))}."
                    : $"Upgraded plan from {previousPlan} to {targetPlan} ({cycle}). Unlocked modules: {(newlyUnlocked.Count == 0 ? "None" : string.Join(", ", newlyUnlocked))}.";

            await TryRecordTenantSubscriptionAuditAsync(
                companyId, actor, auditAction, detailMsg, txRef, oldSnap, newSnap, req.Notes?.Trim());

            string responseMsg = isReactivation
                ? $"Successfully reactivated subscription on {targetPlan}."
                : isDowngrade
                    ? $"Successfully moved from {previousPlan} back to {targetPlan}."
                    : $"Successfully upgraded from {previousPlan} to {targetPlan}.";

            return Ok(new UpgradeSubscriptionResultDto
            {
                Message = responseMsg,
                PreviousPlan = previousPlan,
                NewPlan = targetPlan,
                Status = "Active",
                BillingCycle = cycle,
                MonthlyPrice = sub.MonthlyPrice,
                MaxUsers = newMaxUsers,
                RenewalDate = newRenewal,
                EnabledModules = enabledModules.ToList(),
                NewlyUnlockedModules = newlyUnlocked,
                DisabledModules = disabledModules
            });
        }

        [HttpPost("cancel")]
        public async Task<ActionResult<CancelSubscriptionResultDto>> CancelSubscription(
            int companyId,
            [FromBody] CancelSubscriptionRequest? req)
        {
            await _moduleService.EnsureSeededAsync();

            string reason = (req?.Reason ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(reason))
                return Problem(detail: "Please provide a reason for cancelling your current plan.", statusCode: StatusCodes.Status400BadRequest);

            var company = await _masterDb.Companies.FirstOrDefaultAsync(c => c.CompanyId == companyId);
            if (company == null)
                return Problem(detail: "Tenant company was not found.", statusCode: StatusCodes.Status404NotFound);
            if (!company.IsActive)
                return Problem(detail: "This tenant account is already inactive.", statusCode: StatusCodes.Status409Conflict);

            var sub = await _masterDb.TenantSubscriptions.FirstOrDefaultAsync(s => s.CompanyId == companyId);
            string previousPlan = SubscriptionPlans.NormalizePlan(sub?.PlanName ?? company.EnterpriseTier);

            if (sub != null && sub.Status.Equals("Cancelled", StringComparison.OrdinalIgnoreCase))
                return Problem(detail: "Your subscription is already cancelled.", statusCode: StatusCodes.Status409Conflict);
            if (sub != null && sub.Status.Equals("Suspended", StringComparison.OrdinalIgnoreCase))
                return Problem(detail: "A suspended subscription must be handled by Platform Support.", statusCode: StatusCodes.Status409Conflict);

            var now = DateTime.UtcNow;
            var oldSnap = sub != null
                ? AuditTrailService.Snapshot(new { sub.PlanName, sub.BillingCycle, sub.MonthlyPrice, sub.Status, sub.MaxUsers })
                : AuditTrailService.Snapshot(new { PlanName = previousPlan, Status = "Active" });

            if (sub == null)
            {
                sub = new TenantSubscription
                {
                    CompanyId = companyId,
                    PlanName = previousPlan,
                    BillingCycle = "Monthly",
                    StartDate = now,
                    RenewalDate = now,
                    MaxUsers = SubscriptionPlans.GetDefaultMaxUsers(previousPlan)
                };
                _masterDb.TenantSubscriptions.Add(sub);
            }

            var actor = User.ToActor();
            string noteText = BuildSubscriptionNote($"Cancelled {previousPlan} on {now:yyyy-MM-dd}: {reason}", null, null);
            var newSnap = AuditTrailService.Snapshot(new { sub.PlanName, sub.BillingCycle, MonthlyPrice = 0m, Status = "Cancelled", sub.MaxUsers });

            // Record the tenant audit entry before persisting Status = "Cancelled" and invalidating resolver cache.
            await TryRecordTenantSubscriptionAuditAsync(
                companyId,
                actor,
                "Subscription Cancelled",
                $"Cancelled current {previousPlan} plan. Reason: {reason}",
                company.CompanyCode,
                oldSnap,
                newSnap,
                reason);

            sub.Status = "Cancelled";
            sub.MonthlyPrice = 0m;
            sub.Notes = noteText;

            AuditTrailService.RecordMaster(
                _masterDb,
                actor,
                "Subscription Cancelled",
                "Subscriptions",
                "TenantSubscription",
                companyId.ToString(),
                company.CompanyCode,
                oldValues: oldSnap,
                newValues: newSnap,
                reason: noteText);

            await _masterDb.SaveChangesAsync();
            TenantModuleService.InvalidateSeedCache();
            TenantDatabaseResolver.InvalidateCache(companyId);

            return Ok(new CancelSubscriptionResultDto
            {
                Message = $"Your {previousPlan} subscription has been cancelled.",
                PreviousPlan = previousPlan,
                Status = "Cancelled",
                CancelledAt = now,
                Reason = reason,
                EnabledModules = new List<string> { ErpModules.Subscription }
            });
        }

        [HttpPost("add-module")]
        public async Task<ActionResult<UpgradeSubscriptionResultDto>> AddOptionalModule(
            int companyId,
            [FromBody] AddOptionalModuleRequest req)
        {
            await _moduleService.EnsureSeededAsync();

            string modKey = (req.ModuleKey ?? string.Empty).Trim().ToLowerInvariant();
            var spec = SubscriptionPlans.GetModuleSpec(modKey);
            if (spec == null || !ErpModules.AllModules.Contains(modKey, StringComparer.OrdinalIgnoreCase))
                return Problem(detail: $"Unknown module '{req.ModuleKey}'.", statusCode: StatusCodes.Status400BadRequest);

            if (ErpModules.CoreModules.Contains(modKey, StringComparer.OrdinalIgnoreCase))
                return Problem(detail: $"{spec.ModuleName} is already included as a Core module.", statusCode: StatusCodes.Status409Conflict);

            var company = await _masterDb.Companies.FirstOrDefaultAsync(c => c.CompanyId == companyId);
            if (company == null)
                return Problem(detail: "Tenant company was not found.", statusCode: StatusCodes.Status404NotFound);
            if (!company.IsActive)
                return Problem(detail: "This tenant account is inactive and cannot add modules.", statusCode: StatusCodes.Status409Conflict);

            var sub = await _masterDb.TenantSubscriptions.FirstOrDefaultAsync(s => s.CompanyId == companyId);
            string currentPlan = SubscriptionPlans.NormalizePlan(sub?.PlanName ?? company.EnterpriseTier);

            if (sub != null &&
                (sub.Status.Equals("Suspended", StringComparison.OrdinalIgnoreCase) ||
                 sub.Status.Equals("Cancelled", StringComparison.OrdinalIgnoreCase)))
            {
                return Problem(detail: $"Subscription is {sub.Status} and cannot add optional modules.", statusCode: StatusCodes.Status409Conflict);
            }

            if (await _moduleService.IsModuleEnabledAsync(companyId, modKey))
                return Problem(detail: $"{spec.ModuleName} is already enabled for your organization.", statusCode: StatusCodes.Status409Conflict);

            var now = DateTime.UtcNow;
            if (sub == null)
            {
                sub = new TenantSubscription
                {
                    CompanyId = companyId,
                    PlanName = currentPlan,
                    BillingCycle = "Monthly",
                    MonthlyPrice = SubscriptionPlans.GetMonthlyPrice(currentPlan),
                    Status = "Active",
                    StartDate = now,
                    RenewalDate = now.AddMonths(1),
                    MaxUsers = SubscriptionPlans.GetDefaultMaxUsers(currentPlan)
                };
                _masterDb.TenantSubscriptions.Add(sub);
                await _masterDb.SaveChangesAsync();
            }

            var oldSnap = AuditTrailService.Snapshot(new { sub.PlanName, sub.MonthlyPrice, AddedModule = (string?)null });

            await _moduleService.SetModuleEnabledAsync(companyId, modKey, true);
            TenantModuleService.InvalidateSeedCache();
            TenantDatabaseResolver.InvalidateCache(companyId);
            var enabledModules = await _moduleService.GetEnabledModulesAsync(companyId);

            decimal newMonthlyPrice = SubscriptionPlans.CalculateEffectiveMonthlyPrice(currentPlan, enabledModules);
            sub.MonthlyPrice = Math.Max(newMonthlyPrice, sub.MonthlyPrice + spec.MonthlyAddOnPrice);
            sub.Notes = BuildSubscriptionNote($"Added optional module {spec.ModuleName} (+₱{spec.MonthlyAddOnPrice:N0}/mo) on {now:yyyy-MM-dd}", req.PaymentReference, req.Notes);

            var actor = User.ToActor();
            string txRef = !string.IsNullOrWhiteSpace(req.PaymentReference) ? req.PaymentReference.Trim() : company.CompanyCode;
            var newSnap = AuditTrailService.Snapshot(new { sub.PlanName, sub.MonthlyPrice, AddedModule = spec.ModuleKey });

            AuditTrailService.RecordMaster(
                _masterDb, actor, "Optional Module Added", "Subscriptions", "TenantSubscription",
                companyId.ToString(), txRef, oldValues: oldSnap, newValues: newSnap, reason: sub.Notes);

            await _masterDb.SaveChangesAsync();

            await TryRecordTenantSubscriptionAuditAsync(
                companyId, actor, "Optional Module Added",
                $"Added optional module '{spec.ModuleName}' (+₱{spec.MonthlyAddOnPrice:N0}/mo). New monthly rate: ₱{sub.MonthlyPrice:N2}.",
                txRef, oldSnap, newSnap, req.Notes?.Trim());

            return Ok(new UpgradeSubscriptionResultDto
            {
                Message = $"Enabled {spec.ModuleName} (+₱{spec.MonthlyAddOnPrice:N0}/mo).",
                PreviousPlan = currentPlan,
                NewPlan = currentPlan,
                MonthlyPrice = sub.MonthlyPrice,
                MaxUsers = sub.MaxUsers,
                RenewalDate = sub.RenewalDate,
                EnabledModules = enabledModules.ToList(),
                NewlyUnlockedModules = new List<string> { spec.ModuleKey }
            });
        }

        private async Task TryRecordTenantSubscriptionAuditAsync(
            int companyId, Actor actor, string action, string details,
            string txRef, string? oldSnap, string? newSnap, string? reason)
        {
            try
            {
                await using var tenantDb = await _tenantFactory.CreateAsync(companyId);
                AuditTrailService.Record(
                    tenantDb, actor, action, "TenantSubscription", companyId.ToString(), details,
                    module: "Subscription", transactionReference: txRef,
                    oldValues: oldSnap, newValues: newSnap, reason: reason);
                await tenantDb.SaveChangesAsync();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Subscription action '{Action}' succeeded for CompanyId {CompanyId}, but writing tenant audit log failed.", action, companyId);
            }
        }

        private static string BuildSubscriptionNote(string headline, string? paymentRef, string? notes)
        {
            var parts = new List<string> { headline };
            if (!string.IsNullOrWhiteSpace(paymentRef))
                parts.Add($"Ref: {paymentRef.Trim()}");
            if (!string.IsNullOrWhiteSpace(notes))
                parts.Add(notes.Trim());
            string joined = string.Join(" | ", parts);
            return joined.Length > 450 ? joined[..450] : joined;
        }
    }
}

