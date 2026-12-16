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
        private readonly OperationsApiService _opsApi = new();
        private readonly Employee? _editing;

        private readonly TextBox _code = UiKit.TextBox("Auto-generated (EMP-0001)", 190);
        private readonly TextBox _name = UiKit.NameBox("Full name *", 230);
        private readonly ComboBox _cboEmpType = UiKit.Combo(160);
        private readonly TextBox _phone = UiKit.ContactBox("09XXXXXXXXX (11 digits)", 190);
        private readonly TextBox _email = UiKit.TextBox("Email address (@polarity.com)", 230);
        private readonly ComboBox _cboBranch = UiKit.Combo(160);
        private readonly TextBox _address = UiKit.TextBox("Home address", 610);
        private readonly ComboBox _cboPositionRole = UiKit.Combo(230);
        private readonly ComboBox _cboDept = UiKit.Combo(365);
        private readonly Label _lblPositionPreview = UiKit.Label("", 9, Theme.Gold, true);
        private readonly ComboBox _cboStatus = UiKit.Combo(190);
        private readonly DateTimePicker _dtHired = UiKit.DatePicker(160);
        private readonly TextBox _txtSss = UiKit.TextBox("SSS # (opt)", 140);
        private readonly TextBox _txtPh = UiKit.TextBox("PhilHealth #", 140);
        private readonly TextBox _txtPi = UiKit.TextBox("Pag-IBIG #", 140);
        private readonly TextBox _txtTin = UiKit.TextBox("TIN #", 145);
        private readonly NumericUpDown _numSalary = UiKit.Number(0, 10000000m, 2, 190);
        private readonly NumericUpDown _numAllowance = UiKit.Number(0, 10000000m, 2, 190);
        private readonly NumericUpDown _numDeduction = UiKit.Number(0, 10000000m, 2, 190);
        private readonly Button _btnSave;

        private record DeptOpt(int? Id, string Name) { public override string ToString() => Name; }
        private record BranchOpt(int? Id, string Name) { public override string ToString() => Name; }

        public EmployeeFormDialog(Employee? editing = null)
            : base(editing == null ? "Add Employee" : $"Edit Employee — {editing.FullName}", 690, 690)
        {
            _editing = editing;

            _code.ReadOnly = true;
            _code.TabStop = false;
            _code.Text = editing?.EmployeeCode ?? "Auto-generated (EMP-XXXX)";

            _cboEmpType.Items.AddRange(new object[] { "Regular", "Probationary", "Contractual", "Part-Time" });
            _cboEmpType.SelectedIndex = 0;

            _cboPositionRole.Items.AddRange(new object[] { "Administrator", "Manager", "Staff" });
            _cboPositionRole.SelectedIndex = 2; // Default Staff
            _cboPositionRole.SelectedIndexChanged += (_, _) => UpdatePositionPreview();
            _cboDept.SelectedIndexChanged += (_, _) => UpdatePositionPreview();

            _cboStatus.Items.AddRange(EmploymentStatus.All);
            _cboStatus.SelectedIndex = 0;

            var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };

            var r1 = new FlowLayoutPanel { Width = 630, Height = 64, Margin = Padding.Empty, WrapContents = false };
            r1.Controls.Add(UiKit.Field("Employee ID (Auto)", _code, 190));
            r1.Controls.Add(UiKit.Field("Full Name *", _name, 230));
            r1.Controls.Add(UiKit.Field("Emp. Type", _cboEmpType, 160));

            var r2 = new FlowLayoutPanel { Width = 630, Height = 64, Margin = Padding.Empty, WrapContents = false };
            r2.Controls.Add(UiKit.Field("Contact Number", _phone, 190));
            r2.Controls.Add(UiKit.Field("Email Address", _email, 230));
            r2.Controls.Add(UiKit.Field("Branch", _cboBranch, 160));

            var r3 = new FlowLayoutPanel { Width = 630, Height = 64, Margin = Padding.Empty, WrapContents = false };
            r3.Controls.Add(UiKit.Field("Position Category *", _cboPositionRole, 230));
            r3.Controls.Add(UiKit.Field("Department *", _cboDept, 365));

            _lblPositionPreview.Margin = new Padding(0, 0, 0, 4);

            var r4 = new FlowLayoutPanel { Width = 630, Height = 64, Margin = Padding.Empty, WrapContents = false };
            r4.Controls.Add(UiKit.Field("Employment Status", _cboStatus, 190));
            r4.Controls.Add(UiKit.Field("Date Hired", _dtHired, 160));

            var rGov = new FlowLayoutPanel { Width = 630, Height = 64, Margin = Padding.Empty, WrapContents = false };
            rGov.Controls.Add(UiKit.Field("SSS #", _txtSss, 140));
            rGov.Controls.Add(UiKit.Field("PhilHealth #", _txtPh, 140));
            rGov.Controls.Add(UiKit.Field("Pag-IBIG #", _txtPi, 140));
            rGov.Controls.Add(UiKit.Field("TIN #", _txtTin, 145));

            var r5 = new FlowLayoutPanel { Width = 630, Height = 64, Margin = Padding.Empty, WrapContents = false };
            r5.Controls.Add(UiKit.Field("Basic Salary (₱) *", _numSalary, 190));
            r5.Controls.Add(UiKit.Field("Allowances (₱)", _numAllowance, 190));
            r5.Controls.Add(UiKit.Field("Deductions (₱)", _numDeduction, 190));

            stack.Controls.AddRange(new Control[]
            {
                r1, r2, UiKit.Field("Address", _address, 610), r3, _lblPositionPreview, r4, rGov, r5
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
                if (!string.IsNullOrWhiteSpace(editing.EmploymentType) && _cboEmpType.Items.Contains(editing.EmploymentType))
                    _cboEmpType.SelectedItem = editing.EmploymentType;
                _txtSss.Text = editing.SssNumber ?? "";
                _txtPh.Text = editing.PhilHealthNumber ?? "";
                _txtPi.Text = editing.PagIbigNumber ?? "";
                _txtTin.Text = editing.TinNumber ?? "";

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
            _cboBranch.Items.Clear();
            _cboBranch.Items.Add(new BranchOpt(null, "Main / Head Office"));
            int sel = 0;
            int selBr = 0;
            try
            {
                var deptsTask = _api.GetDepartmentsAsync();
                var defaultsTask = _editing == null ? _api.GetCompensationDefaultsAsync() : Task.FromResult<CompensationSetting?>(null);
                var brTask = Session.IsModuleEnabled(ErpModules.Branches) ? _opsApi.GetBranchesAsync() : Task.FromResult(new List<Branch>());
                await Task.WhenAll(deptsTask, defaultsTask, brTask);

                foreach (var d in deptsTask.Result.Where(x => x.IsActive))
                {
                    _cboDept.Items.Add(new DeptOpt(d.DepartmentId, d.DepartmentName));
                    if (_editing?.DepartmentId == d.DepartmentId) sel = _cboDept.Items.Count - 1;
                }
                foreach (var br in brTask.Result.Where(x => x.IsActive))
                {
                    _cboBranch.Items.Add(new BranchOpt(br.BranchId, br.BranchName));
                    if (_editing?.BranchId == br.BranchId || (_editing == null && Session.ActiveBranchId == br.BranchId))
                        selBr = _cboBranch.Items.Count - 1;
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
            _cboBranch.SelectedIndex = selBr;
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
            if (!UiKit.IsValidPersonName(_name.Text))
            {
                Dialogs.Warn(this, "Full name is required and must contain letters only (no numbers).");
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
            var branch = _cboBranch.SelectedItem as BranchOpt;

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
                    BranchId = branch?.Id,
                    BranchName = branch?.Id != null ? branch.Name : null,
                    Position = formattedPosition,
                    EmploymentType = _cboEmpType.SelectedItem?.ToString() ?? "Regular",
                    EmploymentStatus = _cboStatus.SelectedItem?.ToString() ?? EmploymentStatus.Active,
                    DateHired = _dtHired.Value,
                    SssNumber = _txtSss.Text.Trim(),
                    PhilHealthNumber = _txtPh.Text.Trim(),
                    PagIbigNumber = _txtPi.Text.Trim(),
                    TinNumber = _txtTin.Text.Trim(),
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

        public EmployeeProfileDialog(Employee emp) : base($"Employee Profile — {emp.FullName}", 1060, 620)
        {
            bool showConfidential = Session.IsAdminOrAbove || Session.IsInRole(AppRoles.Manager);
            string compLine = showConfidential
                ? $"Basic Salary: {Theme.Money(emp.BasicSalary)}  |  Allowance: {Theme.Money(emp.DefaultAllowance)}  |  Deduction: {Theme.Money(emp.DefaultDeduction)}  |  SSS: {emp.SssNumber ?? "—"}  |  TIN: {emp.TinNumber ?? "—"}"
                : "Compensation & statutory IDs restricted to HR Managers / Administrators.";
            string sepLine = emp.SeparationDate.HasValue
                ? $"\nSeparated: {emp.SeparationDate.Value.ToLocalTime():yyyy-MM-dd}  |  Reason: {emp.TerminationReason ?? "—"}"
                : "";

            var meta = UiKit.Label(
                $"ID: {emp.EmployeeCode}  |  Name: {emp.FullName}  |  Type: {emp.EmploymentType}  |  Status: {emp.EmploymentStatus}\n" +
                $"Branch: {emp.BranchName ?? "Head Office"}  |  Dept: {emp.DepartmentName ?? "—"}  |  Position: {emp.Position}  |  Hired: {emp.DateHired.ToLocalTime():yyyy-MM-dd}\n" +
                $"Contact: {emp.ContactNumber ?? "—"}  |  Email: {emp.EmailAddress ?? "—"}  |  Recorded By: {emp.RecordedBy ?? "System"}\n" +
                compLine + sepLine,
                9.2f, Theme.Text);
            meta.UseMnemonic = false;
            meta.AutoSize = true;
            meta.Margin = Padding.Empty;

            var infoBox = new Panel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BackColor = Theme.CardAlt,
                Padding = new Padding(14, 12, 14, 12),
                Margin = new Padding(0, 0, 0, 14)
            };
            meta.Location = new Point(14, 12);
            infoBox.Controls.Add(meta);

            _grid = UiKit.Grid();
            _grid.Margin = Padding.Empty;
            _grid.ColumnHeadersHeight = 44;
            _grid.Columns.Add("Date", "Date");
            _grid.Columns.Add("Event", "Event");
            _grid.Columns.Add("From", "Previous Role");
            _grid.Columns.Add("To", "Updated Role");
            _grid.Columns.Add("Branch", "Branch");
            _grid.Columns.Add("Salary", "Salary");
            _grid.Columns.Add("Reason", "Reason / Notes");
            _grid.Columns.Add("By", "Processed By");
            UiKit.ConfigureAuditGrid(_grid,
                ("Date", 108f, 122, false),
                ("Event", 85f, 88, false),
                ("From", 125f, 118, true),
                ("To", 145f, 130, true),
                ("Branch", 110f, 112, true),
                ("Salary", 98f, 102, true),
                ("Reason", 135f, 125, true),
                ("By", 120f, 118, true));
            UiKit.EnableRowDetailPreview(_grid, "Employment History Entry");

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = Theme.Navy,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.Controls.Add(infoBox, 0, 0);
            layout.Controls.Add(_grid, 0, 1);
            layout.SizeChanged += (_, _) => meta.MaximumSize = new Size(Math.Max(500, layout.ClientSize.Width - 36), 0);
            Body.Controls.Add(layout);

            AddFooterButton("Close", ButtonKind.Secondary, (_, _) => Close());
            Load += async (_, _) =>
            {
                try
                {
                    var hist = await _api.GetEmployeeHistoryAsync(emp.EmployeeId);
                    foreach (var h in hist)
                    {
                        string prev = string.IsNullOrWhiteSpace(h.PreviousPosition) ? "—" : $"{h.PreviousPosition} ({h.PreviousDepartmentName ?? "—"})";
                        string next = $"{h.Position ?? "—"} ({h.DepartmentName ?? "—"})";
                        string salStr = !showConfidential ? "Restricted"
                            : h.PreviousBasicSalary.HasValue && h.BasicSalary.HasValue && h.PreviousBasicSalary != h.BasicSalary
                                ? $"{Theme.Money(h.PreviousBasicSalary.Value)} -> {Theme.Money(h.BasicSalary.Value)}"
                                : (h.BasicSalary.HasValue ? Theme.Money(h.BasicSalary.Value) : "—");
                        string reason = !string.IsNullOrWhiteSpace(h.TerminationReason)
                            ? $"{h.TerminationReason}: {h.Explanation}"
                            : (h.Notes ?? "—");
                        string actorStr = string.IsNullOrWhiteSpace(h.ApprovedBy)
                            ? (h.ProcessedBy ?? h.RecordedBy ?? "")
                            : $"{h.ProcessedBy ?? h.RecordedBy} (Appr: {h.ApprovedBy})";
                        _grid.Rows.Add(
                            h.EventDate.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                            h.EventType, prev, next, h.BranchName ?? "—", salStr, reason, actorStr);
                    }
                }
                catch (Exception ex) { Dialogs.Error(this, "Unable to load employment history.", ex); }
            };
        }
    }

    [System.ComponentModel.DesignerCategory("Code")]
    public class TerminateEmployeeDialog : DialogBase
    {
        private readonly HrApiService _api = new();
        private readonly Employee _emp;
        private readonly ComboBox _cboType = UiKit.Combo(190);
        private readonly DateTimePicker _dtSep = UiKit.DatePicker(190);
        private readonly TextBox _txtReason = UiKit.TextBox("e.g. Voluntary Resignation / Contract End / Misconduct", 410);
        private readonly TextBox _txtExplanation = UiKit.TextBox("Detailed HR explanation & exit notes *", 410);
        private readonly TextBox _txtDoc = UiKit.TextBox("Supporting clearance / memo filename (optional)", 195);
        private readonly TextBox _txtApprovedBy = UiKit.TextBox("Approving officer", 195);

        public TerminateEmployeeDialog(Employee emp)
            : base($"Record Separation / Termination — {emp.FullName}", 480, 480)
        {
            _emp = emp;
            _cboType.Items.AddRange(new object[] { "Termination", "Resignation" });
            _cboType.SelectedIndex = 0;
            _txtApprovedBy.Text = Session.Current.FullName;

            var note = UiKit.Label($"Historical employment & payroll records for {emp.EmployeeCode} are preserved permanently (never deleted). Linked system login is disabled automatically.", 8.5f, Theme.Gold);
            note.MaximumSize = new Size(420, 0);
            note.AutoSize = true;

            var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            stack.Controls.Add(note);
            var r1 = new FlowLayoutPanel { Width = 430, Height = 64, Margin = Padding.Empty, WrapContents = false };
            r1.Controls.Add(UiKit.Field("Separation Type *", _cboType, 190));
            r1.Controls.Add(UiKit.Field("Effective Date *", _dtSep, 190));
            stack.Controls.Add(r1);
            stack.Controls.Add(UiKit.Field("Reason Category *", _txtReason, 410));
            stack.Controls.Add(UiKit.Field("Detailed Explanation *", _txtExplanation, 410));

            var r2 = new FlowLayoutPanel { Width = 430, Height = 64, Margin = Padding.Empty, WrapContents = false };
            r2.Controls.Add(UiKit.Field("Supporting Doc Ref", _txtDoc, 195));
            r2.Controls.Add(UiKit.Field("Approved By", _txtApprovedBy, 195));
            stack.Controls.Add(r2);
            Body.Controls.Add(stack);

            AddFooterButton("Confirm Separation", ButtonKind.Danger, OnSave, 165);
            AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);
        }

        private async void OnSave(object? sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_txtReason.Text) || string.IsNullOrWhiteSpace(_txtExplanation.Text))
            {
                Dialogs.Warn(this, "Reason and detailed explanation are required.");
                return;
            }
            if (!Dialogs.Confirm(this, $"Mark '{_emp.FullName}' ({_emp.EmployeeCode}) as Terminated / Separated?\n\nTheir record & history will remain archived in the system.", "Confirm Employee Separation", true))
                return;

            if (sender is Button b) b.Enabled = false;
            try
            {
                await _api.TerminateEmployeeAsync(
                    _emp.EmployeeId,
                    _cboType.SelectedItem?.ToString() ?? "Termination",
                    _dtSep.Value.Date,
                    _txtReason.Text.Trim(),
                    _txtExplanation.Text.Trim(),
                    _txtApprovedBy.Text.Trim(),
                    _txtDoc.Text.Trim());
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to record separation.", ex); }
            finally { if (sender is Button b2) b2.Enabled = true; }
        }
    }
}
