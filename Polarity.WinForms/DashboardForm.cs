using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.WinForms.Services;
using Polarity.WinForms.Ui;

namespace Polarity.WinForms
{
    public partial class DashboardForm : Form
    {
        private readonly InventoryApiService _inventoryApi = new();
        private SidebarNav _sidebar = null!;
        private Panel _pnlContent = null!;
        private ComboBox _cboBranch = null!;

        public DashboardForm()
        {
            InitializeComponent();
            BuildShell();
            Navigate("dashboard");
        }

        private void BuildShell()
        {
            Text = "Polarity ERP";
            WindowState = FormWindowState.Maximized;
            MinimumSize = new Size(1240, 720);
            BackColor = Theme.Navy;
            ForeColor = Theme.Text;
            Font = Theme.Body;

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = Theme.Navy,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 270));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            _sidebar = new SidebarNav();
            _sidebar.ItemSelected += Navigate;
            root.Controls.Add(_sidebar, 0, 0);

            var right = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = Theme.Navy,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            right.Controls.Add(CreateTopbar(), 0, 0);

            _pnlContent = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Navy,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            right.Controls.Add(_pnlContent, 0, 1);

            root.Controls.Add(right, 1, 0);
            Controls.Add(root);
        }

        private Panel CreateTopbar()
        {
            var topbar = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Sidebar,
                Padding = new Padding(28, 12, 28, 12)
            };

            var bottomBorder = new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = Theme.Border };
            topbar.Controls.Add(bottomBorder);

            string companyLabel = Session.IsSignedIn
                ? $"Company #{Session.CompanyId}  •  {DateTime.Now:dddd, MMM dd, yyyy}"
                : DateTime.Now.ToString("dddd, MMM dd, yyyy");
            var lblContext = UiKit.Label(companyLabel, 9.5f, Theme.Muted);
            lblContext.Location = new Point(28, 22);

            _cboBranch = UiKit.Combo(175);
            _cboBranch.Items.AddRange(new object[] { "●  Main Branch" });
            _cboBranch.SelectedIndex = 0;

            var btnSignOut = UiKit.Button("Sign Out", ButtonKind.Secondary, 96, (_, _) =>
            {
                if (Dialogs.Confirm(this, "Sign out of Polarity ERP?", "Sign Out"))
                {
                    Close();
                    Application.Restart();
                }
            });
            btnSignOut.Height = 34;

            topbar.Controls.Add(lblContext);
            topbar.Controls.Add(_cboBranch);
            topbar.Controls.Add(btnSignOut);

            topbar.Resize += (_, _) =>
            {
                btnSignOut.Location = new Point(topbar.Width - btnSignOut.Width - 28, 15);
                _cboBranch.Location = new Point(btnSignOut.Left - _cboBranch.Width - 12, 17);
            };

            return topbar;
        }

        private void Navigate(string key)
        {
            _sidebar.SetActive(key);

            PageBase page = key switch
            {
                "dashboard" => new DashboardPage(Navigate),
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
                "users" => new UserManagementPage(),
                "branches" => new BranchManagementPage(),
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
}
