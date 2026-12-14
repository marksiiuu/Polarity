using System.Drawing;
using System.Drawing.Printing;
using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    public static class PayslipPrinter
    {
        public static void ShowPreview(IWin32Window owner, PayrollPeriod period, PayrollRecord rec)
        {
            using var doc = new PrintDocument { DocumentName = $"Payslip_{rec.EmployeeCode}_{period.PeriodCode}" };
            doc.PrintPage += (_, e) =>
            {
                var g = e.Graphics!;
                float x = e.MarginBounds.Left, y = e.MarginBounds.Top, w = e.MarginBounds.Width;
                using var fTitle = new Font("Segoe UI", 16, FontStyle.Bold);
                using var fSub = new Font("Segoe UI", 10);
                using var fBold = new Font("Segoe UI", 10, FontStyle.Bold);
                using var brush = new SolidBrush(Color.Black);
                using var pen = new Pen(Color.Gray, 1);

                g.DrawString("POLARITY ERP — EMPLOYEE PAYSLIP", fTitle, brush, x, y); y += 34;
                g.DrawString($"Pay Period: {period.PeriodCode} ({period.StartDate:yyyy-MM-dd} to {period.EndDate:yyyy-MM-dd})   |   Status: {rec.Status}", fSub, brush, x, y); y += 24;
                g.DrawLine(pen, x, y, x + w, y); y += 14;

                g.DrawString($"Employee: {rec.EmployeeName} ({rec.EmployeeCode})", fBold, brush, x, y); y += 22;
                g.DrawString($"Department: {rec.DepartmentName ?? "—"}   |   Position: {rec.Position}", fSub, brush, x, y); y += 22;
                g.DrawString($"Days Worked: {rec.DaysWorked:0.##}   |   Overtime Hours: {rec.OvertimeHours:0.##}", fSub, brush, x, y); y += 28;
                g.DrawLine(pen, x, y, x + w, y); y += 14;

                void Line(string label, decimal amount, bool bold = false)
                {
                    var f = bold ? fBold : fSub;
                    g.DrawString(label, f, brush, x, y);
                    string val = Theme.Money(amount);
                    var sz = g.MeasureString(val, f);
                    g.DrawString(val, f, brush, x + w - sz.Width, y);
                    y += 24;
                }

                Line("Basic Salary", rec.BasicSalary);
                Line("Allowances", rec.Allowances);
                Line("Overtime Pay", rec.OvertimePay);
                g.DrawLine(pen, x, y, x + w, y); y += 8;
                Line("GROSS SALARY", rec.GrossSalary, true);
                Line("Deductions", -rec.Deductions);
                g.DrawLine(pen, x, y, x + w, y); y += 8;
                Line("NET PAY", rec.NetSalary, true);
                e.HasMorePages = false;
            };

            using var dlg = new PrintPreviewDialog { Document = doc, Width = 700, Height = 600, StartPosition = FormStartPosition.CenterParent };
            dlg.ShowDialog(owner);
        }
    }

    [System.ComponentModel.DesignerCategory("Code")]
    public class PayrollPage : PageBase
    {
        private readonly PayrollApiService _api = new();
        private readonly HrApiService _hrApi = new();

        private Label _lblPeriods = null!, _lblLatestNet = null!, _lblLatestGross = null!, _lblStatus = null!;
        private ComboBox _cboPeriod = null!;
        private Button _btnApprove = null!, _btnFinalize = null!;
        private DataGridView _grid = null!;
        private GridPager _pager = null!;

        private List<PayrollPeriod> _periods = new();
        private bool _showAttendance;

        public PayrollPage()
            : base("Payroll Management", "Biweekly (14-day) payroll: compute salaries, approve, post, and print payslips.")
        {
            _btnApprove = UiKit.Button("Approve Payroll", ButtonKind.Secondary, 145, OnApprove);
            _btnFinalize = UiKit.Button("Finalize & Post", ButtonKind.Primary, 145, OnFinalize);

            AddActions(
                UiKit.Button("+ Compute Payroll", ButtonKind.Primary, 155, OnCompute),
                _btnApprove,
                _btnFinalize,
                UiKit.Button("Log Attendance", ButtonKind.Secondary, 135, OnLogAttendance),
                UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync())
            );

            SetCards(
                UiKit.SummaryCard("Payroll Periods", out _lblPeriods, out _, Theme.Info),
                UiKit.SummaryCard("Selected Gross", out _lblLatestGross, out _, Theme.Gold),
                UiKit.SummaryCard("Selected Net Pay", out _lblLatestNet, out _, Theme.Success),
                UiKit.SummaryCard("Period Status", out _lblStatus, out _, Theme.Warning)
            );

            _cboPeriod = UiKit.Combo(280);
            _cboPeriod.SelectedIndexChanged += (_, _) => RenderCurrent();

            var btnToggle = UiKit.Button("Switch to Attendance Log", ButtonKind.Secondary, 195, null);
            btnToggle.Click += async (_, _) =>
            {
                _showAttendance = !_showAttendance;
                btnToggle.Text = _showAttendance ? "Switch to Payroll Records" : "Switch to Attendance Log";
                await LoadAsync();
            };

            AddFilters(_cboPeriod, btnToggle);

            _grid = UiKit.Grid();
            _grid.CellContentClick += OnGridClick;
            SetContent(_grid);

            _pager = new GridPager(_grid);
            SetFooter(_pager);
        }

        public override async Task LoadAsync()
        {
            ShowLoading("Loading payroll…");
            try
            {
                _periods = await _api.GetPeriodsAsync();
                _lblPeriods.Text = _periods.Count.ToString("#,##0");

                _cboPeriod.SelectedIndexChanged -= OnPeriodChanged;
                _cboPeriod.Items.Clear();
                foreach (var p in _periods)
                    _cboPeriod.Items.Add($"{p.PeriodCode} ({p.StartDate:MMM dd}–{p.EndDate:MMM dd, yyyy}) — {p.Status}");
                if (_cboPeriod.Items.Count > 0) _cboPeriod.SelectedIndex = 0;
                _cboPeriod.SelectedIndexChanged += OnPeriodChanged;

                if (_showAttendance)
                {
                    ConfigureAttendanceColumns();
                    var att = await _api.GetAttendanceAsync();
                    _pager.SetRows(att.Select(a => new object[]
                    {
                        a.WorkDate.ToString("yyyy-MM-dd"), a.EmployeeName, a.Status,
                        a.HoursWorked.ToString("0.##"), a.OvertimeHours.ToString("0.##"), a.Notes ?? ""
                    }).ToList());
                    if (att.Count == 0) ShowEmpty("No attendance records logged yet."); else HideState();
                }
                else
                {
                    RenderCurrent();
                }
            }
            catch (Exception ex) { ShowError("Unable to load payroll: " + ex.Message, LoadAsync); }
        }

        private void OnPeriodChanged(object? sender, EventArgs e) => RenderCurrent();

        private void RenderCurrent()
        {
            if (_showAttendance) return;
            ConfigurePayrollColumns();

            if (_cboPeriod.SelectedIndex < 0 || _cboPeriod.SelectedIndex >= _periods.Count)
            {
                _lblLatestGross.Text = "—";
                _lblLatestNet.Text = "—";
                _lblStatus.Text = "—";
                _btnApprove.Enabled = _btnFinalize.Enabled = false;
                _pager.SetRows(new());
                ShowEmpty("No payroll periods yet. Click '+ Compute Payroll' to run your first payroll.");
                return;
            }

            var p = _periods[_cboPeriod.SelectedIndex];
            _lblLatestGross.Text = Theme.Money(p.TotalGross);
            _lblLatestNet.Text = Theme.Money(p.TotalNet);
            _lblStatus.Text = p.Status;
            _lblStatus.ForeColor = Theme.StatusColor(p.Status);

            _btnApprove.Enabled = p.Status == PayrollStatus.Computed || p.Status == PayrollStatus.Draft;
            _btnFinalize.Enabled = p.Status == PayrollStatus.Approved;

            _pager.SetRows(p.Records.Select(r => new object[]
            {
                r.EmployeeCode, r.EmployeeName, r.DepartmentName ?? "—",
                r.DaysWorked.ToString("0.##"), r.OvertimeHours.ToString("0.##"),
                Theme.Money(r.BasicSalary), Theme.Money(r.Allowances + r.OvertimePay),
                Theme.Money(r.Deductions), Theme.Money(r.GrossSalary), Theme.Money(r.NetSalary),
                "Payslip"
            }).ToList(), p.Records.Select(r => (object?)(p, r)).ToList());

            HideState();
        }

        private void ConfigurePayrollColumns()
        {
            _grid.Columns.Clear();
            _grid.Columns.Add("Code", "Emp ID");
            _grid.Columns.Add("Name", "Employee");
            _grid.Columns.Add("Dept", "Department");
            _grid.Columns.Add("Days", "Days");
            _grid.Columns.Add("OT", "OT Hrs");
            _grid.Columns.Add("Basic", "Basic");
            _grid.Columns.Add("Allow", "Allow + OT");
            _grid.Columns.Add("Ded", "Deductions");
            _grid.Columns.Add("Gross", "Gross");
            _grid.Columns.Add("Net", "Net Pay");
            _grid.Columns.Add(UiKit.GridButton("Payslip", "Payslip", 82));
        }

        private void ConfigureAttendanceColumns()
        {
            _grid.Columns.Clear();
            _grid.Columns.Add("Date", "Date");
            _grid.Columns.Add("Name", "Employee");
            _grid.Columns.Add("Status", "Status");
            _grid.Columns.Add("Hours", "Hours Worked");
            _grid.Columns.Add("OT", "Overtime Hrs");
            _grid.Columns.Add("Notes", "Notes");
        }

        private void OnGridClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Columns[e.ColumnIndex].Name != "Payslip") return;
            if (_grid.Rows[e.RowIndex].Tag is ValueTuple<PayrollPeriod, PayrollRecord> item)
                PayslipPrinter.ShowPreview(this, item.Item1, item.Item2);
        }

        private async void OnCompute(object? sender, EventArgs e)
        {
            using var dlg = new ComputePeriodDialog();
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                _showAttendance = false;
                await LoadAsync();
            }
        }

        private async void OnApprove(object? sender, EventArgs e)
        {
            if (_cboPeriod.SelectedIndex < 0 || _cboPeriod.SelectedIndex >= _periods.Count) return;
            var p = _periods[_cboPeriod.SelectedIndex];
            if (!Dialogs.Confirm(this, $"Approve payroll {p.PeriodCode} (Net: {Theme.Money(p.TotalNet)})?", "Approve Payroll")) return;
            try { await _api.ApprovePeriodAsync(p.PayrollPeriodId); await LoadAsync(); }
            catch (Exception ex) { Dialogs.Error(this, "Unable to approve payroll.", ex); }
        }

        private async void OnFinalize(object? sender, EventArgs e)
        {
            if (_cboPeriod.SelectedIndex < 0 || _cboPeriod.SelectedIndex >= _periods.Count) return;
            var p = _periods[_cboPeriod.SelectedIndex];
            if (!Dialogs.Confirm(this, $"Finalize payroll {p.PeriodCode} and post {Theme.Money(p.TotalNet)} expense to Finance?", "Finalize Payroll")) return;
            try { await _api.FinalizePeriodAsync(p.PayrollPeriodId); await LoadAsync(); }
            catch (Exception ex) { Dialogs.Error(this, "Unable to finalize payroll.", ex); }
        }

        private async void OnLogAttendance(object? sender, EventArgs e)
        {
            using var dlg = new AttendanceDialog(_hrApi, _api);
            if (dlg.ShowDialog(this) == DialogResult.OK && _showAttendance)
                await LoadAsync();
        }

        [System.ComponentModel.DesignerCategory("Code")]
        private sealed class ComputePeriodDialog : DialogBase
        {
            private readonly PayrollApiService _api = new();
            private readonly DateTimePicker _start = UiKit.DatePicker(180);
            private readonly DateTimePicker _end = UiKit.DatePicker(180);
            private readonly Button _save;

            public ComputePeriodDialog() : base("Compute Biweekly Payroll (14 Days)", 460, 285)
            {
                var monthStart = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
                _start.Value = DateTime.Today.Day <= 14 ? monthStart : monthStart.AddDays(14);
                _end.Value = _start.Value.AddDays(13);
                _end.Enabled = false;
                _start.ValueChanged += (_, _) => _end.Value = _start.Value.AddDays(13);

                var hint = UiKit.Label("Each biweekly run covers 14 calendar days (End Date auto-sets to Start + 13 days).", 9f, Theme.Muted);
                hint.MaximumSize = new Size(405, 0);
                hint.AutoSize = true;
                hint.Location = new Point(22, 6);

                var row = new FlowLayoutPanel { Location = new Point(22, 46), Width = 410, Height = 70, WrapContents = false };
                row.Controls.Add(UiKit.Field("Start Date", _start, 185));
                row.Controls.Add(UiKit.Field("End Date (14-Day Biweekly)", _end, 185));
                Body.Controls.Add(hint);
                Body.Controls.Add(row);

                _save = AddFooterButton("Compute", ButtonKind.Primary, async (s, _) =>
                {
                    if (s is Button b) b.Enabled = false;
                    try { await _api.ComputePeriodAsync(_start.Value, _end.Value); DialogResult = DialogResult.OK; }
                    catch (Exception ex) { Dialogs.Error(this, "Unable to compute payroll.", ex); }
                    finally { if (s is Button b2) b2.Enabled = true; }
                });
                AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);
            }
        }

        [System.ComponentModel.DesignerCategory("Code")]
        private sealed class AttendanceDialog : DialogBase
        {
            private readonly HrApiService _hr;
            private readonly PayrollApiService _pay;
            private readonly ComboBox _cboEmp = UiKit.Combo(400);
            private readonly DateTimePicker _dt = UiKit.DatePicker(180);
            private readonly ComboBox _cboStatus = UiKit.Combo(180);
            private readonly NumericUpDown _hours = UiKit.Number(0, 24, 2, 180);
            private readonly NumericUpDown _ot = UiKit.Number(0, 16, 2, 180);
            private readonly TextBox _notes = UiKit.TextBox("Optional notes", 400);
            private readonly Button _save;

            private record EmpOpt(int Id, string Name) { public override string ToString() => Name; }

            public AttendanceDialog(HrApiService hr, PayrollApiService pay) : base("Log Employee Attendance", 470, 410)
            {
                _hr = hr; _pay = pay;
                _hours.Value = 8;
                _cboStatus.Items.AddRange(new object[] { "Present", "Half-Day", "Absent", "Leave" });
                _cboStatus.SelectedIndex = 0;

                var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
                stack.Controls.Add(UiKit.Field("Employee *", _cboEmp, 400));
                var r1 = new FlowLayoutPanel { Width = 420, Height = 66, Margin = Padding.Empty, WrapContents = false };
                r1.Controls.Add(UiKit.Field("Work Date", _dt, 185));
                r1.Controls.Add(UiKit.Field("Status", _cboStatus, 185));
                var r2 = new FlowLayoutPanel { Width = 420, Height = 66, Margin = Padding.Empty, WrapContents = false };
                r2.Controls.Add(UiKit.Field("Hours Worked", _hours, 185));
                r2.Controls.Add(UiKit.Field("Overtime Hours", _ot, 185));
                stack.Controls.Add(r1);
                stack.Controls.Add(r2);
                stack.Controls.Add(UiKit.Field("Notes", _notes, 400));
                Body.Controls.Add(stack);

                _save = AddFooterButton("Save", ButtonKind.Primary, OnSave);
                AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);

                Load += async (_, _) =>
                {
                    var emps = await _hr.GetEmployeesAsync(activeOnly: true);
                    foreach (var emp in emps) _cboEmp.Items.Add(new EmpOpt(emp.EmployeeId, $"{emp.FullName} ({emp.EmployeeCode})"));
                    if (_cboEmp.Items.Count > 0) _cboEmp.SelectedIndex = 0;
                };
            }

            private async void OnSave(object? sender, EventArgs e)
            {
                if (_cboEmp.SelectedItem is not EmpOpt emp) { Dialogs.Warn(this, "Select an employee."); return; }
                _save.Enabled = false;
                try
                {
                    await _pay.LogAttendanceAsync(new AttendanceRecord
                    {
                        EmployeeId = emp.Id,
                        WorkDate = _dt.Value.Date,
                        Status = _cboStatus.SelectedItem?.ToString() ?? "Present",
                        HoursWorked = _hours.Value,
                        OvertimeHours = _ot.Value,
                        Notes = _notes.Text.Trim()
                    });
                    DialogResult = DialogResult.OK;
                }
                catch (Exception ex) { Dialogs.Error(this, "Unable to log attendance.", ex); }
                finally { _save.Enabled = true; }
            }
        }
    }
}

