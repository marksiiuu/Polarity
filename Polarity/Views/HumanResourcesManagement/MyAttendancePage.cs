using System.Drawing;
using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    [System.ComponentModel.DesignerCategory("Code")]
    public class MyAttendancePage : PageBase
    {
        private readonly HrApiService _api = new();
        private Label _lblStatus = null!, _lblTimeIn = null!, _lblTimeOut = null!, _lblHours = null!;
        private Button _btnTimeIn = null!, _btnTimeOut = null!, _btnRequestLeave = null!;
        private ComboBox _cboView = null!;
        private DataGridView _attGrid = null!, _leaveGrid = null!;
        private GridPager _attPager = null!, _leavePager = null!;
        private Panel _gridHost = null!, _footerHost = null!;

        private MyAttendanceStatusDto? _status;
        private List<LeaveRequest> _myLeaves = new();

        public MyAttendancePage()
            : base("My Time & Attendance", "Clock in and out daily, review your attendance logs, and submit leave requests.")
        {
            _btnTimeIn = UiKit.Button("Time In", ButtonKind.Primary, 120, OnTimeIn);
            _btnTimeOut = UiKit.Button("Time Out", ButtonKind.Secondary, 125, OnTimeOut);
            _btnRequestLeave = UiKit.Button("+ Leave", ButtonKind.Secondary, 120, OnRequestLeave);
            AddActions(
                _btnTimeIn,
                _btnTimeOut,
                _btnRequestLeave,
                UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync())
            );

            SetCards(
                UiKit.SummaryCard("Today's Status", out _lblStatus, out _, Theme.Info),
                UiKit.SummaryCard("Time In", out _lblTimeIn, out _, Theme.Success),
                UiKit.SummaryCard("Time Out", out _lblTimeOut, out _, Theme.Gold),
                UiKit.SummaryCard("Hours Today", out _lblHours, out _, Theme.Warning)
            );

            _cboView = UiKit.Combo(200);
            _cboView.Items.AddRange(new object[] { "My Attendance Log", "My Leave Requests" });
            _cboView.SelectedIndex = 0;
            _cboView.SelectedIndexChanged += (_, _) => SwitchView();
            AddFilters(_cboView);

            _attGrid = UiKit.Grid();
            _attGrid.Columns.Add("WorkDate", "Date");
            _attGrid.Columns.Add("TimeIn", "Time In");
            _attGrid.Columns.Add("TimeOut", "Time Out");
            _attGrid.Columns.Add("Hours", "Hours Worked");
            _attGrid.Columns.Add("Overtime", "Overtime");
            _attGrid.Columns.Add("Status", "Status");
            _attGrid.Columns.Add("Notes", "Notes");
            UiKit.ColorStatusColumn(_attGrid, "Status");
            _attPager = new GridPager(_attGrid);

            _leaveGrid = UiKit.Grid();
            _leaveGrid.Columns.Add("LeaveType", "Leave Type");
            _leaveGrid.Columns.Add("Dates", "Dates");
            _leaveGrid.Columns.Add("Days", "Days");
            _leaveGrid.Columns.Add("Reason", "Reason");
            _leaveGrid.Columns.Add("Status", "Status");
            _leaveGrid.Columns.Add("ApprovedBy", "Reviewed By");
            _leaveGrid.Columns.Add(UiKit.GridButton("Details", "Details", 82));
            UiKit.ColorStatusColumn(_leaveGrid, "Status");
            _leaveGrid.CellContentClick += (_, ev) =>
            {
                if (ev.RowIndex >= 0 && _leaveGrid.Columns[ev.ColumnIndex].Name == "Details" &&
                    _leaveGrid.Rows[ev.RowIndex].Tag is LeaveRequest l)
                {
                    using var dlg = new LeaveRequestDetailDialog(l);
                    dlg.ShowDialog(this);
                }
            };
            _leaveGrid.CellDoubleClick += (_, ev) =>
            {
                if (ev.RowIndex >= 0 && _leaveGrid.Rows[ev.RowIndex].Tag is LeaveRequest l)
                {
                    using var dlg = new LeaveRequestDetailDialog(l);
                    dlg.ShowDialog(this);
                }
            };
            _leavePager = new GridPager(_leaveGrid);

            _gridHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Navy };
            _gridHost.Controls.Add(_attGrid);
            _gridHost.Controls.Add(_leaveGrid);
            _leaveGrid.Visible = false;
            SetContent(_gridHost);

            _footerHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Navy, Height = 36 };
            _footerHost.Controls.Add(_attPager);
            _footerHost.Controls.Add(_leavePager);
            _leavePager.Visible = false;
            SetFooter(_footerHost);
        }

        private void SwitchView()
        {
            bool isAtt = _cboView.SelectedIndex == 0;
            _attGrid.Visible = isAtt;
            _attPager.Visible = isAtt;
            _leaveGrid.Visible = !isAtt;
            _leavePager.Visible = !isAtt;
        }

        public override async Task LoadAsync()
        {
            ShowLoading("Loading your attendance…");
            try
            {
                _status = await _api.GetMyAttendanceAsync();
                _myLeaves = await _api.GetMyLeavesAsync();

                var rec = _status.TodayRecord;
                _lblStatus.Text = rec?.Status ?? "Not Timed In";
                _lblTimeIn.Text = rec?.TimeIn?.ToLocalTime().ToString("hh:mm tt") ?? "—";
                _lblTimeOut.Text = rec?.TimeOut?.ToLocalTime().ToString("hh:mm tt") ?? "—";
                _lblHours.Text = rec != null ? $"{rec.HoursWorked:0.##}h" : "0h";

                _btnTimeIn.Enabled = !_status.HasTimedIn;
                _btnTimeOut.Enabled = _status.HasTimedIn && !_status.HasTimedOut;

                _attPager.SetRows(_status.Records.Select(a => new object[]
                {
                    a.WorkDate.ToString("yyyy-MM-dd"),
                    a.TimeIn?.ToLocalTime().ToString("hh:mm tt") ?? "—",
                    a.TimeOut?.ToLocalTime().ToString("hh:mm tt") ?? "—",
                    a.HoursWorked.ToString("0.##"),
                    a.OvertimeHours.ToString("0.##"),
                    a.Status,
                    a.Notes ?? "—"
                }).ToList(), _status.Records.Select(a => (object?)a).ToList());

                _leavePager.SetRows(_myLeaves.Select(l => new object[]
                {
                    l.LeaveType,
                    LeaveAttendancePage.FormatLeaveDates(l.StartDate, l.EndDate),
                    l.DaysCount.ToString("0.#"),
                    l.Reason,
                    l.Status,
                    l.ApprovedBy ?? "—",
                    "Details"
                }).ToList(), _myLeaves.Select(l => (object?)l).ToList());

                HideState();
            }
            catch (Exception ex)
            {
                _btnTimeIn.Enabled = false;
                _btnTimeOut.Enabled = false;
                ShowError(ex.Message, LoadAsync);
            }
        }

        private async void OnTimeIn(object? sender, EventArgs e)
        {
            _btnTimeIn.Enabled = false;
            try
            {
                var rec = await _api.TimeInAsync();
                Dialogs.Info(this, $"Timed in at {rec.TimeIn?.ToLocalTime():hh:mm tt}.", "Time In Recorded");
                await LoadAsync();
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, ex.Message);
                await LoadAsync();
            }
        }

        private async void OnTimeOut(object? sender, EventArgs e)
        {
            if (!Dialogs.Confirm(this, "Clock out for today?", "Confirm Time Out")) return;
            _btnTimeOut.Enabled = false;
            try
            {
                var rec = await _api.TimeOutAsync();
                Dialogs.Info(this, $"Timed out at {rec.TimeOut?.ToLocalTime():hh:mm tt}.\nHours worked: {rec.HoursWorked:0.##}h", "Time Out Recorded");
                await LoadAsync();
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, ex.Message);
                await LoadAsync();
            }
        }

        private async void OnRequestLeave(object? sender, EventArgs e)
        {
            using var dlg = new SelfLeaveRequestDialog();
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                _cboView.SelectedIndex = 1;
                await LoadAsync();
            }
        }
    }

    [System.ComponentModel.DesignerCategory("Code")]
    internal sealed class SelfLeaveRequestDialog : Form
    {
        private readonly HrApiService _api = new();
        private readonly ComboBox _cboType;
        private readonly DateTimePicker _dtStart, _dtEnd;
        private readonly TextBox _txtReason;
        private readonly Button _btnSave;

        public SelfLeaveRequestDialog()
        {
            Text = "Submit Leave Request";
            Size = new Size(440, 340);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = Theme.Card;
            ForeColor = Theme.Text;
            AppBranding.ApplyIcon(this);

            int y = 20;
            var lblType = UiKit.Label("Leave Type", 9f, Theme.Muted, true);
            lblType.Location = new Point(22, y);
            Controls.Add(lblType);
            _cboType = UiKit.Combo(375);
            _cboType.Location = new Point(22, y + 20);
            _cboType.Items.AddRange(new object[] { "Vacation Leave", "Sick Leave", "Emergency Leave", "Unpaid Leave" });
            _cboType.SelectedIndex = 0;
            Controls.Add(_cboType);

            y += 60;
            var lblStart = UiKit.Label("Start Date", 9f, Theme.Muted, true);
            lblStart.Location = new Point(22, y);
            var lblEnd = UiKit.Label("End Date", 9f, Theme.Muted, true);
            lblEnd.Location = new Point(218, y);
            Controls.Add(lblStart);
            Controls.Add(lblEnd);
            _dtStart = new DateTimePicker { Format = DateTimePickerFormat.Short, Location = new Point(22, y + 20), Width = 178, Value = DateTime.Today };
            _dtEnd = new DateTimePicker { Format = DateTimePickerFormat.Short, Location = new Point(218, y + 20), Width = 179, Value = DateTime.Today };
            Controls.Add(_dtStart);
            Controls.Add(_dtEnd);

            y += 60;
            var lblReason = UiKit.Label("Reason", 9f, Theme.Muted, true);
            lblReason.Location = new Point(22, y);
            Controls.Add(lblReason);
            _txtReason = new TextBox
            {
                Location = new Point(22, y + 20),
                Size = new Size(375, 68),
                Multiline = true,
                BackColor = Theme.Input,
                ForeColor = Theme.Text,
                BorderStyle = BorderStyle.FixedSingle,
                Font = Theme.Font(9.5f)
            };
            Controls.Add(_txtReason);

            _btnSave = UiKit.Button("Submit Request", ButtonKind.Primary, 150, OnSave);
            _btnSave.Location = new Point(247, 252);
            var btnCancel = UiKit.Button("Cancel", ButtonKind.Secondary, 100, (_, _) => Close());
            btnCancel.Location = new Point(137, 252);
            Controls.Add(_btnSave);
            Controls.Add(btnCancel);
        }

        private async void OnSave(object? sender, EventArgs e)
        {
            if (_dtEnd.Value.Date < _dtStart.Value.Date)
            {
                Dialogs.Warn(this, "End date cannot be earlier than start date.");
                return;
            }
            if (string.IsNullOrWhiteSpace(_txtReason.Text))
            {
                Dialogs.Warn(this, "Please provide a reason for your leave request.");
                return;
            }
            _btnSave.Enabled = false;
            try
            {
                await _api.SubmitMyLeaveAsync(new LeaveRequest
                {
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
}

