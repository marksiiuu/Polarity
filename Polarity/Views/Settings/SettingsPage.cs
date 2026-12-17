using System.Drawing;
using System.Windows.Forms;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    /// <summary>
    /// Dedicated Settings module focused on organization context, system runtime configuration,
    /// active Core vs Optional module status, and quick module pointers.
    /// </summary>
    [System.ComponentModel.DesignerCategory("Code")]
    public class SettingsPage : PageBase
    {
        private readonly OperationsApiService _opsApi = new();

        private readonly Label _lblOrgVal, _lblOrgCap;
        private readonly Label _lblModVal, _lblModCap;
        private readonly Label _lblBranchVal, _lblBranchCap;
        private readonly Label _lblRuntimeVal, _lblRuntimeCap;

        private readonly Label _lblSysInfo;
        private readonly DataGridView _modulesGrid;

        public SettingsPage(Func<string[], Task>? _ = null)
            : base("Settings", "System runtime, tenant context, currency/tax rules, and module configuration.")
        {
            AddActions(UiKit.Button("↻ Refresh", ButtonKind.Secondary, 110, async (_, _) => await LoadAsync()));

            SetCards(
                UiKit.SummaryCard("Organization", out _lblOrgVal, out _lblOrgCap, Theme.Gold),
                UiKit.SummaryCard("Enabled Modules", out _lblModVal, out _lblModCap, Theme.Info),
                UiKit.SummaryCard("Active Branch Scope", out _lblBranchVal, out _lblBranchCap, Theme.Success),
                UiKit.SummaryCard("Platform Auth & Currency", out _lblRuntimeVal, out _lblRuntimeCap, Theme.Gold));

            var scrollHost = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                BackColor = Theme.Navy
            };

            var stack = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = Theme.Navy,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var sysSection = UiKit.Section(
                "System & Tenant Configuration",
                "Application runtime, authentication context, and where to configure subscription plans or inventory thresholds.",
                out var sysBody);
            sysSection.Dock = DockStyle.Top;
            sysSection.Height = 250;
            sysSection.Margin = new Padding(0, 0, 0, 14);

            _lblSysInfo = new Label
            {
                Dock = DockStyle.Fill,
                Font = Theme.Font(10f),
                ForeColor = Theme.Text,
                BackColor = Theme.Card,
                Padding = new Padding(0, 6, 0, 0),
                UseMnemonic = false,
                Text = BuildSystemInfoText(null)
            };
            sysBody.Controls.Add(_lblSysInfo);

            var modSection = UiKit.Section(
                "Active Module Access",
                $"Overview of all {ErpModules.CoreModules.Length} Core modules (always active) and optional enterprise modules for your organization.",
                out var modBody);
            modSection.Dock = DockStyle.Top;
            modSection.Height = 440;
            modSection.Margin = new Padding(0, 0, 0, 10);

            _modulesGrid = UiKit.Grid();
            _modulesGrid.Columns.Add("ModuleName", "Module");
            _modulesGrid.Columns.Add("Category", "Category");
            _modulesGrid.Columns.Add("IncludedInPlan", "Plan Tier");
            _modulesGrid.Columns.Add("Status", "Status");

            _modulesGrid.Columns["ModuleName"]!.FillWeight = 34;
            _modulesGrid.Columns["Category"]!.FillWeight = 22;
            _modulesGrid.Columns["IncludedInPlan"]!.FillWeight = 24;
            _modulesGrid.Columns["Status"]!.FillWeight = 20;
            UiKit.ColorStatusColumn(_modulesGrid, "Status");
            modBody.Controls.Add(_modulesGrid);

            stack.Controls.Add(sysSection, 0, 0);
            stack.Controls.Add(modSection, 0, 1);
            scrollHost.Controls.Add(stack);

            SetContent(scrollHost);
        }

        public override async Task LoadAsync()
        {
            ShowLoading("Loading system and tenant configuration...");
            try
            {
                var overview = await _opsApi.GetTenantSubscriptionAsync();
                RenderSettings(overview);
                HideState();
            }
            catch
            {
                // Fallback cleanly to signed-in session state if subscription endpoint isn't accessible
                RenderSettings(null);
                HideState();
            }
        }

        private void RenderSettings(TenantSubscriptionOverviewDto? overview)
        {
            _lblOrgVal.Text = overview?.CompanyCode ?? $"Company #{Session.CompanyId}";
            _lblOrgCap.Text = overview != null
                ? $"{overview.CompanyName} • {overview.CurrentPlan}"
                : (Session.Current.CompanyName ?? "Tenant Organization");

            int activeCount = overview?.EnabledModules.Count
                ?? (Session.Current.EnabledModules?.Length ?? ErpModules.CoreModules.Length);
            _lblModVal.Text = $"{activeCount} / {ErpModules.AllModules.Length}";
            _lblModCap.Text = $"{ErpModules.CoreModules.Length} Core required across all tiers";

            _lblBranchVal.Text = Session.ActiveBranchId.HasValue
                ? (Session.ActiveBranchName ?? $"Branch #{Session.ActiveBranchId.Value}")
                : "Consolidated";
            _lblBranchCap.Text = Session.ActiveBranchId.HasValue
                ? "Branch-scoped session active"
                : "All active branches visible";

            _lblRuntimeVal.Text = $"{Theme.Currency} (PHP)";
            _lblRuntimeCap.Text = "Identity + JWT • 12% PH VAT Default";

            _lblSysInfo.Text = BuildSystemInfoText(overview);

            _modulesGrid.Rows.Clear();
            var enabledSet = new HashSet<string>(
                overview?.EnabledModules ?? (IEnumerable<string>)(Session.Current.EnabledModules ?? Array.Empty<string>()),
                StringComparer.OrdinalIgnoreCase);

            foreach (var spec in SubscriptionPlans.ModuleCatalog)
            {
                bool isCore = ErpModules.CoreModules.Contains(spec.ModuleKey, StringComparer.OrdinalIgnoreCase);
                bool enabled = isCore || enabledSet.Contains(spec.ModuleKey);
                _modulesGrid.Rows.Add(
                    spec.ModuleName,
                    spec.Category,
                    spec.IncludedInPlan,
                    enabled ? "Active" : "Inactive");
            }
        }

        private static string BuildSystemInfoText(TenantSubscriptionOverviewDto? overview)
        {
            string orgLine = overview != null
                ? $"{overview.CompanyName} ({overview.CompanyCode}) — Company #{Session.CompanyId}"
                : $"{Session.Current.CompanyName ?? "Tenant Organization"} — Company #{Session.CompanyId}";

            string modLine = overview != null && overview.EnabledModules.Count > 0
                ? string.Join(", ", overview.EnabledModules.Select(FormatModuleName))
                : string.Join(", ", (Session.Current.EnabledModules ?? Array.Empty<string>()).Select(FormatModuleName));

            return
                $"Organization:         {orgLine}\n" +
                $"Application:          Polarity IT Trading ERP\n" +
                $"Signed-In User:       {Session.Current.FullName} ({Session.Current.Email})  •  Role: {Session.PrimaryRole}\n" +
                $"API Endpoint:         {ApiClientBase.ApiBaseUrl}\n" +
                $"Currency / Auth:      {Theme.Currency} (PHP)  •  ASP.NET Core Identity + JWT Bearer\n" +
                $"Module Notes:         Low Stock Thresholds live in Inventory Management -> 'Low Stock Threshold'.\n" +
                $"Subscription & Tiers: Manage plan upgrades and optional add-ons in the 'Subscription Plan' module.\n" +
                $"Active Modules:       {modLine}";
        }

        internal static string FormatModuleName(string key) => (key ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "dashboard" => "Dashboard",
            "pos" => "POS",
            "sales" => "Sales",
            "customers" => "Customers",
            "inventory" => "Inventory",
            "procurement" => "Procurement",
            "suppliers" => "Suppliers",
            "deliveries" => "Deliveries",
            "finance" => "Finance & Tax",
            "payroll" => "Payroll",
            "employees" => "Employees",
            "departments" => "Departments",
            "leave_attendance" => "Leave & Attendance",
            "my_attendance" => "My Time Attendance",
            "users" => "User Management",
            "branches" => "Branch Management",
            "reports" => "Reports",
            "backup" => "Cloud Backup",
            "subscription" => "Subscription Plan",
            "settings" => "Settings",
            _ => key ?? string.Empty
        };
    }
}
