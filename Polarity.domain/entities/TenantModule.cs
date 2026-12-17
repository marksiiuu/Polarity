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
        public const string Subscription = "subscription";
        public const string Settings = "settings";

        public static readonly string[] CoreModules =
        {
            Dashboard, Pos, Sales, Customers, Inventory, Employees, Departments, LeaveAttendance, MyAttendance, Users, Reports,
            Backup, Subscription, Settings
        };

        public static readonly string[] AllModules =
        {
            Dashboard, Pos, Sales, Customers, Inventory, Procurement, Suppliers, Deliveries,
            Finance, Payroll, Employees, Departments, LeaveAttendance, MyAttendance, Users, Branches, Reports,
            Backup, Subscription, Settings
        };
    }

    public class TenantModule
    {
        public int TenantModuleId { get; set; }
        public int CompanyId { get; set; }
        public string ModuleKey { get; set; } = string.Empty;
        public bool IsEnabled { get; set; } = true;
    }
}

