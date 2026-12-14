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
        private SidebarNav _sidebar = null!;
        private bool _isLoggingOut;

        public DashboardForm()
        {
            InitializeComponent();
            BuildShell();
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

            if (_cboBranch.Items.Count > 0)
                _cboBranch.SelectedIndex = 0;
            _cboBranch.Visible = Session.IsModuleEnabled(ErpModules.Branches);
        }

        private async void btnTerms_Click(object? sender, EventArgs e)
        {
            using var dlg = new TermsViewerDialog();
            await dlg.LoadTermsAsync();
            dlg.ShowDialog(this);
        }

        private void btnSignOut_Click(object? sender, EventArgs e)
        {
            if (Dialogs.Confirm(this, "Log out of Polarity ERP?", "Logout"))
            {
                _isLoggingOut = true;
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
                "branches" => new BranchManagementPage(),
                "modules" => new ModuleManagementPage(),
                "reports" => new ReportsPage(),
                "backup" => new BackupRestorePage(),
                "settings" => new SettingsPage(),
                _ => new DashboardPage(Navigate)
            };

            ShowPage(page);
        }

        private void ShowPage(PageBase page)
        {
            _pnlContent.SuspendLayout();
            _pnlContent.Controls.Clear();
            _pnlContent.Controls.Add(page);
            _pnlContent.ResumeLayout();
            _ = page.LoadAsync();
        }

        private void ShowAddProduct()
        {
            _pnlContent.Controls.Clear();
            var addProduct = new AddProductControl(
                _inventoryApi,
                onSaved: () => Navigate("inventory"),
                onCancel: () => Navigate("inventory"));
            _pnlContent.Controls.Add(addProduct);
        }

        private void OpenEditProduct(Product product)
        {
            _pnlContent.Controls.Clear();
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
