using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.Services;
using Polarity.Ui;

namespace Polarity
{
    public partial class DashboardForm : Form
    {
        private readonly InventoryApiService _inventoryApi = new();
        private readonly OperationsApiService _opsApi = new();
        private SidebarNav _sidebar = null!;
        private bool _isLoggingOut;
        private bool _loadingBranches;

        private sealed record TopBranchOpt(int? BranchId, string Label)
        {
            public override string ToString() => Label;
        }

        public DashboardForm()
        {
            InitializeComponent();
            Session.ResetBranchContext();
            BuildShell();
            _ = LoadTopBranchesAsync();
            Navigate("dashboard");
            FormClosed += (_, _) => { if (!_isLoggingOut) Application.Exit(); };
        }

        private void BuildShell()
        {
            Font = Theme.Body;

            pnlSidebarHost.Controls.Clear();
            _sidebar = new SidebarNav { Dock = DockStyle.Fill };
            _sidebar.ItemSelected += Navigate;
            pnlSidebarHost.Controls.Add(_sidebar);

            lblContext.Text = Session.IsSignedIn
                ? $"Company #{Session.CompanyId} • {DateTime.Now:dddd, MMM dd, yyyy}"
                : DateTime.Now.ToString("dddd, MMM dd, yyyy");

            UiKit.AttachButtonAutoFit(btnTerms, 88);
            UiKit.AttachButtonAutoFit(btnSignOut, 100);
            _cboBranch.Width = 290;
            _cboBranch.DropDownWidth = 340;
            void PositionTopbarControls()
            {
                if (pnlTopbar.ClientSize.Width > 0)
                {
                    btnSignOut.Left = pnlTopbar.ClientSize.Width - btnSignOut.Width - 28;
                    btnTerms.Left = btnSignOut.Left - btnTerms.Width - 10;
                }
                int rightAnchor = btnTerms.Left - 14;
                int minLeft = lblContext.Right + 16;
                int targetWidth = Math.Max(180, Math.Min(290, rightAnchor - minLeft));
                _cboBranch.Width = targetWidth;
                _cboBranch.Left = Math.Max(minLeft, rightAnchor - _cboBranch.Width);
            }
            PositionTopbarControls();
            pnlTopbar.Resize += (_, _) => PositionTopbarControls();
            lblContext.SizeChanged += (_, _) => PositionTopbarControls();
            btnTerms.SizeChanged += (_, _) => PositionTopbarControls();
            btnSignOut.SizeChanged += (_, _) => PositionTopbarControls();
            _cboBranch.SelectedIndexChanged += OnTopBranchChanged;
            if (_cboBranch.Items.Count > 0)
                _cboBranch.SelectedIndex = 0;
            _cboBranch.Visible = Session.IsModuleEnabled(ErpModules.Branches);
        }

        private async Task LoadTopBranchesAsync()
        {
            if (!Session.IsSignedIn || !Session.IsModuleEnabled(ErpModules.Branches)) return;
            _loadingBranches = true;
            int? previousBranchId = Session.ActiveBranchId;
            try
            {
                var branches = await _opsApi.GetBranchesAsync();
                _cboBranch.Items.Clear();
                _cboBranch.Items.Add(new TopBranchOpt(null, "All Branches (Consolidated)"));
                int selectIdx = 0;
                Branch? matchedUserBranch = null;
                foreach (var b in branches.Where(x => x.IsActive).OrderByDescending(x => x.IsHeadOffice).ThenBy(x => x.BranchId))
                {
                    string label = b.IsHeadOffice ? $"{b.BranchCode} — {b.BranchName} (Main Branch)" : $"{b.BranchCode} — {b.BranchName}";
                    int idx = _cboBranch.Items.Add(new TopBranchOpt(b.BranchId, label));
                    if ((Session.Current.BranchId.HasValue && Session.Current.BranchId.Value == b.BranchId) ||
                        (!string.IsNullOrWhiteSpace(Session.Current.Branch) &&
                         (string.Equals(Session.Current.Branch, b.BranchName, StringComparison.OrdinalIgnoreCase) ||
                          (b.IsHeadOffice && Session.Current.Branch.Contains("Main", StringComparison.OrdinalIgnoreCase)))))
                    {
                        matchedUserBranch = b;
                        selectIdx = idx;
                    }
                }

                // Main Branch (Branch 1 / IsHeadOffice) & Admins default/can switch across Consolidated + any branch.
                // Sub-branch non-Manager staff remain scoped to their assigned branch.
                bool isMainBranchOrAdmin = Session.IsAdminOrAbove
                    || matchedUserBranch == null
                    || matchedUserBranch.IsHeadOffice;
                if (Session.IsAdminOrAbove || matchedUserBranch == null)
                    selectIdx = 0;

                if (isMainBranchOrAdmin && previousBranchId.HasValue)
                {
                    for (int i = 0; i < _cboBranch.Items.Count; i++)
                    {
                        if (_cboBranch.Items[i] is TopBranchOpt opt && opt.BranchId == previousBranchId.Value)
                        {
                            selectIdx = i;
                            break;
                        }
                    }
                }

                _cboBranch.Enabled = isMainBranchOrAdmin || Session.IsManagerOrAbove;
                _cboBranch.SelectedIndex = selectIdx;
                if (_cboBranch.SelectedItem is TopBranchOpt sel)
                {
                    Session.ActiveBranchId = sel.BranchId;
                    Session.ActiveBranchName = sel.BranchId.HasValue ? sel.Label : null;
                    if (Session.ActiveBranchId != previousBranchId && _pnlContent.Controls.Count > 0 && _pnlContent.Controls[0] is PageBase activePage)
                        _ = activePage.LoadAsync();
                }
            }
            catch { }
            finally { _loadingBranches = false; }
        }

        private void OnTopBranchChanged(object? sender, EventArgs e)
        {
            if (_loadingBranches) return;
            if (_cboBranch.SelectedItem is TopBranchOpt sel)
            {
                Session.ActiveBranchId = sel.BranchId;
                Session.ActiveBranchName = sel.BranchId.HasValue ? sel.Label : null;
                if (_pnlContent.Controls.Count > 0 && _pnlContent.Controls[0] is PageBase pb)
                    _ = pb.LoadAsync();
            }
        }

        private async void btnTerms_Click(object? sender, EventArgs e)
        {
            try
            {
                using var dlg = new TermsViewerDialog();
                await dlg.LoadTermsAsync();
                dlg.ShowDialog(this);
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Unable to open Terms & Conditions.", ex);
            }
        }

        private void btnSignOut_Click(object? sender, EventArgs e)
        {
            if (Dialogs.Confirm(this, "Log out of Polarity ERP?", "Logout"))
            {
                _isLoggingOut = true;
                Session.ResetBranchContext();
                Close();
                Application.Restart();
            }
        }

        private void Navigate(string key)
        {
            if (key != "modules" && !Session.IsModuleEnabled(key))
            {
                Dialogs.Warn(this, "This module is not enabled for your organization.");
                return;
            }
            _sidebar.SetActive(key);

            PageBase page = key switch
            {
                "dashboard" => new DashboardPage(Navigate),
                "my_attendance" => new MyAttendancePage(),
                "pos" => new PosPage(() => Navigate("sales")),
                "sales" => new SalesManagementPage(() => Navigate("pos")),
                "customers" => new CustomersPage(),
                "inventory" => new InventoryPage(_inventoryApi, ShowAddProduct, OpenEditProduct),
                "suppliers" => new SuppliersPage(),
                "procurement" => new ProcurementPage(),
                "deliveries" => new DeliveriesPage(),
                "finance" => new FinancePage(),
                "payroll" => new PayrollPage(),
                "employees" => new EmployeePage(),
                "departments" => new DepartmentPage(),
                "leave_attendance" => new LeaveAttendancePage(),
                "users" => new UserManagementPage(),
                "branches" => new BranchManagementPage(RefreshTopBranchesAsync),
                "modules" => new ModuleManagementPage(),
                "reports" => new ReportsPage(),
                "backup" => new BackupRestorePage(),
                "settings" => new SettingsPage(RefreshAfterSubscriptionUpgradeAsync),
                _ => new DashboardPage(Navigate)
            };

            ShowPage(page);
        }

        public Task RefreshTopBranchesAsync() => LoadTopBranchesAsync();

        public async Task RefreshAfterSubscriptionUpgradeAsync(string[] enabledModules)
        {
            if (Session.IsSignedIn)
                Session.Current.EnabledModules = enabledModules ?? Array.Empty<string>();

            var oldSidebar = _sidebar;
            pnlSidebarHost.Controls.Clear();
            _sidebar = new SidebarNav { Dock = DockStyle.Fill };
            _sidebar.ItemSelected += Navigate;
            pnlSidebarHost.Controls.Add(_sidebar);
            _sidebar.SetActive("settings");
            oldSidebar?.Dispose();

            _cboBranch.Visible = Session.IsModuleEnabled(ErpModules.Branches);
            if (_cboBranch.Visible)
                await LoadTopBranchesAsync();
        }

        private void ShowPage(PageBase page)
        {
            var old = _pnlContent.Controls.Cast<Control>().ToList();
            _pnlContent.SuspendLayout();
            _pnlContent.Controls.Clear();
            _pnlContent.Controls.Add(page);
            _pnlContent.ResumeLayout();
            foreach (var c in old) c.Dispose();
            _ = page.LoadAsync();
        }

        private void ShowAddProduct()
        {
            var old = _pnlContent.Controls.Cast<Control>().ToList();
            _pnlContent.Controls.Clear();
            foreach (var c in old) c.Dispose();
            var addProduct = new AddProductControl(
                _inventoryApi,
                onSaved: () => Navigate("inventory"),
                onCancel: () => Navigate("inventory"));
            _pnlContent.Controls.Add(addProduct);
        }

        private void OpenEditProduct(Product product)
        {
            var old = _pnlContent.Controls.Cast<Control>().ToList();
            _pnlContent.Controls.Clear();
            foreach (var c in old) c.Dispose();
            var editControl = new EditProductControl(
                _inventoryApi,
                product,
                onSaved: () => Navigate("inventory"),
                onCancel: () => Navigate("inventory"));
            _pnlContent.Controls.Add(editControl);
        }
    }

    internal sealed class TermsViewerDialog : Form
    {
        private readonly MasterAdminApiService _api = new();
        private readonly Label _lblTitle, _lblMeta;
        private readonly TextBox _txtContent;

        public TermsViewerDialog()
        {
            Text = "Terms & Conditions";
            Size = new Size(640, 500);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = Theme.Card;
            ForeColor = Theme.Text;

            _lblTitle = UiKit.Label("Terms & Conditions", 13f, Theme.Gold, true);
            _lblTitle.UseMnemonic = false;
            _lblTitle.Location = new Point(24, 20);
            _lblMeta = UiKit.Label("Loading...", 8.5f, Theme.Muted, false);
            _lblMeta.Location = new Point(24, 48);

            _txtContent = new TextBox
            {
                Location = new Point(24, 78),
                Size = new Size(576, 325),
                Multiline = true,
                ReadOnly = true,
                ShortcutsEnabled = false,
                ContextMenuStrip = new ContextMenuStrip(),
                TabStop = false,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Theme.Navy,
                ForeColor = Theme.Text,
                BorderStyle = BorderStyle.FixedSingle,
                Font = Theme.Font(10f)
            };

            var btnClose = UiKit.Button("Close", ButtonKind.Primary, 100, (_, _) => Close());
            btnClose.Location = new Point(500, 415);

            Controls.Add(_lblTitle);
            Controls.Add(_lblMeta);
            Controls.Add(_txtContent);
            Controls.Add(btnClose);
        }

        public async Task LoadTermsAsync()
        {
            try
            {
                var terms = await _api.GetTermsAsync();
                _lblTitle.Text = terms.Title;
                _lblMeta.Text = $"Last updated: {terms.UpdatedAt.ToLocalTime():MMM dd, yyyy HH:mm} • By {terms.UpdatedBy ?? "Super Admin"}";
                _txtContent.Text = terms.Content;
                _txtContent.SelectionStart = 0;
                _txtContent.SelectionLength = 0;
            }
            catch (Exception ex)
            {
                _lblMeta.Text = "Unable to load terms.";
                _txtContent.Text = ex.Message;
            }
        }
    }
}
