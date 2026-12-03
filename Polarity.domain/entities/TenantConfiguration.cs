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

        public static decimal GetMonthlyPrice(string planName) => planName switch
        {
            MicroEnterprise => 1499m,
            SmallEnterprise => 2499m,
            MediumEnterprise => 4999m,
            _ => 1499m
        };

        public static int GetDefaultMaxUsers(string planName) => planName switch
        {
            MicroEnterprise => 15,
            SmallEnterprise => 35,
            MediumEnterprise => 100,
            _ => 15
        };

        public static string[] GetDefaultModules(string planName) => planName switch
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
        public decimal MonthlyPrice { get; set; } = 1499m;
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

