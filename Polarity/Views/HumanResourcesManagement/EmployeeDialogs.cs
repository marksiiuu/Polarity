using System.Drawing;
using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    [System.ComponentModel.DesignerCategory("Code")]
    public class EmployeeFormDialog : DialogBase
    {
        private readonly HrApiService _api = new();
        private readonly Employee? _editing;

        private readonly TextBox _code = UiKit.TextBox("Auto-generated (EMP-0001)", 230);
        private readonly TextBox _name = UiKit.TextBox("Full name *", 330);
        private readonly TextBox _phone = UiKit.ContactBox("09XXXXXXXXX (11 digits)", 230);
        private readonly TextBox _email = UiKit.TextBox("Email address", 330);
        private readonly TextBox _address = UiKit.TextBox("Home address", 580);
        private readonly ComboBox _cboPositionRole = UiKit.Combo(230);
        private readonly ComboBox _cboDept = UiKit.Combo(330);
        private readonly Label _lblPositionPreview = UiKit.Label("", 9, Theme.Gold, true);
        private readonly ComboBox _cboStatus = UiKit.Combo(230);
        private readonly DateTimePicker _dtHired = UiKit.DatePicker(160);
        private readonly NumericUpDown _numSalary = UiKit.Number(0, 10000000m, 2, 180);
        private readonly NumericUpDown _numAllowance = UiKit.Number(0, 10000000m, 2, 180);
        private readonly NumericUpDown _numDeduction = UiKit.Number(0, 10000000m, 2, 180);
        private readonly Button _btnSave;

        private record DeptOpt(int? Id, string Name) { public override string ToString() => Name; }

        public EmployeeFormDialog(Employee? editing = null)
            : base(editing == null ? "Add Employee" : $"Edit Employee — {editing.FullName}", 660, 600)
        {
            _editing = editing;

            _code.ReadOnly = true;
            _code.TabStop = false;
            _code.Text = editing?.EmployeeCode ?? "Auto-generated (EMP-XXXX)";

            _cboPositionRole.Items.AddRange(new object[] { "Administrator", "Manager", "Staff" });
            _cboPositionRole.SelectedIndex = 2; // Default Staff
            _cboPositionRole.SelectedIndexChanged += (_, _) => UpdatePositionPreview();
            _cboDept.SelectedIndexChanged += (_, _) => UpdatePositionPreview();

            _cboStatus.Items.AddRange(EmploymentStatus.All);
            _cboStatus.SelectedIndex = 0;

            var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };

            var r1 = new FlowLayoutPanel { Width = 600, Height = 66, Margin = Padding.Empty, WrapContents = false };
            r1.Controls.Add(UiKit.Field("Employee ID (Auto)", _code, 230));
            r1.Controls.Add(UiKit.Field("Full Name *", _name, 330));

            var r2 = new FlowLayoutPanel { Width = 600, Height = 66, Margin = Padding.Empty, WrapContents = false };
            r2.Controls.Add(UiKit.Field("Contact Number", _phone, 230));
            r2.Controls.Add(UiKit.Field("Email Address", _email, 330));

            var r3 = new FlowLayoutPanel { Width = 600, Height = 66, Margin = Padding.Empty, WrapContents = false };
            r3.Controls.Add(UiKit.Field("Position Category *", _cboPositionRole, 230));
            r3.Controls.Add(UiKit.Field("Department *", _cboDept, 330));

            _lblPositionPreview.Margin = new Padding(0, 0, 0, 6);

            var r4 = new FlowLayoutPanel { Width = 600, Height = 66, Margin = Padding.Empty, WrapContents = false };
            r4.Controls.Add(UiKit.Field("Employment Status", _cboStatus, 230));
            r4.Controls.Add(UiKit.Field("Date Hired", _dtHired, 160));

            var r5 = new FlowLayoutPanel { Width = 600, Height = 66, Margin = Padding.Empty, WrapContents = false };
            r5.Controls.Add(UiKit.Field("Basic Salary (₱) *", _numSalary, 180));
            r5.Controls.Add(UiKit.Field("Allowances (₱)", _numAllowance, 180));
            r5.Controls.Add(UiKit.Field("Deductions (₱)", _numDeduction, 180));

            stack.Controls.AddRange(new Control[]
            {
                r1, r2, UiKit.Field("Address", _address, 580), r3, _lblPositionPreview, r4, r5
            });
            Body.Controls.Add(stack);

            _btnSave = AddFooterButton("Save Employee", ButtonKind.Primary, OnSave, 145);
            AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);

            if (editing != null)
            {
                _name.Text = editing.FullName;
                _phone.Text = editing.ContactNumber ?? "";
                _email.Text = editing.EmailAddress ?? "";
                _address.Text = editing.Address ?? "";

                if (editing.Position.StartsWith("Administrator", StringComparison.OrdinalIgnoreCase))
                    _cboPositionRole.SelectedIndex = 0;
                else if (editing.Position.StartsWith("Manager", StringComparison.OrdinalIgnoreCase))
                    _cboPositionRole.SelectedIndex = 1;
                else
                    _cboPositionRole.SelectedIndex = 2;

                _cboStatus.SelectedItem = editing.EmploymentStatus;
                _dtHired.Value = editing.DateHired.ToLocalTime();
                _numSalary.Value = Math.Min(_numSalary.Maximum, editing.BasicSalary);
                _numAllowance.Value = Math.Min(_numAllowance.Maximum, editing.DefaultAllowance);
                _numDeduction.Value = Math.Min(_numDeduction.Maximum, editing.DefaultDeduction);
            }

            Load += async (_, _) => await LoadLookupsAsync();
        }

        private async Task LoadLookupsAsync()
        {
            _cboDept.Items.Clear();
            _cboDept.Items.Add(new DeptOpt(null, "— Select Department —"));
            int sel = 0;
            try
            {
                var deptsTask = _api.GetDepartmentsAsync();
                var defaultsTask = _editing == null ? _api.GetCompensationDefaultsAsync() : Task.FromResult<CompensationSetting?>(null);
                await Task.WhenAll(deptsTask, defaultsTask);

                foreach (var d in deptsTask.Result.Where(x => x.IsActive))
                {
                    _cboDept.Items.Add(new DeptOpt(d.DepartmentId, d.DepartmentName));
                    if (_editing?.DepartmentId == d.DepartmentId) sel = _cboDept.Items.Count - 1;
                }

                if (_editing == null && defaultsTask.Result != null)
                {
                    _numSalary.Value = Math.Min(_numSalary.Maximum, defaultsTask.Result.DefaultBasicSalary);
                    _numAllowance.Value = Math.Min(_numAllowance.Maximum, defaultsTask.Result.DefaultAllowance);
                    _numDeduction.Value = Math.Min(_numDeduction.Maximum, defaultsTask.Result.DefaultDeduction);
                }
            }
            catch { }
            _cboDept.SelectedIndex = sel;
            UpdatePositionPreview();
        }

        private void UpdatePositionPreview()
        {
            string role = _cboPositionRole.SelectedItem?.ToString() ?? "Staff";
            var dept = _cboDept.SelectedItem as DeptOpt;
            if (role == "Administrator")
                _lblPositionPreview.Text = dept?.Id != null
                    ? $"Assigned Position: Administrator – {dept.Name}"
                    : "Assigned Position: Administrator (Department optional)";
            else
                _lblPositionPreview.Text = dept?.Id != null
                    ? $"Assigned Position: {role} – {dept.Name}"
                    : $"Assigned Position: {role} (Department selection required)";
        }

        private async void OnSave(object? sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_name.Text))
            {
                Dialogs.Warn(this, "Full name is required.");
                return;
            }
            if (!UiKit.IsValidContact(_phone.Text))
            {
                Dialogs.Warn(this, "Contact number must be exactly 11 digits (numbers only).");
                return;
            }

            string role = _cboPositionRole.SelectedItem?.ToString() ?? "Staff";
            var dept = _cboDept.SelectedItem as DeptOpt;
            bool requiresDept = role == "Manager" || role == "Staff";
            if (requiresDept && (dept == null || !dept.Id.HasValue))
            {
                Dialogs.Warn(this, $"Department assignment is required for {role} positions.");
                return;
            }

            if (_numSalary.Value <= 0)
            {
                Dialogs.Warn(this, "Basic salary must be greater than zero.");
                return;
            }

            string formattedPosition = dept?.Id != null ? $"{role} – {dept.Name}" : role;

            _btnSave.Enabled = false;
            try
            {
                var emp = new Employee
                {
                    EmployeeCode = _editing == null ? "AUTO" : _code.Text.Trim(),
                    FullName = _name.Text.Trim(),
                    ContactNumber = _phone.Text.Trim(),
                    EmailAddress = _email.Text.Trim(),
                    Address = _address.Text.Trim(),
                    DepartmentId = dept?.Id,
                    DepartmentName = dept?.Id != null ? dept.Name : null,
                    Position = formattedPosition,
                    EmploymentStatus = _cboStatus.SelectedItem?.ToString() ?? EmploymentStatus.Active,
                    DateHired = _dtHired.Value,
                    BasicSalary = _numSalary.Value,
                    DefaultAllowance = _numAllowance.Value,
                    DefaultDeduction = _numDeduction.Value
                };

                if (_editing == null)
                {
                    var created = await _api.CreateEmployeeAsync(emp);
                    Dialogs.Info(this, $"Employee registered with ID: {created.EmployeeCode}");
                }
                else
                {
                    await _api.UpdateEmployeeAsync(_editing.EmployeeId, emp);
                }
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to save employee.", ex); }
            finally { _btnSave.Enabled = true; }
        }
    }

    [System.ComponentModel.DesignerCategory("Code")]
    public class CompensationDefaultsDialog : DialogBase
    {
        private readonly HrApiService _api = new();
        private readonly NumericUpDown _basic = UiKit.Number(1, 10000000m, 2, 190);
        private readonly NumericUpDown _allow = UiKit.Number(0, 10000000m, 2, 190);
        private readonly NumericUpDown _ded = UiKit.Number(0, 10000000m, 2, 190);
        private readonly NumericUpDown _tax = UiKit.Number(0, 100m, 2, 190);
        private readonly Button _save;

        public CompensationDefaultsDialog() : base("Configurable Compensation & Tax Defaults", 470, 340)
        {
            var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            var r1 = new FlowLayoutPanel { Width = 420, Height = 66, Margin = Padding.Empty, WrapContents = false };
            r1.Controls.Add(UiKit.Field("Default Basic Salary (₱)", _basic, 190));
            r1.Controls.Add(UiKit.Field("Default Allowance (₱)", _allow, 190));
            var r2 = new FlowLayoutPanel { Width = 420, Height = 66, Margin = Padding.Empty, WrapContents = false };
            r2.Controls.Add(UiKit.Field("Default Deduction (₱)", _ded, 190));
            r2.Controls.Add(UiKit.Field("Corporate Tax Rate (%)", _tax, 190));
            stack.Controls.Add(r1);
            stack.Controls.Add(r2);
            Body.Controls.Add(stack);

            _save = AddFooterButton("Save Defaults", ButtonKind.Primary, OnSave, 140);
            AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);

            Load += async (_, _) =>
            {
                try
                {
                    var s = await _api.GetCompensationDefaultsAsync();
                    _basic.Value = Math.Max(1, s.DefaultBasicSalary);
                    _allow.Value = s.DefaultAllowance;
                    _ded.Value = s.DefaultDeduction;
                    _tax.Value = s.CorporateTaxRatePercent;
                }
                catch { }
            };
        }

        private async void OnSave(object? sender, EventArgs e)
        {
            _save.Enabled = false;
            try
            {
                await _api.UpdateCompensationDefaultsAsync(new CompensationSetting
                {
                    DefaultBasicSalary = _basic.Value,
                    DefaultAllowance = _allow.Value,
                    DefaultDeduction = _ded.Value,
                    CorporateTaxRatePercent = _tax.Value
                });
                Dialogs.Info(this, "Compensation & tax defaults updated.");
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to save defaults.", ex); }
            finally { _save.Enabled = true; }
        }
    }

    [System.ComponentModel.DesignerCategory("Code")]
    public class EmployeeProfileDialog : DialogBase
    {
        private readonly HrApiService _api = new();
        private readonly DataGridView _grid;

        public EmployeeProfileDialog(Employee emp) : base($"Employee Profile — {emp.FullName}", 720, 520)
        {
            var meta = UiKit.Label(
                $"ID: {emp.EmployeeCode}   |   Name: {emp.FullName}   |   Status: {emp.EmploymentStatus}\n" +
                $"Department: {emp.DepartmentName ?? "—"}   |   Position: {emp.Position}   |   Hired: {emp.DateHired.ToLocalTime():yyyy-MM-dd}\n" +
                $"Contact: {emp.ContactNumber ?? "—"}   |   Email: {emp.EmailAddress ?? "—"}   |   Address: {emp.Address ?? "—"}\n" +
                $"Basic Salary: {Theme.Money(emp.BasicSalary)}   |   Allowance: {Theme.Money(emp.DefaultAllowance)}   |   Deduction: {Theme.Money(emp.DefaultDeduction)}",
                9.5f, Theme.Muted);
            meta.Dock = DockStyle.Top;
            meta.Height = 92;

            _grid = UiKit.Grid();
            _grid.Columns.Add("Date", "Date");
            _grid.Columns.Add("Event", "Event");
            _grid.Columns.Add("Dept", "Department");
            _grid.Columns.Add("Pos", "Position");
            _grid.Columns.Add("Salary", "Salary");
            _grid.Columns.Add("By", "Recorded By");

            Body.Controls.Add(_grid);
            Body.Controls.Add(meta);

            AddFooterButton("Close", ButtonKind.Secondary, (_, _) => Close());
            Load += async (_, _) =>
            {
                try
                {
                    var hist = await _api.GetEmployeeHistoryAsync(emp.EmployeeId);
                    foreach (var h in hist)
                    {
                        _grid.Rows.Add(
                            h.EventDate.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                            h.EventType, h.DepartmentName ?? "—", h.Position ?? "—",
                            h.BasicSalary.HasValue ? Theme.Money(h.BasicSalary.Value) : "—",
                            h.RecordedBy ?? "");
                    }
                }
                catch (Exception ex) { Dialogs.Error(this, "Unable to load employment history.", ex); }
            };
        }
    }
}
