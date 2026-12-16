using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    [System.ComponentModel.DesignerCategory("Code")]
    public class EmployeePage : PageBase
    {
        private readonly HrApiService _api = new();
        private Label _lblTotal = null!, _lblActive = null!, _lblInactive = null!, _lblPayrollBase = null!;
        private TextBox _txtSearch = null!;
        private ComboBox _cboDept = null!;
        private DataGridView _grid = null!;
        private GridPager _pager = null!;
        private List<Employee> _employees = new();

        private record DeptOpt(int? Id, string Name) { public override string ToString() => Name; }

        public EmployeePage()
            : base("Employee Management", "Manage employee directory, profiles, salary rates, and employment history.")
        {
            AddActions(
                UiKit.Button("+ Add Employee", ButtonKind.Primary, 145, OnAdd),
                UiKit.Button("Export PDF", ButtonKind.Secondary, 115, OnExportPdf),
                UiKit.Button("Compensation Defaults", ButtonKind.Secondary, 185, (_, _) =>
                {
                    using var dlg = new CompensationDefaultsDialog();
                    dlg.ShowDialog(this);
                }),
                UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync())
            );

            SetCards(
                UiKit.SummaryCard("Total Employees", out _lblTotal, out _, Theme.Info),
                UiKit.SummaryCard("Active Staff", out _lblActive, out _, Theme.Success),
                UiKit.SummaryCard("Separated / On Leave", out _lblInactive, out _, Theme.Warning),
                UiKit.SummaryCard("Monthly Base Payroll", out _lblPayrollBase, out _, Theme.Gold)
            );

            _txtSearch = UiKit.SearchBox("Search ID, name, position, department…", 300);
            _txtSearch.TextChanged += (_, _) => ApplyFilter();

            _cboDept = UiKit.Combo(180);
            _cboDept.SelectedIndexChanged += (_, _) => ApplyFilter();
            AddFilters(_txtSearch, _cboDept);

            _grid = UiKit.Grid();
            _grid.Columns.Add("Code", "Employee ID");
            _grid.Columns.Add("Name", "Full Name");
            _grid.Columns.Add("Branch", "Branch");
            _grid.Columns.Add("Dept", "Department");
            _grid.Columns.Add("Pos", "Position");
            _grid.Columns.Add("Phone", "Contact");
            _grid.Columns.Add("Salary", "Basic Salary");
            _grid.Columns.Add("Status", "Status");

            _grid.Columns["Code"]!.FillWeight = 78;
            _grid.Columns["Code"]!.MinimumWidth = 88;
            _grid.Columns["Name"]!.FillWeight = 105;
            _grid.Columns["Branch"]!.FillWeight = 72;
            _grid.Columns["Dept"]!.FillWeight = 76;
            _grid.Columns["Pos"]!.FillWeight = 102;
            _grid.Columns["Phone"]!.FillWeight = 78;
            _grid.Columns["Salary"]!.FillWeight = 74;
            _grid.Columns["Status"]!.FillWeight = 78;

            UiKit.ColorStatusColumn(_grid, "Status");

            _grid.Columns.Add(UiKit.GridButton("View", "Profile", 86));
            _grid.Columns.Add(UiKit.GridButton("Edit", "Edit", 72));
            _grid.Columns.Add(UiKit.GridButton("Separate", "", 112));
            _grid.CellContentClick += OnGridClick;

            SetContent(_grid);
            _pager = new GridPager(_grid);
            SetFooter(_pager);
        }

        public override async Task LoadAsync()
        {
            ShowLoading("Loading employees…");
            try
            {
                var eTask = _api.GetEmployeesAsync();
                var dTask = _api.GetDepartmentsAsync();
                await Task.WhenAll(eTask, dTask);

                _employees = eTask.Result;
                _cboDept.Items.Clear();
                _cboDept.Items.Add(new DeptOpt(null, "All Departments"));
                foreach (var d in dTask.Result) _cboDept.Items.Add(new DeptOpt(d.DepartmentId, d.DepartmentName));
                _cboDept.SelectedIndex = 0;

                _lblTotal.Text = _employees.Count.ToString("#,##0");
                _lblActive.Text = _employees.Count(e => e.IsActive).ToString("#,##0");
                _lblInactive.Text = _employees.Count(e => !e.IsActive || e.EmploymentStatus != EmploymentStatus.Active).ToString("#,##0");
                _lblPayrollBase.Text = Theme.Money(_employees.Where(e => e.IsActive).Sum(e => e.BasicSalary));

                ApplyFilter();
            }
            catch (Exception ex) { ShowError("Unable to load employees: " + ex.Message, LoadAsync); }
        }

        private void ApplyFilter()
        {
            var term = _txtSearch.Text.Trim();
            var deptId = (_cboDept.SelectedItem as DeptOpt)?.Id;
            var filtered = _employees.Where(e =>
            {
                if (deptId.HasValue && e.DepartmentId != deptId) return false;
                if (!string.IsNullOrEmpty(term))
                {
                    return e.FullName.Contains(term, StringComparison.OrdinalIgnoreCase)
                        || e.EmployeeCode.Contains(term, StringComparison.OrdinalIgnoreCase)
                        || e.Position.Contains(term, StringComparison.OrdinalIgnoreCase)
                        || (e.DepartmentName?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false);
                }
                return true;
            }).ToList();

            _pager.SetRows(filtered.Select(e => new object[]
            {
                e.EmployeeCode, e.FullName, e.BranchName ?? "Head Office", e.DepartmentName ?? "—", e.Position,
                e.ContactNumber ?? "—", Theme.Money(e.BasicSalary), e.EmploymentStatus,
                "Profile", "Edit", e.EmploymentStatus == EmploymentStatus.Terminated ? "Separated" : "Separate"
            }).ToList(), filtered.Select(e => (object?)e).ToList());

            if (_employees.Count == 0) ShowEmpty("No employees yet. Click '+ Add Employee' to add one.");
            else HideState();
        }

        private void OnExportPdf(object? sender, EventArgs e)
        {
            try
            {
                ReportExport.ExportGridPdf(
                    this,
                    _grid,
                    "Employee Directory Report",
                    $"As of {DateTime.Now:yyyy-MM-dd}",
                    null,
                    ("Total Employees", _lblTotal.Text),
                    ("Active Staff", _lblActive.Text),
                    ("Separated / On Leave", _lblInactive.Text),
                    ("Monthly Base Payroll", _lblPayrollBase.Text));
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Unable to export employee PDF report.", ex);
            }
        }

        private async void OnGridClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].Tag is not Employee emp) return;
            var col = _grid.Columns[e.ColumnIndex].Name;

            if (col == "View")
            {
                using var dlg = new EmployeeProfileDialog(emp);
                dlg.ShowDialog(this);
            }
            else if (col == "Edit")
            {
                using var dlg = new EmployeeFormDialog(emp);
                if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
            }
            else if (col == "Separate")
            {
                if (emp.EmploymentStatus == EmploymentStatus.Terminated)
                {
                    Dialogs.Info(this, $"{emp.FullName} is already marked Terminated (separated).");
                    return;
                }
                using var dlg = new TerminateEmployeeDialog(emp);
                if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
            }
        }

        private async void OnAdd(object? sender, EventArgs e)
        {
            using var dlg = new EmployeeFormDialog();
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }
    }
}

