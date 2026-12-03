using Microsoft.EntityFrameworkCore;
using Polarity.domain.entities;
using Polarity.infrastructure.data;

namespace Polarity.infrastructure.services
{
    public class TenantModuleService
    {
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
            var companies = await _masterDb.Companies.ToListAsync();
            if (companies.Count == 0) return;

            var existing = await _masterDb.TenantModules.ToListAsync();
            bool changed = false;

            foreach (var c in companies)
            {
                bool isTenantB = c.CompanyId == 2 ||
                                 c.CompanyCode.Equals("TENANTB", StringComparison.OrdinalIgnoreCase) ||
                                 c.EnterpriseTier.Equals("Small Enterprise", StringComparison.OrdinalIgnoreCase);

                if (isTenantB && c.EnterpriseTier != "Small Enterprise")
                {
                    c.EnterpriseTier = "Small Enterprise";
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
                    string plan = isTenantB ? SubscriptionPlans.SmallEnterprise : SubscriptionPlans.MicroEnterprise;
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

            return row?.IsEnabled ?? true;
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

