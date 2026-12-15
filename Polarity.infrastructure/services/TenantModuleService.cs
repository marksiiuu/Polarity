using Microsoft.EntityFrameworkCore;
using Polarity.domain.entities;
using Polarity.infrastructure.data;

namespace Polarity.infrastructure.services
{
    public class TenantModuleService
    {
        private static readonly SemaphoreSlim _seedLock = new(1, 1);
        private static volatile bool _seededOnce;
        private readonly MasterErpDbContext _masterDb;

        public TenantModuleService(MasterErpDbContext masterDb)
        {
            _masterDb = masterDb;
        }

        public static void InvalidateSeedCache() => _seededOnce = false;

        public async Task EnsureSeededAsync()
        {
            if (_seededOnce) return;
            await _seedLock.WaitAsync();
            try
            {
                if (_seededOnce) return;
                await EnsureSeededCoreAsync();
            }
            finally
            {
                _seedLock.Release();
            }
        }

        private async Task EnsureSeededCoreAsync()
        {
            var companies = await _masterDb.Companies.ToListAsync();
            if (companies.Count == 0) return;

            var existing = await _masterDb.TenantModules.ToListAsync();
            bool changed = false;

            foreach (var c in companies)
            {
                // Preserve existing configured tier once set; recognize Medium/Small tiers cleanly on initial seeding
                bool hasTier = !string.IsNullOrWhiteSpace(c.EnterpriseTier) &&
                               !c.EnterpriseTier.Equals("Standard", StringComparison.OrdinalIgnoreCase);

                if (!hasTier)
                {
                    if (c.CompanyId == 3 || c.CompanyCode.Equals("TENANTC", StringComparison.OrdinalIgnoreCase) || c.CompanyCode.Equals("COMP003", StringComparison.OrdinalIgnoreCase))
                        c.EnterpriseTier = SubscriptionPlans.MediumEnterprise;
                    else if (c.CompanyId == 2 || c.CompanyCode.Equals("TENANTB", StringComparison.OrdinalIgnoreCase) || c.CompanyCode.Equals("COMP002", StringComparison.OrdinalIgnoreCase))
                        c.EnterpriseTier = SubscriptionPlans.SmallEnterprise;
                    else
                        c.EnterpriseTier = SubscriptionPlans.MicroEnterprise;
                    changed = true;
                }

                var planModules = SubscriptionPlans.GetDefaultModules(c.EnterpriseTier);
                foreach (var mod in ErpModules.AllModules)
                {
                    bool hasRow = existing.Any(x => x.CompanyId == c.CompanyId && x.ModuleKey == mod);
                    if (hasRow) continue;

                    bool enabled = planModules.Contains(mod, StringComparer.OrdinalIgnoreCase);

                    _masterDb.TenantModules.Add(new TenantModule
                    {
                        CompanyId = c.CompanyId,
                        ModuleKey = mod,
                        IsEnabled = enabled
                    });
                    changed = true;
                }

                bool hasSub = await _masterDb.TenantSubscriptions.AnyAsync(s => s.CompanyId == c.CompanyId);
                if (!hasSub)
                {
                    string plan = SubscriptionPlans.All.Contains(c.EnterpriseTier, StringComparer.OrdinalIgnoreCase)
                        ? c.EnterpriseTier
                        : SubscriptionPlans.MicroEnterprise;
                    _masterDb.TenantSubscriptions.Add(new TenantSubscription
                    {
                        CompanyId = c.CompanyId,
                        PlanName = plan,
                        BillingCycle = "Monthly",
                        MonthlyPrice = SubscriptionPlans.GetMonthlyPrice(plan),
                        Status = "Active",
                        StartDate = DateTime.UtcNow,
                        RenewalDate = DateTime.UtcNow.AddMonths(1),
                        MaxUsers = SubscriptionPlans.GetDefaultMaxUsers(plan)
                    });
                    changed = true;
                }
            }

            if (changed)
                await _masterDb.SaveChangesAsync();

            _seededOnce = true;
        }

        public async Task<string[]> GetEnabledModulesAsync(int companyId)
        {
            await EnsureSeededAsync();
            var rows = await _masterDb.TenantModules.AsNoTracking()
                .Where(m => m.CompanyId == companyId)
                .ToListAsync();

            var enabled = new HashSet<string>(ErpModules.CoreModules, StringComparer.OrdinalIgnoreCase);
            foreach (var r in rows.Where(x => x.IsEnabled))
                enabled.Add(r.ModuleKey);

            return enabled.ToArray();
        }

        public async Task<bool> IsModuleEnabledAsync(int companyId, string moduleKey)
        {
            if (ErpModules.CoreModules.Contains(moduleKey, StringComparer.OrdinalIgnoreCase))
                return true;

            await EnsureSeededAsync();
            var row = await _masterDb.TenantModules.AsNoTracking()
                .FirstOrDefaultAsync(m => m.CompanyId == companyId && m.ModuleKey == moduleKey);

            return row?.IsEnabled ?? false;
        }

        public async Task SetModuleEnabledAsync(int companyId, string moduleKey, bool isEnabled)
        {
            if (ErpModules.CoreModules.Contains(moduleKey, StringComparer.OrdinalIgnoreCase) && !isEnabled)
                throw new BusinessRuleException($"Core module '{moduleKey}' cannot be disabled.");

            var row = await _masterDb.TenantModules
                .FirstOrDefaultAsync(m => m.CompanyId == companyId && m.ModuleKey == moduleKey);

            if (row == null)
            {
                _masterDb.TenantModules.Add(new TenantModule
                {
                    CompanyId = companyId,
                    ModuleKey = moduleKey,
                    IsEnabled = isEnabled
                });
            }
            else
            {
                row.IsEnabled = isEnabled;
            }

            await _masterDb.SaveChangesAsync();
        }

        public async Task ApplyPlanModulesAsync(int companyId, string planName)
        {
            var planModules = SubscriptionPlans.GetDefaultModules(planName);
            var existing = await _masterDb.TenantModules
                .Where(m => m.CompanyId == companyId)
                .ToListAsync();

            foreach (var mod in ErpModules.AllModules)
            {
                bool enabled = planModules.Contains(mod, StringComparer.OrdinalIgnoreCase);
                var row = existing.FirstOrDefault(m => m.ModuleKey == mod);
                if (row == null)
                {
                    _masterDb.TenantModules.Add(new TenantModule
                    {
                        CompanyId = companyId,
                        ModuleKey = mod,
                        IsEnabled = enabled
                    });
                }
                else
                {
                    row.IsEnabled = enabled;
                }
            }

            await _masterDb.SaveChangesAsync();
        }
    }
}

