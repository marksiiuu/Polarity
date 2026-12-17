namespace Polarity.domain.entities
{
    public static class ErpModules
    {
        public const string Dashboard = "dashboard";
        public const string Pos = "pos";
        public const string Sales = "sales";
        public const string Customers = "customers";
        public const string Inventory = "inventory";
        public const string Employees = "employees";
        public const string Departments = "departments";
        public const string LeaveAttendance = "leave_attendance";
        public const string MyAttendance = "my_attendance";
        public const string Users = "users";
        public const string Reports = "reports";

        // Optional / Enterprise modules
        public const string Procurement = "procurement";
        public const string Suppliers = "suppliers";
        public const string Deliveries = "deliveries";
        public const string Finance = "finance";
        public const string Payroll = "payroll";
        public const string Branches = "branches";
        public const string Backup = "backup";
        public const string Settings = "settings";

        public static readonly string[] CoreModules =
        {
            Dashboard, Pos, Sales, Customers, Inventory, Employees, Departments, LeaveAttendance, MyAttendance, Users, Reports
        };

        public static readonly string[] AllModules =
        {
            Dashboard, Pos, Sales, Customers, Inventory, Procurement, Suppliers, Deliveries,
            Finance, Payroll, Employees, Departments, LeaveAttendance, MyAttendance, Users, Branches, Reports, Backup, Settings
        };
    }

    public class TenantModule
    {
        public int TenantModuleId { get; set; }
        public int CompanyId { get; set; }
        public string ModuleKey { get; set; } = string.Empty;
        public bool IsEnabled { get; set; } = true;
    }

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

        public static string[] GetAvailableUpgrades(string? currentPlan) =>
            All.Where(p => GetPlanRank(p) > GetPlanRank(currentPlan)).ToArray();

        public static string GetDescription(string? planName) => NormalizePlan(planName) switch
        {
            MicroEnterprise => "Core ERP modules: Dashboard, POS, Sales, Customers, Inventory, Employees, Departments, Users, Reports, and Settings.",
            SmallEnterprise => "Everything in Micro plus Procurement, Suppliers, Deliveries, Finance & Tax, Payroll, and Cloud Backup.",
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
            MicroEnterprise => ErpModules.CoreModules.Concat(new[] { ErpModules.Settings }).ToArray(),
            SmallEnterprise => ErpModules.AllModules.Where(m => m != ErpModules.Branches).ToArray(),
            MediumEnterprise => ErpModules.AllModules,
            _ => ErpModules.CoreModules.Concat(new[] { ErpModules.Settings }).ToArray()
        };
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

    public class PlatformSetting
    {
        public int PlatformSettingId { get; set; }
        public string SettingKey { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
        public string? UpdatedBy { get; set; }
    }

    public class CodeSequence
    {
        public string SequenceName { get; set; } = string.Empty;
        public int LastValue { get; set; }
    }

    public class CompensationSetting
    {
        public int CompensationSettingId { get; set; }
        public decimal DefaultBasicSalary { get; set; } = 22000m;
        public decimal DefaultAllowance { get; set; } = 2000m;
        public decimal DefaultDeduction { get; set; } = 1000m;
        public decimal CorporateTaxRatePercent { get; set; } = 20m;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}

