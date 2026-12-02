using System.Drawing;
using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.WinForms.Services;

namespace Polarity.WinForms.Ui
{
    public class EmployeeFormDialog : DialogBase
    {
        private readonly HrApiService _api = new();
        private readonly Employee? _editing;

        private readonly TextBox _code = UiKit.TextBox("e.g. EMP-001", 230);
        private readonly TextBox _name = UiKit.TextBox("Full name", 330);
        private readonly TextBox _phone = UiKit.TextBox("Contact number", 230);
        private readonly TextBox _email = UiKit.TextBox("Email address", 330);
        private readonly TextBox _address = UiKit.TextBox("Home address", 580);
        private readonly ComboBox _cboDept = UiKit.Combo(230);
        private readonly TextBox _position = UiKit.TextBox("e.g. Sales Associate", 330);
        private readonly ComboBox _cboStatus = UiKit.Combo(230);
        private readonly DateTimePicker _dtHired = UiKit.DatePicker(160);
        private readonly NumericUpDown _numSalary = UiKit.Number(0, 10000000m, 2, 180);
        private readonly NumericUpDown _numAllowance = UiKit.Number(0, 10000000m, 2, 180);
        private readonly NumericUpDown _numDeduction = UiKit.Number(0, 10000000m, 2, 180);
        private readonly Button _btnSave;

        private record DeptOpt(int? Id, string Name) { public override string ToString() => Name; }

        public EmployeeFormDialog(Employee? editing = null)
            : base(editing == null ? "Add Employee" : $"Edit Employee — {editing.FullName}", 650, 560)
        {
            _editing = editing;
            _cboStatus.Items.AddRange(EmploymentStatus.All);
            _cboStatus.SelectedIndex = 0;

            var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };

            var r1 = new FlowLayoutPanel { Width = 600, Height = 66, Margin = Padding.Empty, WrapContents = false };
            r1.Controls.Add(UiKit.Field("Employee ID *", _code, 230));
            r1.Controls.Add(UiKit.Field("Full Name *", _name, 330));

            var r2 = new FlowLayoutPanel { Width = 600, Height = 66, Margin = Padding.Empty, WrapContents = false };
            r2.Controls.Add(UiKit.Field("Contact Number", _phone, 230));
            r2.Controls.Add(UiKit.Field("Email Address", _email, 330));

            var r3 = new FlowLayoutPanel { Width = 600, Height = 66, Margin = Padding.Empty, WrapContents = false };
            r3.Controls.Add(UiKit.Field("Department", _cboDept, 230));
            r3.Controls.Add(UiKit.Field("Position *", _position, 330));

            var r4 = new FlowLayoutPanel { Width = 600, Height = 66, Margin = Padding.Empty, WrapContents = false };
            r4.Controls.Add(UiKit.Field("Employment Status", _cboStatus, 230));
            r4.Controls.Add(UiKit.Field("Date Hired", _dtHired, 160));

            var r5 = new FlowLayoutPanel { Width = 600, Height = 66, Margin = Padding.Empty, WrapContents = false };
            r5.Controls.Add(UiKit.Field("Basic Salary (₱)", _numSalary, 180));
            r5.Controls.Add(UiKit.Field("Default Allowance (₱)", _numAllowance, 180));
            r5.Controls.Add(UiKit.Field("Default Deduction (₱)", _numDeduction, 180));

            stack.Controls.AddRange(new Control[] { r1, r2, UiKit.Field("Address", _address, 580), r3, r4, r5 });
            Body.Controls.Add(stack);

            _btnSave = AddFooterButton("Save Employee", ButtonKind.Primary, OnSave, 145);
            AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);

            if (editing != null)
            {
                _code.Text = editing.EmployeeCode;
                _name.Text = editing.FullName;
                _phone.Text = editing.ContactNumber ?? "";
                _email.Text = editing.EmailAddress ?? "";
                _address.Text = editing.Address ?? "";
                _position.Text = editing.Position;
                _cboStatus.SelectedItem = editing.EmploymentStatus;
                _dtHired.Value = editing.DateHired.ToLocalTime();
                _numSalary.Value = Math.Min(_numSalary.Maximum, editing.BasicSalary);
                _numAllowance.Value = Math.Min(_numAllowance.Maximum, editing.DefaultAllowance);
                _numDeduction.Value = Math.Min(_numDeduction.Maximum, editing.DefaultDeduction);
            }

            Load += async (_, _) => await LoadDepartmentsAsync();
        }

        private async Task LoadDepartmentsAsync()
        {
            _cboDept.Items.Clear();
            _cboDept.Items.Add(new DeptOpt(null, "— None —"));
            int sel = 0;
            try
            {
                var depts = await _api.GetDepartmentsAsync();
                foreach (var d in depts.Where(x => x.IsActive))
                {
                    _cboDept.Items.Add(new DeptOpt(d.DepartmentId, d.DepartmentName));
                    if (_editing?.DepartmentId == d.DepartmentId) sel = _cboDept.Items.Count - 1;
                }
            }
            catch { }
            _cboDept.SelectedIndex = sel;
        }

        private async void OnSave(object? sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_code.Text) || string.IsNullOrWhiteSpace(_name.Text) || string.IsNullOrWhiteSpace(_position.Text))
            {
                Dialogs.Warn(this, "Employee ID, full name, and position are required.");
                return;
            }
            _btnSave.Enabled = false;
            try
            {
                var dept = _cboDept.SelectedItem as DeptOpt;
                var emp = new Employee
                {
                    EmployeeCode = _code.Text.Trim(),
                    FullName = _name.Text.Trim(),
                    ContactNumber = _phone.Text.Trim(),
                    EmailAddress = _email.Text.Trim(),
                    Address = _address.Text.Trim(),
                    DepartmentId = dept?.Id,
                    DepartmentName = dept?.Id != null ? dept.Name : null,
                    Position = _position.Text.Trim(),
                    EmploymentStatus = _cboStatus.SelectedItem?.ToString() ?? EmploymentStatus.Active,
                    DateHired = _dtHired.Value,
                    BasicSalary = _numSalary.Value,
                    DefaultAllowance = _numAllowance.Value,
                    DefaultDeduction = _numDeduction.Value
                };

                if (_editing == null) await _api.CreateEmployeeAsync(emp);
                else await _api.UpdateEmployeeAsync(_editing.EmployeeId, emp);
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to save employee.", ex); }
            finally { _btnSave.Enabled = true; }
        }
    }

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

