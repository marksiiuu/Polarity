using System.Drawing;
using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    [System.ComponentModel.DesignerCategory("Code")]
    public class LeaveAttendancePage : PageBase
    {
        private readonly HrApiService _api = new();
        private Label _lblPresentToday = null!, _lblAbsentToday = null!, _lblPendingLeaves = null!, _lblApprovedLeaves = null!;
        private ComboBox _cboView = null!, _cboStatus = null!;
        private TextBox _txtSearch = null!;
        private DateTimePicker _dtFrom = null!, _dtTo = null!;
        private DataGridView _leaveGrid = null!, _attGrid = null!;
        private GridPager _leavePager = null!, _attPager = null!;
        private Panel _gridHost = null!, _footerHost = null!;

        private List<LeaveRequest> _leaves = new();
        private List<AttendanceRecord> _attendance = new();
        private List<Employee> _employees = new();

        internal static string FormatLeaveDates(DateTime start, DateTime end) =>
            start.Date == end.Date
                ? $"{start:MMM dd, yyyy}"
                : start.Year == end.Year && start.Month == end.Month
                    ? $"{start:MMM dd} – {end:dd, yyyy}"
                    : $"{start:MMM dd} – {end:MMM dd, yyyy}";

        public LeaveAttendancePage()
            : base("Leave & Attendance", "Manage employee leave requests, approvals, and daily attendance logs.")
        {
            AddActions(
                UiKit.Button("+ Leave", ButtonKind.Primary, 120, OnRequestLeave),
                UiKit.Button("+ Log Attendance", ButtonKind.Secondary, 145, OnLogAttendance),
                UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync())
            );

            SetCards(
                UiKit.SummaryCard("Present Today", out _lblPresentToday, out _, Theme.Success),
                UiKit.SummaryCard("Absent / On Leave Today", out _lblAbsentToday, out _, Theme.Warning),
                UiKit.SummaryCard("Pending Leaves", out _lblPendingLeaves, out _, Theme.Info),
                UiKit.SummaryCard("Approved Leaves", out _lblApprovedLeaves, out _, Theme.Gold)
            );

            _cboView = UiKit.Combo(175);
            _cboView.Items.AddRange(new object[] { "Leave Requests", "Attendance Log" });
            _cboView.SelectedIndex = 0;
            _cboView.SelectedIndexChanged += (_, _) => SwitchView();

            _cboStatus = UiKit.Combo(165);
            _cboStatus.Items.AddRange(new object[] { "All Statuses", LeaveStatus.Pending, LeaveStatus.Approved, LeaveStatus.Rejected, LeaveStatus.Returned });
            _cboStatus.SelectedIndex = 0;
            _cboStatus.SelectedIndexChanged += (_, _) => ApplyFilter();

            _txtSearch = UiKit.SearchBox("Search employee, department, or type…", 240);
            _txtSearch.TextChanged += (_, _) => ApplyFilter();

            _dtFrom = new DateTimePicker
            {
                Format = DateTimePickerFormat.Short,
                Width = 115,
                Value = DateTime.Today.AddDays(-30),
                Visible = false
            };
            _dtTo = new DateTimePicker
            {
                Format = DateTimePickerFormat.Short,
                Width = 115,
                Value = DateTime.Today,
                Visible = false
            };
            _dtFrom.ValueChanged += async (_, _) => { if (_cboView.SelectedIndex == 1) await LoadAsync(); };
            _dtTo.ValueChanged += async (_, _) => { if (_cboView.SelectedIndex == 1) await LoadAsync(); };

            AddFilters(
                _cboView, _cboStatus, _txtSearch,
                UiKit.FilterLabel("From:", _dtFrom), _dtFrom,
                UiKit.FilterLabel("To:", _dtTo), _dtTo);

            _leaveGrid = UiKit.Grid();
            _leaveGrid.Columns.Add("Employee", "Employee");
            _leaveGrid.Columns.Add("Department", "Department");
            _leaveGrid.Columns.Add("LeaveType", "Leave Type");
            _leaveGrid.Columns.Add("Dates", "Dates");
            _leaveGrid.Columns.Add("Days", "Days");
            _leaveGrid.Columns.Add("Reason", "Reason");
            _leaveGrid.Columns.Add("Status", "Status");
            _leaveGrid.Columns.Add(UiKit.GridButton("Details", "Details", 82));
            var btnApprove = UiKit.GridButton("Approve", "", 88);
            btnApprove.DefaultCellStyle.ForeColor = Theme.Success;
            btnApprove.DefaultCellStyle.SelectionForeColor = Theme.Success;
            var btnReject = UiKit.GridButton("Reject", "", 80);
            btnReject.DefaultCellStyle.ForeColor = Theme.Danger;
            btnReject.DefaultCellStyle.SelectionForeColor = Theme.Danger;
            _leaveGrid.Columns.Add(btnApprove);
            _leaveGrid.Columns.Add(btnReject);
            UiKit.ColorStatusColumn(_leaveGrid, "Status");
            _leaveGrid.CellContentClick += OnLeaveGridClick;
            _leaveGrid.CellDoubleClick += (_, ev) =>
            {
                if (ev.RowIndex >= 0 && _leaveGrid.Rows[ev.RowIndex].Tag is LeaveRequest l)
                    OpenLeaveDetails(l);
            };
            _leavePager = new GridPager(_leaveGrid);

            _attGrid = UiKit.Grid();
            _attGrid.Columns.Add("WorkDate", "Date");
            _attGrid.Columns.Add("Employee", "Employee");
            _attGrid.Columns.Add("TimeIn", "Time In");
            _attGrid.Columns.Add("TimeOut", "Time Out");
            _attGrid.Columns.Add("Status", "Status");
            _attGrid.Columns.Add("Hours", "Hours");
            _attGrid.Columns.Add("Overtime", "Overtime");
            _attGrid.Columns.Add("Notes", "Notes");
            UiKit.ColorStatusColumn(_attGrid, "Status");
            _attPager = new GridPager(_attGrid);

            _gridHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Navy };
            _gridHost.Controls.Add(_leaveGrid);
            _gridHost.Controls.Add(_attGrid);
            _attGrid.Visible = false;
            SetContent(_gridHost);

            _footerHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Navy, Height = 36 };
            _footerHost.Controls.Add(_leavePager);
            _footerHost.Controls.Add(_attPager);
            _attPager.Visible = false;
            SetFooter(_footerHost);
        }

        private void SwitchView()
        {
            bool isLeave = _cboView.SelectedIndex == 0;
            _leaveGrid.Visible = isLeave;
            _leavePager.Visible = isLeave;
            _attGrid.Visible = !isLeave;
            _attPager.Visible = !isLeave;
            _cboStatus.Visible = isLeave;
            _dtFrom.Visible = !isLeave;
            _dtTo.Visible = !isLeave;
            ApplyFilter();
        }

        public override async Task LoadAsync()
        {
            ShowLoading("Loading leave and attendance records…");
            try
            {
                var leavesTask = _api.GetLeaveRequestsAsync();
                var attTask = _api.GetHrAttendanceAsync(_dtFrom.Value.Date, _dtTo.Value.Date);
                var empTask = _api.GetEmployeesAsync(activeOnly: true);
                await Task.WhenAll(leavesTask, attTask, empTask);

                _leaves = leavesTask.Result;
                _attendance = attTask.Result;
                _employees = empTask.Result;

                var today = DateTime.Today;
                int presentToday = _attendance.Count(a => a.WorkDate.Date == today && (a.Status == "Present" || a.Status == "Half-Day"));
                int absentToday = _attendance.Count(a => a.WorkDate.Date == today && (a.Status == "Absent" || a.Status == "On Leave"));

                _lblPresentToday.Text = presentToday.ToString("#,##0");
                _lblAbsentToday.Text = absentToday.ToString("#,##0");
                _lblPendingLeaves.Text = _leaves.Count(l => l.Status == LeaveStatus.Pending).ToString("#,##0");
                _lblApprovedLeaves.Text = _leaves.Count(l => l.Status == LeaveStatus.Approved).ToString("#,##0");

                ApplyFilter();
                HideState();
            }
            catch (Exception ex)
            {
                ShowError("Failed to load leave & attendance: " + ex.Message, LoadAsync);
            }
        }

        private void ApplyFilter()
        {
            string q = _txtSearch.Text.Trim().ToLowerInvariant();
            string status = _cboStatus.SelectedIndex > 0 ? _cboStatus.SelectedItem?.ToString() ?? "" : "";

            var filteredLeaves = _leaves.Where(l =>
                (string.IsNullOrEmpty(status) || l.Status == status) &&
                (string.IsNullOrEmpty(q) ||
                 l.EmployeeName.ToLowerInvariant().Contains(q) ||
                 (l.DepartmentName ?? "").ToLowerInvariant().Contains(q) ||
                 l.LeaveType.ToLowerInvariant().Contains(q)))
                .ToList();

            var leaveRows = filteredLeaves.Select(l => new object[]
            {
                l.EmployeeName,
                l.DepartmentName ?? "—",
                l.LeaveType,
                FormatLeaveDates(l.StartDate, l.EndDate),
                l.DaysCount.ToString("0.#"),
                l.Reason,
                l.Status,
                "Details",
                (l.Status == LeaveStatus.Pending || l.Status == LeaveStatus.Returned) ? "Approve" : "—",
                (l.Status == LeaveStatus.Pending || l.Status == LeaveStatus.Returned) ? "Reject" : "—"
            }).ToList();
            _leavePager.SetRows(leaveRows, filteredLeaves.Select(l => (object?)l).ToList());

            var filteredAtt = _attendance.Where(a =>
                string.IsNullOrEmpty(q) ||
                a.EmployeeName.ToLowerInvariant().Contains(q) ||
                a.Status.ToLowerInvariant().Contains(q))
                .ToList();

            var attRows = filteredAtt.Select(a => new object[]
            {
                a.WorkDate.ToString("yyyy-MM-dd"),
                a.EmployeeName,
                a.TimeIn?.ToLocalTime().ToString("hh:mm tt") ?? "—",
                a.TimeOut?.ToLocalTime().ToString("hh:mm tt") ?? "—",
                a.Status,
                a.HoursWorked.ToString("0.##"),
                a.OvertimeHours.ToString("0.##"),
                a.Notes ?? "—"
            }).ToList();
            _attPager.SetRows(attRows, filteredAtt.Select(a => (object?)a).ToList());
        }

        private void OpenLeaveDetails(LeaveRequest leave)
        {
            using var dlg = new LeaveRequestDetailDialog(leave);
            dlg.ShowDialog(this);
        }

        private async void OnLeaveGridClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || _leaveGrid.Rows[e.RowIndex].Tag is not LeaveRequest leave) return;

            string col = _leaveGrid.Columns[e.ColumnIndex].Name;
            if (col == "Details")
            {
                OpenLeaveDetails(leave);
                return;
            }
            if (leave.Status != LeaveStatus.Pending && leave.Status != LeaveStatus.Returned) return;

            try
            {
                if (col == "Approve")
                {
                    if (!Dialogs.Confirm(this, $"Approve {leave.LeaveType} ({leave.DaysCount:0.#}d) for {leave.EmployeeName}?", "Approve Leave"))
                        return;
                    await _api.ApproveLeaveRequestAsync(leave.LeaveRequestId);
                    await LoadAsync();
                }
                else if (col == "Reject")
                {
                    if (!Dialogs.Confirm(this, $"Reject {leave.LeaveType} for {leave.EmployeeName}?", "Reject Leave", true))
                        return;
                    await _api.RejectLeaveRequestAsync(leave.LeaveRequestId);
                    await LoadAsync();
                }
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, ex.Message);
            }
        }

        private async void OnRequestLeave(object? sender, EventArgs e)
        {
            if (_employees.Count == 0)
            {
                Dialogs.Error(this, "No active employees found. Please add an employee first.");
                return;
            }
            using var dlg = new LeaveRequestDialog(_employees);
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }

        private async void OnLogAttendance(object? sender, EventArgs e)
        {
            if (_employees.Count == 0)
            {
                Dialogs.Error(this, "No active employees found. Please add an employee first.");
                return;
            }
            using var dlg = new HrAttendanceDialog(_employees);
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                _cboView.SelectedIndex = 1;
                await LoadAsync();
            }
        }
    }

    [System.ComponentModel.DesignerCategory("Code")]
    internal sealed class LeaveRequestDialog : Form
    {
        private readonly HrApiService _api = new();
        private readonly ComboBox _cboEmp, _cboType;
        private readonly DateTimePicker _dtStart, _dtEnd;
        private readonly TextBox _txtReason;
        private readonly Button _btnSave;

        private sealed record EmpItem(int Id, string Name) { public override string ToString() => Name; }

        public LeaveRequestDialog(List<Employee> employees)
        {
            Text = "Submit Leave Request";
            Size = new Size(460, 390);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = Theme.Card;
            ForeColor = Theme.Text;
            AppBranding.ApplyIcon(this);

            int y = 20;
            var lblEmp = UiKit.Label("Employee", 9f, Theme.Muted, true);
            lblEmp.Location = new Point(22, y);
            Controls.Add(lblEmp);
            _cboEmp = UiKit.Combo(395);
            _cboEmp.Location = new Point(22, y + 20);
            foreach (var emp in employees) _cboEmp.Items.Add(new EmpItem(emp.EmployeeId, $"{emp.EmployeeCode} — {emp.FullName}"));
            if (_cboEmp.Items.Count > 0) _cboEmp.SelectedIndex = 0;
            Controls.Add(_cboEmp);

            y += 60;
            var lblType = UiKit.Label("Leave Type", 9f, Theme.Muted, true);
            lblType.Location = new Point(22, y);
            Controls.Add(lblType);
            _cboType = UiKit.Combo(395);
            _cboType.Location = new Point(22, y + 20);
            _cboType.Items.AddRange(new object[] { "Vacation Leave", "Sick Leave", "Emergency Leave", "Unpaid Leave" });
            _cboType.SelectedIndex = 0;
            Controls.Add(_cboType);

            y += 60;
            var lblStart = UiKit.Label("Start Date", 9f, Theme.Muted, true);
            lblStart.Location = new Point(22, y);
            var lblEnd = UiKit.Label("End Date", 9f, Theme.Muted, true);
            lblEnd.Location = new Point(228, y);
            Controls.Add(lblStart);
            Controls.Add(lblEnd);
            _dtStart = new DateTimePicker { Format = DateTimePickerFormat.Short, Location = new Point(22, y + 20), Width = 188, Value = DateTime.Today };
            _dtEnd = new DateTimePicker { Format = DateTimePickerFormat.Short, Location = new Point(228, y + 20), Width = 189, Value = DateTime.Today };
            Controls.Add(_dtStart);
            Controls.Add(_dtEnd);

            y += 60;
            var lblReason = UiKit.Label("Reason", 9f, Theme.Muted, true);
            lblReason.Location = new Point(22, y);
            Controls.Add(lblReason);
            _txtReason = new TextBox
            {
                Location = new Point(22, y + 20),
                Size = new Size(395, 68),
                Multiline = true,
                BackColor = Theme.Input,
                ForeColor = Theme.Text,
                BorderStyle = BorderStyle.FixedSingle,
                Font = Theme.Font(9.5f)
            };
            Controls.Add(_txtReason);

            _btnSave = UiKit.Button("Submit Request", ButtonKind.Primary, 150, OnSave);
            _btnSave.Location = new Point(267, 305);
            var btnCancel = UiKit.Button("Cancel", ButtonKind.Secondary, 100, (_, _) => Close());
            btnCancel.Location = new Point(157, 305);
            Controls.Add(_btnSave);
            Controls.Add(btnCancel);
        }

        private async void OnSave(object? sender, EventArgs e)
        {
            if (_cboEmp.SelectedItem is not EmpItem emp) return;
            if (_dtEnd.Value.Date < _dtStart.Value.Date)
            {
                Dialogs.Warn(this, "End date cannot be earlier than start date.");
                return;
            }
            if (string.IsNullOrWhiteSpace(_txtReason.Text))
            {
                Dialogs.Warn(this, "Please provide a reason for this leave request.");
                return;
            }
            _btnSave.Enabled = false;
            try
            {
                await _api.CreateLeaveRequestAsync(new LeaveRequest
                {
                    EmployeeId = emp.Id,
                    LeaveType = _cboType.SelectedItem?.ToString() ?? "Vacation Leave",
                    StartDate = _dtStart.Value.Date,
                    EndDate = _dtEnd.Value.Date,
                    DaysCount = (decimal)(_dtEnd.Value.Date - _dtStart.Value.Date).TotalDays + 1m,
                    Reason = _txtReason.Text.Trim()
                });
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, ex.Message);
                _btnSave.Enabled = true;
            }
        }
    }

    [System.ComponentModel.DesignerCategory("Code")]
    internal sealed class LeaveRequestDetailDialog : DialogBase
    {
        public LeaveRequestDetailDialog(LeaveRequest leave)
            : base($"Leave Request Details — {leave.EmployeeName}", 600, 500)
        {
            var stack = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true
            };

            string dateText = LeaveAttendancePage.FormatLeaveDates(leave.StartDate, leave.EndDate);
            string empLine = string.IsNullOrWhiteSpace(leave.EmployeeCode)
                ? leave.EmployeeName
                : $"{leave.EmployeeName} ({leave.EmployeeCode})";
            string submittedStr = (leave.SubmittedAt ?? leave.CreatedAt).ToLocalTime().ToString("MMM dd, yyyy hh:mm tt");
            string reviewedStr = leave.ReviewedAt.HasValue
                ? leave.ReviewedAt.Value.ToLocalTime().ToString("MMM dd, yyyy hh:mm tt")
                : "Pending";

            var metaPanel = new Panel
            {
                Width = 536,
                Height = 114,
                BackColor = Theme.Card,
                Padding = new Padding(14, 10, 14, 10),
                Margin = new Padding(0, 0, 0, 12)
            };
            var lblMeta = UiKit.Label(
                $"Employee: {empLine}   |   Department: {leave.DepartmentName ?? "—"}\n" +
                $"Leave Type: {leave.LeaveType}   |   Dates: {dateText} ({leave.DaysCount:0.#} day(s))\n" +
                $"Status: {leave.Status}   |   Reviewed By: {leave.ApprovedBy ?? "—"}\n" +
                $"Submitted: {submittedStr}   |   Reviewed: {reviewedStr}",
                9.5f, Theme.Text);
            lblMeta.UseMnemonic = false;
            lblMeta.Dock = DockStyle.Fill;
            metaPanel.Controls.Add(lblMeta);
            stack.Controls.Add(metaPanel);

            var lblStatusBadge = UiKit.Label($"Current Status: {leave.Status}", 9.5f, Theme.StatusColor(leave.Status), true);
            lblStatusBadge.Margin = new Padding(0, 0, 0, 10);
            stack.Controls.Add(lblStatusBadge);

            var txtReason = new TextBox
            {
                Width = 536,
                Height = 96,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Theme.Input,
                ForeColor = Theme.Text,
                BorderStyle = BorderStyle.FixedSingle,
                Font = Theme.Body,
                Text = string.IsNullOrWhiteSpace(leave.Reason) ? "—" : leave.Reason
            };
            stack.Controls.Add(UiKit.Field("Reason for Leave", txtReason, 536));

            var txtRemarks = new TextBox
            {
                Width = 536,
                Height = 72,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Theme.Input,
                ForeColor = Theme.Text,
                BorderStyle = BorderStyle.FixedSingle,
                Font = Theme.Body,
                Text = string.IsNullOrWhiteSpace(leave.ReviewerRemarks) ? "No reviewer remarks recorded." : leave.ReviewerRemarks
            };
            stack.Controls.Add(UiKit.Field("Reviewer Remarks", txtRemarks, 536));

            Body.Controls.Add(stack);
            AddFooterButton("Close", ButtonKind.Primary, (_, _) => Close());
        }
    }

    [System.ComponentModel.DesignerCategory("Code")]
    internal sealed class HrAttendanceDialog : Form
    {
        private readonly HrApiService _api = new();
        private readonly ComboBox _cboEmp, _cboStatus;
        private readonly DateTimePicker _dtDate;
        private readonly TextBox _txtHours, _txtOt, _txtNotes;
        private readonly Button _btnSave;

        private sealed record EmpItem(int Id, string Name) { public override string ToString() => Name; }

        public HrAttendanceDialog(List<Employee> employees)
        {
            Text = "Log Employee Attendance";
            Size = new Size(460, 410);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = Theme.Card;
            ForeColor = Theme.Text;
            AppBranding.ApplyIcon(this);

            int y = 20;
            var lblEmp = UiKit.Label("Employee", 9f, Theme.Muted, true);
            lblEmp.Location = new Point(22, y);
            Controls.Add(lblEmp);
            _cboEmp = UiKit.Combo(395);
            _cboEmp.Location = new Point(22, y + 20);
            foreach (var emp in employees) _cboEmp.Items.Add(new EmpItem(emp.EmployeeId, $"{emp.EmployeeCode} — {emp.FullName}"));
            if (_cboEmp.Items.Count > 0) _cboEmp.SelectedIndex = 0;
            Controls.Add(_cboEmp);

            y += 60;
            var lblDate = UiKit.Label("Work Date", 9f, Theme.Muted, true);
            lblDate.Location = new Point(22, y);
            var lblStatus = UiKit.Label("Status", 9f, Theme.Muted, true);
            lblStatus.Location = new Point(228, y);
            Controls.Add(lblDate);
            Controls.Add(lblStatus);
            _dtDate = new DateTimePicker { Format = DateTimePickerFormat.Short, Location = new Point(22, y + 20), Width = 188, Value = DateTime.Today };
            _cboStatus = UiKit.Combo(189);
            _cboStatus.Location = new Point(228, y + 20);
            _cboStatus.Items.AddRange(new object[] { "Present", "Half-Day", "Absent", "On Leave" });
            _cboStatus.SelectedIndex = 0;
            Controls.Add(_dtDate);
            Controls.Add(_cboStatus);

            y += 60;
            var lblHours = UiKit.Label("Hours Worked", 9f, Theme.Muted, true);
            lblHours.Location = new Point(22, y);
            var lblOt = UiKit.Label("Overtime Hours", 9f, Theme.Muted, true);
            lblOt.Location = new Point(228, y);
            Controls.Add(lblHours);
            Controls.Add(lblOt);
            _txtHours = UiKit.TextBox("", 188);
            _txtHours.Text = "8";
            _txtHours.Location = new Point(22, y + 20);
            _txtOt = UiKit.TextBox("", 189);
            _txtOt.Text = "0";
            _txtOt.Location = new Point(228, y + 20);
            Controls.Add(_txtHours);
            Controls.Add(_txtOt);

            y += 60;
            var lblNotes = UiKit.Label("Notes (Optional)", 9f, Theme.Muted, true);
            lblNotes.Location = new Point(22, y);
            Controls.Add(lblNotes);
            _txtNotes = UiKit.TextBox("", 395);
            _txtNotes.Location = new Point(22, y + 20);
            Controls.Add(_txtNotes);

            _btnSave = UiKit.Button("Save Attendance", ButtonKind.Primary, 150, OnSave);
            _btnSave.Location = new Point(267, 320);
            var btnCancel = UiKit.Button("Cancel", ButtonKind.Secondary, 100, (_, _) => Close());
            btnCancel.Location = new Point(157, 320);
            Controls.Add(_btnSave);
            Controls.Add(btnCancel);
        }

        private async void OnSave(object? sender, EventArgs e)
        {
            if (_cboEmp.SelectedItem is not EmpItem emp) return;
            if (!decimal.TryParse(_txtHours.Text, out var hrs) || hrs < 0m || hrs > 24m)
            {
                Dialogs.Warn(this, "Enter valid hours worked (0 to 24).");
                return;
            }
            if (!decimal.TryParse(_txtOt.Text, out var ot) || ot < 0m || ot > 24m)
            {
                Dialogs.Warn(this, "Enter valid overtime hours (0 to 24).");
                return;
            }

            _btnSave.Enabled = false;
            try
            {
                await _api.LogHrAttendanceAsync(new AttendanceRecord
                {
                    EmployeeId = emp.Id,
                    WorkDate = _dtDate.Value.Date,
                    Status = _cboStatus.SelectedItem?.ToString() ?? "Present",
                    HoursWorked = hrs,
                    OvertimeHours = ot,
                    Notes = _txtNotes.Text.Trim()
                });
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, ex.Message);
                _btnSave.Enabled = true;
            }
        }
    }
}
