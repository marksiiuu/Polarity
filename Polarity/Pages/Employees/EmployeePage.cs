using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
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
                UiKit.SummaryCard("Inactive / On Leave", out _lblInactive, out _, Theme.Warning),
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
            _grid.Columns.Add("Dept", "Department");
            _grid.Columns.Add("Pos", "Position");
            _grid.Columns.Add("Phone", "Contact");
            _grid.Columns.Add("Salary", "Basic Salary");
            _grid.Columns.Add("Status", "Status");

            _grid.Columns["Code"]!.FillWeight = 70;
            _grid.Columns["Name"]!.FillWeight = 115;
            _grid.Columns["Dept"]!.FillWeight = 85;
            _grid.Columns["Pos"]!.FillWeight = 120;
            _grid.Columns["Phone"]!.FillWeight = 80;
            _grid.Columns["Salary"]!.FillWeight = 80;
            _grid.Columns["Status"]!.FillWeight = 65;

            UiKit.ColorStatusColumn(_grid, "Status");

            _grid.Columns.Add(UiKit.GridButton("View", "Profile", 80));
            _grid.Columns.Add(UiKit.GridButton("Edit", "Edit", 70));
            _grid.Columns.Add(UiKit.GridButton("Toggle", "", 116));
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
                e.EmployeeCode, e.FullName, e.DepartmentName ?? "—", e.Position,
                e.ContactNumber ?? "—", Theme.Money(e.BasicSalary), e.EmploymentStatus,
                "Profile", "Edit", e.IsActive ? "Deactivate" : "Reactivate"
            }).ToList(), filtered.Select(e => (object?)e).ToList());

            if (_employees.Count == 0) ShowEmpty("No employees yet. Click '+ Add Employee' to add one.");
            else HideState();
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
            else if (col == "Toggle")
            {
                string verb = emp.IsActive ? "deactivate" : "reactivate";
                if (!Dialogs.Confirm(this, $"Are you sure you want to {verb} '{emp.FullName}'?", "Confirm Status", emp.IsActive))
                    return;
                await _api.ToggleEmployeeActiveAsync(emp.EmployeeId);
                await LoadAsync();
            }
        }

        private async void OnAdd(object? sender, EventArgs e)
        {
            using var dlg = new EmployeeFormDialog();
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }
    }

    public class DepartmentPage : PageBase
    {
        private readonly HrApiService _api = new();
        private readonly DataGridView _grid;
        private readonly GridPager _pager;

        public DepartmentPage()
            : base("Department Management", "Organize company departments and organizational units.")
        {
            AddActions(
                UiKit.Button("+ Add Department", ButtonKind.Primary, 160, OnAdd),
                UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync())
            );

            _grid = UiKit.Grid();
            _grid.Columns.Add("Code", "Code");
            _grid.Columns.Add("Name", "Department Name");
            _grid.Columns.Add("Desc", "Description");
            _grid.Columns.Add("Status", "Status");
            UiKit.ColorStatusColumn(_grid, "Status");
            _grid.Columns.Add(UiKit.GridButton("Edit", "Edit", 70));
            _grid.CellContentClick += OnGridClick;

            SetContent(_grid);
            _pager = new GridPager(_grid);
            SetFooter(_pager);
        }

        public override async Task LoadAsync()
        {
            ShowLoading("Loading departments…");
            try
            {
                var list = await _api.GetDepartmentsAsync();
                _pager.SetRows(list.Select(d => new object[]
                {
                    d.DepartmentCode, d.DepartmentName, d.Description ?? "—",
                    d.IsActive ? "Active" : "Inactive", "Edit"
                }).ToList(), list.Select(d => (object?)d).ToList());
                if (list.Count == 0) ShowEmpty("No departments yet. Click '+ Add Department' to create one.");
                else HideState();
            }
            catch (Exception ex) { ShowError("Unable to load departments: " + ex.Message, LoadAsync); }
        }

        private async void OnAdd(object? sender, EventArgs e)
        {
            using var dlg = new DeptDialog();
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }

        private async void OnGridClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Columns[e.ColumnIndex].Name != "Edit") return;
            if (_grid.Rows[e.RowIndex].Tag is not Department d) return;
            using var dlg = new DeptDialog(d);
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }

        private sealed class DeptDialog : DialogBase
        {
            private readonly HrApiService _api = new();
            private readonly Department? _editing;
            private readonly TextBox _code = UiKit.TextBox("e.g. DEPT-IT", 400);
            private readonly TextBox _name = UiKit.TextBox("Department name", 400);
            private readonly TextBox _desc = UiKit.TextBox("Description (optional)", 400);
            private readonly CheckBox _active = new() { Text = "Active", Checked = true, ForeColor = Theme.Text, AutoSize = true };
            private readonly Button _save;

            public DeptDialog(Department? editing = null) : base(editing == null ? "Add Department" : "Edit Department", 470, 390)
            {
                _editing = editing;
                var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
                stack.Controls.Add(UiKit.Field("Department Code *", _code, 400));
                stack.Controls.Add(UiKit.Field("Department Name *", _name, 400));
                stack.Controls.Add(UiKit.Field("Description", _desc, 400));
                stack.Controls.Add(_active);
                Body.Controls.Add(stack);

                if (editing != null)
                {
                    _code.Text = editing.DepartmentCode;
                    _name.Text = editing.DepartmentName;
                    _desc.Text = editing.Description ?? "";
                    _active.Checked = editing.IsActive;
                }

                _save = AddFooterButton("Save", ButtonKind.Primary, OnSave);
                AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);
            }

            private async void OnSave(object? sender, EventArgs e)
            {
                if (string.IsNullOrWhiteSpace(_code.Text) || string.IsNullOrWhiteSpace(_name.Text))
                {
                    Dialogs.Warn(this, "Code and name are required.");
                    return;
                }
                _save.Enabled = false;
                try
                {
                    var d = new Department { DepartmentCode = _code.Text.Trim(), DepartmentName = _name.Text.Trim(), Description = _desc.Text.Trim(), IsActive = _active.Checked };
                    if (_editing == null) await _api.CreateDepartmentAsync(d);
                    else await _api.UpdateDepartmentAsync(_editing.DepartmentId, d);
                    DialogResult = DialogResult.OK;
                }
                catch (Exception ex) { Dialogs.Error(this, "Unable to save department.", ex); }
                finally { _save.Enabled = true; }
            }
        }
    }
}

