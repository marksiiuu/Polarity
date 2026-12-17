namespace Polarity.domain.entities
{
    public static class SubscriptionPlans
    {
        public const string MicroEnterprise = "Micro Enterprise";
        public const string SmallEnterprise = "Small Enterprise";
        public const string MediumEnterprise = "Medium Enterprise";

        public static readonly string[] All = { MicroEnterprise, SmallEnterprise, MediumEnterprise };

        public static bool TryNormalizePlan(string? planName, out string normalized)
        {
            var raw = (planName ?? string.Empty).Trim();
            if (raw.Equals(MicroEnterprise, StringComparison.OrdinalIgnoreCase) ||
                raw.Equals("Micro", StringComparison.OrdinalIgnoreCase))
            {
                normalized = MicroEnterprise;
                return true;
            }
            if (raw.Equals(SmallEnterprise, StringComparison.OrdinalIgnoreCase) ||
                raw.Equals("Small", StringComparison.OrdinalIgnoreCase))
            {
                normalized = SmallEnterprise;
                return true;
            }
            if (raw.Equals(MediumEnterprise, StringComparison.OrdinalIgnoreCase) ||
                raw.Equals("Medium", StringComparison.OrdinalIgnoreCase))
            {
                normalized = MediumEnterprise;
                return true;
            }

            normalized = string.Empty;
            return false;
        }

        public static string NormalizePlan(string? planName) =>
            TryNormalizePlan(planName, out var normalized) ? normalized : MicroEnterprise;

        public static int GetPlanRank(string? planName) => NormalizePlan(planName) switch
        {
            MicroEnterprise => 1,
            SmallEnterprise => 2,
            MediumEnterprise => 3,
            _ => 1
        };

        public static bool IsTopPlan(string? planName) =>
            GetPlanRank(planName) >= GetPlanRank(MediumEnterprise);

        public static bool CanUpgradeTo(string? currentPlan, string? targetPlan) =>
            TryNormalizePlan(targetPlan, out var normalizedTarget) &&
            GetPlanRank(normalizedTarget) > GetPlanRank(currentPlan);

        public static bool IsDowngradeTo(string? currentPlan, string? targetPlan) =>
            TryNormalizePlan(targetPlan, out var normalizedTarget) &&
            GetPlanRank(normalizedTarget) < GetPlanRank(currentPlan);

        public static bool CanSwitchTo(string? currentPlan, string? targetPlan, string? currentStatus = null)
        {
            if (!TryNormalizePlan(targetPlan, out var normalizedTarget))
                return false;
            if (string.Equals(currentStatus, "Cancelled", StringComparison.OrdinalIgnoreCase))
                return true;
            return !string.Equals(normalizedTarget, NormalizePlan(currentPlan), StringComparison.OrdinalIgnoreCase);
        }

        public static string[] GetAvailableUpgrades(string? currentPlan) =>
            All.Where(p => GetPlanRank(p) > GetPlanRank(currentPlan)).ToArray();

        public static string GetDescription(string? planName) => NormalizePlan(planName) switch
        {
            MicroEnterprise => "Core ERP suite (14 modules): Dashboard, POS, Sales, Customers, Inventory, HR, Users, Reports, Cloud Backup, Subscription Plan, and Settings.",
            SmallEnterprise => "Everything in Micro plus Procurement, Suppliers, Deliveries, Finance & Tax, and Payroll.",
            MediumEnterprise => "Full Enterprise suite: everything in Small plus Multi-Branch Management and Branch Stock Transfers.",
            _ => string.Empty
        };

        public static decimal GetMonthlyPrice(string planName) => NormalizePlan(planName) switch
        {
            MicroEnterprise => 2499m,
            SmallEnterprise => 4499m,
            MediumEnterprise => 7999m,
            _ => 2499m
        };

        public static int GetDefaultMaxUsers(string planName) => NormalizePlan(planName) switch
        {
            MicroEnterprise => 15,
            SmallEnterprise => 35,
            MediumEnterprise => 100,
            _ => 15
        };

        public static string[] GetDefaultModules(string planName) => NormalizePlan(planName) switch
        {
            MicroEnterprise => ErpModules.CoreModules.ToArray(),
            SmallEnterprise => ErpModules.AllModules.Where(m => m != ErpModules.Branches).ToArray(),
            MediumEnterprise => ErpModules.AllModules.ToArray(),
            _ => ErpModules.CoreModules.ToArray()
        };

        // ProjectLibre (Polarity.pod) baseline figures:
        // Total Dev & QA WBS build valuation across all roles = ₱1,261,600.00 (1,488 hrs),
        // Infrastructure base (Hosting ₱3,333.33 + Domain ₱1,666.67 + Cloud DB ₱3,333.33) = ₱8,333.33.
        public const decimal ProjectLibreTotalBuildCost = 1_261_600m;
        public const decimal ProjectLibreInfraBaseCost = 8_333.33m;

        public sealed record ModulePricingSpec(
            string ModuleKey,
            string ModuleName,
            string Category,
            string IncludedInPlan,
            string ProjectLibreTaskName,
            int ProjectLibreHours,
            decimal ProjectLibreBuildCost,
            decimal MonthlyAddOnPrice);

        public static readonly IReadOnlyList<ModulePricingSpec> ModuleCatalog = new List<ModulePricingSpec>
        {
            // Core Modules (14) — always included in Micro Enterprise base plan (₱2,499/mo)
            new(ErpModules.Dashboard, "Dashboard Overview", "Core", MicroEnterprise, "Reports & Management Overview", 0, 0m, 0m),
            new(ErpModules.Pos, "Point of Sale (POS)", "Core", MicroEnterprise, "Point of Sale (POS)", 72, 60_400m, 0m),
            new(ErpModules.Sales, "Sales Management", "Core", MicroEnterprise, "Sales Management", 72, 63_600m, 0m),
            new(ErpModules.Customers, "Customers", "Core", MicroEnterprise, "Customer Management", 72, 63_600m, 0m),
            new(ErpModules.Inventory, "Inventory Management", "Core", MicroEnterprise, "Inventory Management", 96, 84_800m, 0m),
            new(ErpModules.Employees, "Employee Management", "Core", MicroEnterprise, "Human Resources Management", 72, 63_600m, 0m),
            new(ErpModules.Departments, "Department Management", "Core", MicroEnterprise, "Department Management", 72, 63_600m, 0m),
            new(ErpModules.LeaveAttendance, "Leave & Attendance", "Core", MicroEnterprise, "HR Attendance & Leave Track", 0, 0m, 0m),
            new(ErpModules.MyAttendance, "My Time & Attendance", "Core", MicroEnterprise, "Self-Service Time Tracking", 0, 0m, 0m),
            new(ErpModules.Users, "User Management", "Core", MicroEnterprise, "User Management (Admin + SuperAdmin)", 192, 140_400m, 0m),
            new(ErpModules.Reports, "Reports", "Core", MicroEnterprise, "Reports", 72, 63_600m, 0m),
            new(ErpModules.Backup, "Backup and Restore", "Core", MicroEnterprise, "Backup & Restore", 64, 60_400m, 0m),
            new(ErpModules.Subscription, "Subscription Plan", "Core", MicroEnterprise, "Subscription Management", 56, 46_400m, 0m),
            new(ErpModules.Settings, "Settings", "Core", MicroEnterprise, "Terms & Conditions / Settings", 96, 84_800m, 0m),

            // Optional Small Enterprise Modules (5) — standalone sum ₱2,500/mo vs Small bundle +₱2,000/mo (saves ₱500/mo)
            new(ErpModules.Procurement, "Procurement Management", "Optional Add-On", SmallEnterprise, "Procurement Management", 72, 63_600m, 450m),
            new(ErpModules.Suppliers, "Supplier Management", "Optional Add-On", SmallEnterprise, "Supplier Management", 96, 84_800m, 550m),
            new(ErpModules.Deliveries, "Deliveries Management", "Optional Add-On", SmallEnterprise, "Delivery Management", 96, 84_800m, 550m),
            new(ErpModules.Finance, "Finance & Tax", "Optional Add-On", SmallEnterprise, "Financial Management", 48, 42_400m, 350m),
            new(ErpModules.Payroll, "Payroll Management", "Optional Add-On", SmallEnterprise, "Payroll Management", 96, 84_800m, 600m),

            // Optional Medium Enterprise Module (1) — highest single ProjectLibre module effort/cost
            new(ErpModules.Branches, "Branch Management", "Enterprise Add-On", MediumEnterprise, "Branch Management", 120, 106_000m, 3_500m)
        };

        public static ModulePricingSpec? GetModuleSpec(string moduleKey) =>
            ModuleCatalog.FirstOrDefault(m => m.ModuleKey.Equals(moduleKey, StringComparison.OrdinalIgnoreCase));

        public static decimal GetModuleAddOnPrice(string moduleKey) =>
            GetModuleSpec(moduleKey)?.MonthlyAddOnPrice ?? 0m;

        public static decimal CalculateEffectiveMonthlyPrice(string planName, IEnumerable<string> enabledModuleKeys)
        {
            string normalizedPlan = NormalizePlan(planName);
            decimal basePrice = GetMonthlyPrice(normalizedPlan);
            var included = new HashSet<string>(GetDefaultModules(normalizedPlan), StringComparer.OrdinalIgnoreCase);
            var enabled = new HashSet<string>(enabledModuleKeys ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);

            decimal addOnTotal = ModuleCatalog
                .Where(m => enabled.Contains(m.ModuleKey) && !included.Contains(m.ModuleKey))
                .Sum(m => m.MonthlyAddOnPrice);

            return basePrice + addOnTotal;
        }
    }

    public class TenantSubscription
    {
        public int TenantSubscriptionId { get; set; }
        public int CompanyId { get; set; }
        public string PlanName { get; set; } = SubscriptionPlans.MicroEnterprise;
        public string BillingCycle { get; set; } = "Monthly"; // Monthly, Annual
        public decimal MonthlyPrice { get; set; } = 2499m;
        public string Status { get; set; } = "Active"; // Active, Trial, Past Due, Suspended, Cancelled
        public DateTime StartDate { get; set; } = DateTime.UtcNow;
        public DateTime RenewalDate { get; set; } = DateTime.UtcNow.AddMonths(1);
        public int MaxUsers { get; set; } = 15;
        public string? Notes { get; set; }
    }
}

