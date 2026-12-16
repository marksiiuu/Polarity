using System.Drawing;
using System.Drawing.Printing;
using System.Windows.Forms;
using Polarity.domain.contracts;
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
                using var fSub = new Font("Segoe UI", 9.5f);
                using var fBold = new Font("Segoe UI", 9.5f, FontStyle.Bold);
                using var brush = new SolidBrush(Color.Black);
                using var pen = new Pen(Color.Gray, 1);

                g.DrawString("POLARITY ERP — EMPLOYEE PAYSLIP", fTitle, brush, x, y); y += 34;
                g.DrawString($"Pay Period: {period.PeriodCode} ({period.PayFrequency}: {period.StartDate:yyyy-MM-dd} to {period.EndDate:yyyy-MM-dd})", fSub, brush, x, y); y += 20;
                g.DrawString($"Status: {rec.Status}   |   Release Ref: {period.ReleaseReference ?? "Pending Release"}", fSub, brush, x, y); y += 22;
                g.DrawLine(pen, x, y, x + w, y); y += 12;

                g.DrawString($"Employee: {rec.EmployeeName} ({rec.EmployeeCode})", fBold, brush, x, y); y += 20;
                g.DrawString($"Department: {rec.DepartmentName ?? "—"}   |   Position: {rec.Position}", fSub, brush, x, y); y += 20;
                g.DrawString($"Paid Days: {rec.DaysWorked:0.##}   |   Overtime Hours: {rec.OvertimeHours:0.##}", fSub, brush, x, y); y += 24;
                g.DrawLine(pen, x, y, x + w, y); y += 10;

                void Line(string label, decimal amount, bool bold = false)
                {
                    var f = bold ? fBold : fSub;
                    g.DrawString(label, f, brush, x, y);
                    string val = Theme.Money(amount);
                    var sz = g.MeasureString(val, f);
                    g.DrawString(val, f, brush, x + w - sz.Width, y);
                    y += 22;
                }

                Line("Basic Salary (Earned)", rec.BasicSalary);
                Line("Allowances", rec.Allowances);
                Line("Overtime Pay", rec.OvertimePay);
                g.DrawLine(pen, x, y, x + w, y); y += 6;
                Line("GROSS PAY", rec.GrossSalary, true); y += 6;

                Line("SSS Contribution (EE)", -rec.SssEmployee);
                Line("PhilHealth Contribution (EE)", -rec.PhilHealthEmployee);
                Line("Pag-IBIG Contribution (EE)", -rec.PagIbigEmployee);
                Line("BIR Withholding Tax", -rec.WithholdingTax);
                if (rec.LoanDeductions > 0) Line("Employee Loan Installments", -rec.LoanDeductions);
                if (rec.OtherDeductions > 0) Line("Other Authorized Deductions", -rec.OtherDeductions);
                Line("TOTAL DEDUCTIONS", -rec.Deductions, true);
                g.DrawLine(pen, x, y, x + w, y); y += 6;
                Line("NET PAY", rec.NetSalary, true); y += 10;

                g.DrawLine(pen, x, y, x + w, y); y += 8;
                g.DrawString($"Employer Contributions (Company Paid — Non-Deducted): SSS ER {Theme.Money(rec.SssEmployer)} + EC {Theme.Money(rec.EcEmployer)} + PH {Theme.Money(rec.PhilHealthEmployer)} + PI {Theme.Money(rec.PagIbigEmployer)}", fSub, brush, x, y);
                y += 20;
                if (!string.IsNullOrWhiteSpace(rec.AppliedRatesSummary))
                    g.DrawString($"Applied Statutory Basis: {rec.AppliedRatesSummary}", fSub, brush, x, y);
                e.HasMorePages = false;
            };

            using var dlg = new PrintPreviewDialog { Document = doc, Width = 760, Height = 640, StartPosition = FormStartPosition.CenterParent };
            dlg.ShowDialog(owner);
        }
    }

    [System.ComponentModel.DesignerCategory("Code")]
    public class PayrollPage : PageBase
    {
        private readonly PayrollApiService _api = new();
        private readonly HrApiService _hrApi = new();
        private readonly OperationsApiService _opsApi = new();

        private enum PayrollViewMode { Periods, BranchRuns, Attendance, Loans, Remittances }
        private PayrollViewMode _mode = PayrollViewMode.Periods;

        private Label _lblPeriods = null!, _lblLatestNet = null!, _lblLatestGross = null!, _lblStatus = null!, _lblErCost = null!;
        private Label _lblStageBanner = null!;
        private ComboBox _cboView = null!;
        private ComboBox _cboPeriod = null!;
        private Button _btnSubmit = null!, _btnAdminReview = null!, _btnRelease = null!, _btnDeleteDraft = null!;
        private DataGridView _grid = null!;
        private GridPager _pager = null!;

        private List<PayrollPeriod> _periods = new();
        private int? _pendingSelectPeriodId;

        public PayrollPage()
            : base("Payroll Management", "3-stage workflow (Compute -> Admin Approval -> Finance Release) with PH statutory deductions & loans.")
        {
            _btnSubmit = UiKit.Button("Submit", ButtonKind.Secondary, 86, OnSubmit);
            _btnAdminReview = UiKit.Button("Admin Review", ButtonKind.Secondary, 118, OnAdminReview);
            _btnRelease = UiKit.Button("Release Funds", ButtonKind.Primary, 122, OnRelease);
            _btnDeleteDraft = UiKit.Button("Delete", ButtonKind.Danger, 74, OnDeleteDraft);

            AddActions(
                UiKit.Button("+ Compute", ButtonKind.Primary, 108, OnCompute),
                _btnSubmit,
                _btnAdminReview,
                _btnRelease,
                _btnDeleteDraft,
                UiKit.Button("Stat Config", ButtonKind.Secondary, 98, OnContributionConfig),
                UiKit.Button("+ Loan", ButtonKind.Secondary, 76, OnGrantLoan),
                UiKit.Button("Log Att.", ButtonKind.Secondary, 82, OnLogAttendance),
                UiKit.Button("↻", ButtonKind.Secondary, 40, async (_, _) => await LoadAsync())
            );

            SetCards(
                UiKit.SummaryCard("Payroll Runs", out _lblPeriods, out _, Theme.Info),
                UiKit.SummaryCard("Gross Pay", out _lblLatestGross, out _, Theme.Gold),
                UiKit.SummaryCard("Employer Contrib", out _lblErCost, out _, Theme.Muted),
                UiKit.SummaryCard("Net Pay", out _lblLatestNet, out _, Theme.Success),
                UiKit.SummaryCard("Workflow Status", out _lblStatus, out _, Theme.Warning)
            );

            _cboView = UiKit.Combo(190);
            _cboView.Items.AddRange(new object[] { "Payroll Periods", "All Branch Runs", "Attendance Log", "Employee Loans", "Statutory Remittances" });
            _cboView.SelectedIndex = 0;
            _cboView.SelectedIndexChanged += async (_, _) =>
            {
                _mode = (PayrollViewMode)_cboView.SelectedIndex;
                _cboPeriod.Visible = _mode == PayrollViewMode.Periods;
                await LoadAsync();
            };

            _cboPeriod = UiKit.Combo(385);
            _cboPeriod.DropDownWidth = 460;
            _cboPeriod.SelectedIndexChanged += OnPeriodChanged;
            var btnPdf = UiKit.Button("Export PDF", ButtonKind.Secondary, 102, OnExportPdf);

            AddFilters(_cboView, _cboPeriod, btnPdf);

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Navy };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var bannerPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.CardAlt, Padding = new Padding(12, 4, 12, 4), Margin = new Padding(0, 0, 0, 8) };
            _lblStageBanner = UiKit.Label("Select or compute a payroll period to inspect approval stage and deductions.", 9f, Theme.Text);
            _lblStageBanner.Dock = DockStyle.Fill;
            _lblStageBanner.TextAlign = ContentAlignment.MiddleLeft;
            bannerPanel.Controls.Add(_lblStageBanner);

            _grid = UiKit.Grid();
            _grid.CellContentClick += OnGridClick;

            layout.Controls.Add(bannerPanel, 0, 0);
            layout.Controls.Add(_grid, 0, 1);
            SetContent(layout);

            _pager = new GridPager(_grid);
            SetFooter(_pager);
        }

        public override async Task LoadAsync()
        {
            ShowLoading("Loading payroll…");
            try
            {
                int? branchId = Session.ActiveBranchId;
                _periods = await _api.GetPeriodsAsync(branchId);
                _lblPeriods.Text = _periods.Count.ToString("#,##0");

                _cboPeriod.SelectedIndexChanged -= OnPeriodChanged;
                int targetId = _pendingSelectPeriodId ?? (_cboPeriod.SelectedIndex >= 0 && _cboPeriod.SelectedIndex < _periods.Count
                    ? _periods[_cboPeriod.SelectedIndex].PayrollPeriodId : -1);
                _pendingSelectPeriodId = null;

                _cboPeriod.Items.Clear();
                int selIdx = 0;
                for (int i = 0; i < _periods.Count; i++)
                {
                    var p = _periods[i];
                    string brTag = string.IsNullOrWhiteSpace(p.BranchName) ? "All Branches" : p.BranchName;
                    _cboPeriod.Items.Add($"[{brTag}] {p.PeriodCode} ({p.StartDate:MMM dd}–{p.EndDate:MMM dd}) — {p.Status}");
                    if (p.PayrollPeriodId == targetId) selIdx = i;
                }
                if (_cboPeriod.Items.Count > 0) _cboPeriod.SelectedIndex = selIdx;
                _cboPeriod.SelectedIndexChanged += OnPeriodChanged;

                if (_mode == PayrollViewMode.Periods)
                {
                    RenderCurrent();
                }
                else if (_mode == PayrollViewMode.BranchRuns)
                {
                    DisablePeriodWorkflowButtons();
                    ConfigureBranchRunsColumns();
                    _lblPeriods.Text = _periods.Count.ToString("#,##0");
                    _lblLatestGross.Text = Theme.Money(_periods.Sum(p => p.TotalGross));
                    _lblErCost.Text = Theme.Money(_periods.Sum(p => p.TotalEmployerContributions));
                    _lblLatestNet.Text = Theme.Money(_periods.Sum(p => p.TotalNet));
                    _lblStatus.Text = $"{_periods.Count} Run(s)";
                    _lblStatus.ForeColor = Theme.Gold;
                    _lblStageBanner.Text = Session.ActiveBranchId.HasValue
                        ? $"Showing all saved payroll runs for {Session.ActiveBranchName}. Click 'Open' to view payslips or process approval/release."
                        : $"Showing all {_periods.Count} saved payroll run(s) across branches. Click 'Open' on any branch run to view payslips & workflow actions.";
                    _pager.SetRows(_periods.Select(p => new object[]
                    {
                        p.PeriodCode,
                        string.IsNullOrWhiteSpace(p.BranchName) ? "All Branches (Combined)" : p.BranchName,
                        p.PayFrequency,
                        p.StartDate.ToString("yyyy-MM-dd"),
                        p.EndDate.ToString("yyyy-MM-dd"),
                        p.Records.Count.ToString("#,##0"),
                        Theme.Money(p.TotalGross),
                        Theme.Money(p.TotalEmployerContributions),
                        Theme.Money(p.TotalNet),
                        p.Status,
                        "Open"
                    }).ToList(), _periods.Select(p => (object?)p).ToList());
                    if (_periods.Count == 0) ShowEmpty("No payroll runs found. Click '+ Compute' to generate payroll."); else HideState();
                }
                else if (_mode == PayrollViewMode.Attendance)
                {
                    DisablePeriodWorkflowButtons();
                    _lblStageBanner.Text = "Daily employee attendance log (Present, Half-Day, Leave, Overtime). Paid leave is credited toward payroll.";
                    ConfigureAttendanceColumns();
                    var att = await _api.GetAttendanceAsync(branchId: branchId);
                    _pager.SetRows(att.Select(a => new object[]
                    {
                        a.WorkDate.ToString("yyyy-MM-dd"), a.EmployeeName, a.Status,
                        a.TimeIn?.ToLocalTime().ToString("HH:mm") ?? "—",
                        a.TimeOut?.ToLocalTime().ToString("HH:mm") ?? "—",
                        a.HoursWorked.ToString("0.##"), a.OvertimeHours.ToString("0.##"), a.Notes ?? ""
                    }).ToList());
                    if (att.Count == 0) ShowEmpty("No attendance records logged yet."); else HideState();
                }
                else if (_mode == PayrollViewMode.Loans)
                {
                    DisablePeriodWorkflowButtons();
                    _lblStageBanner.Text = "Authorized employee loans & cash advances. Remaining balances decrement automatically ONLY when payroll is Released.";
                    ConfigureLoanColumns();
                    var loans = await _api.GetLoansAsync(branchId: branchId);
                    _pager.SetRows(loans.Select(l => new object[]
                    {
                        l.LoanNumber, l.EmployeeName, l.LoanType,
                        l.GrantedDate.ToLocalTime().ToString("yyyy-MM-dd"),
                        Theme.Money(l.PrincipalAmount), Theme.Money(l.InstallmentAmount),
                        Theme.Money(l.RemainingBalance), l.Status,
                        l.Status == "Active" ? "Cancel" : "—"
                    }).ToList(), loans.Select(l => (object?)l).ToList());
                    if (loans.Count == 0) ShowEmpty("No employee loans granted yet."); else HideState();
                }
                else
                {
                    DisablePeriodWorkflowButtons();
                    ConfigureRemittanceColumns();
                    var rem = await _api.GetRemittanceReportAsync(branchId: branchId);
                    _lblStageBanner.Text =
                        $"Statutory Remittances ({rem.PeriodCount} Released/Approved periods): SSS {Theme.Money(rem.TotalSssRemittance)}  |  PhilHealth {Theme.Money(rem.TotalPhilHealthRemittance)}  |  Pag-IBIG {Theme.Money(rem.TotalPagIbigRemittance)}  |  BIR WHT {Theme.Money(rem.TotalWithholdingTax)}";
                    _pager.SetRows(rem.Lines.Select(x => new object[]
                    {
                        x.PeriodCode, x.EmployeeCode, x.EmployeeName,
                        Theme.Money(x.SssTotal), x.SssNumber,
                        Theme.Money(x.PhilHealthTotal), x.PhilHealthNumber,
                        Theme.Money(x.PagIbigTotal), x.PagIbigNumber,
                        Theme.Money(x.WithholdingTax), x.Status
                    }).ToList());
                    if (rem.Lines.Count == 0) ShowEmpty("No approved or released payroll remittances yet."); else HideState();
                }
            }
            catch (Exception ex) { ShowError("Unable to load payroll: " + ex.Message, LoadAsync); }
        }

        private void DisablePeriodWorkflowButtons() =>
            _btnSubmit.Enabled = _btnAdminReview.Enabled = _btnRelease.Enabled = _btnDeleteDraft.Enabled = false;

        private void OnPeriodChanged(object? sender, EventArgs e) => RenderCurrent();

        private void RenderCurrent()
        {
            if (_mode != PayrollViewMode.Periods) return;
            ConfigurePayrollColumns();

            if (_cboPeriod.SelectedIndex < 0 || _cboPeriod.SelectedIndex >= _periods.Count)
            {
                _lblLatestGross.Text = _lblErCost.Text = _lblLatestNet.Text = _lblStatus.Text = "—";
                _lblStageBanner.Text = "No payroll periods found. Click '+ Compute' to generate payroll.";
                DisablePeriodWorkflowButtons();
                _pager.SetRows(new());
                ShowEmpty("No payroll periods yet. Click '+ Compute' to run payroll.");
                return;
            }

            var p = _periods[_cboPeriod.SelectedIndex];
            _lblLatestGross.Text = Theme.Money(p.TotalGross);
            _lblErCost.Text = Theme.Money(p.TotalEmployerContributions);
            _lblLatestNet.Text = Theme.Money(p.TotalNet);
            _lblStatus.Text = p.Status;
            _lblStatus.ForeColor = Theme.StatusColor(p.Status);

            _btnSubmit.Enabled = p.Status is PayrollStatus.Computed or PayrollStatus.Draft or PayrollStatus.Returned;
            _btnAdminReview.Enabled = Session.IsAdminOrAbove && p.Status is PayrollStatus.PendingAdminApproval or PayrollStatus.Computed or PayrollStatus.Draft;
            bool isCreator = (!string.IsNullOrEmpty(p.ComputedByUserId) && p.ComputedByUserId == Session.Current.UserId) ||
                             (!string.IsNullOrEmpty(p.SubmittedByUserId) && p.SubmittedByUserId == Session.Current.UserId);
            _btnRelease.Enabled = Session.CanReleaseFinance && (p.Status == PayrollStatus.PendingFinanceRelease || p.Status == PayrollStatus.Approved) && !isCreator;
            _btnDeleteDraft.Enabled = Session.IsAdminOrAbove && p.Status is PayrollStatus.Computed or PayrollStatus.Draft or PayrollStatus.Returned or PayrollStatus.Rejected;

            string branchPrefix = string.IsNullOrWhiteSpace(p.BranchName) ? "All Branches" : p.BranchName;
            string stageMsg = p.Status switch
            {
                PayrollStatus.Computed or PayrollStatus.Draft => $"[{branchPrefix}] Stage 1 (Prepared by {p.ComputedBy ?? "Manager"}): Ready to Submit for Administrator Approval.",
                PayrollStatus.Returned => $"[{branchPrefix}] Returned by {p.ReturnedBy ?? "Admin"}: \"{p.ReturnRemarks}\". Review and Resubmit.",
                PayrollStatus.Rejected => $"[{branchPrefix}] Rejected by {p.RejectedBy ?? "Admin"}: \"{p.RejectionReason}\".",
                PayrollStatus.PendingAdminApproval => $"[{branchPrefix}] Stage 2 (Awaiting Administrator Review): Submitted by {p.SubmittedBy ?? "Manager"} on {p.SubmittedAt?.ToLocalTime():MMM dd HH:mm}.",
                PayrollStatus.PendingFinanceRelease or PayrollStatus.Approved => isCreator
                    ? $"[{branchPrefix}] Stage 3 (Approved by {p.ApprovedBy}): Held for Finance Release by a SEPARATE Administrator / Finance Manager (Separation of Duties)."
                    : $"[{branchPrefix}] Stage 3 (Approved by {p.ApprovedBy}): Ready for Finance Release & Disbursement.",
                PayrollStatus.Released or PayrollStatus.Finalized => $"[{branchPrefix}] Released by {p.ReleasedBy ?? p.FinalizedBy} via {p.ReleasePaymentMethod ?? "Transfer"} (Ref: {p.ReleaseReference ?? "Recorded"}) — ER Contrib: {Theme.Money(p.TotalEmployerContributions)}.",
                _ => $"[{branchPrefix}] Status: {p.Status}"
            };
            _lblStageBanner.Text = stageMsg;

            _pager.SetRows(p.Records.Select(r => new object[]
            {
                r.EmployeeCode, r.EmployeeName, r.DaysWorked.ToString("0.##"),
                Theme.Money(r.BasicSalary), Theme.Money(r.Allowances + r.OvertimePay),
                Theme.Money(r.GrossSalary),
                Theme.Money(r.SssEmployee), Theme.Money(r.PhilHealthEmployee), Theme.Money(r.PagIbigEmployee),
                Theme.Money(r.WithholdingTax), Theme.Money(r.LoanDeductions + r.OtherDeductions),
                Theme.Money(r.NetSalary),
                Theme.Money(r.TotalEmployerContributions),
                "Payslip"
            }).ToList(), p.Records.Select(r => (object?)(p, r)).ToList());

            HideState();
        }

        private void ConfigureBranchRunsColumns()
        {
            _grid.Columns.Clear();
            _grid.Columns.Add("Code", "Period Code");
            _grid.Columns.Add("Branch", "Branch");
            _grid.Columns.Add("Freq", "Frequency");
            _grid.Columns.Add("Start", "Start Date");
            _grid.Columns.Add("End", "End Date");
            _grid.Columns.Add("Emp", "Employees");
            _grid.Columns.Add("Gross", "Gross Pay");
            _grid.Columns.Add("Er", "ER Share");
            _grid.Columns.Add("Net", "Net Pay");
            _grid.Columns.Add("Status", "Status");
            UiKit.ColorStatusColumn(_grid, "Status");
            _grid.Columns.Add(UiKit.GridButton("Open", "Open", 78));
        }

        private void ConfigurePayrollColumns()
        {
            _grid.Columns.Clear();
            _grid.Columns.Add("Code", "Emp ID");
            _grid.Columns.Add("Name", "Employee");
            _grid.Columns.Add("Days", "Days");
            _grid.Columns.Add("Basic", "Basic");
            _grid.Columns.Add("Allow", "Allow+OT");
            _grid.Columns.Add("Gross", "Gross");
            _grid.Columns.Add("Sss", "SSS EE");
            _grid.Columns.Add("Ph", "PhilHealth");
            _grid.Columns.Add("Pi", "Pag-IBIG");
            _grid.Columns.Add("Wht", "WHT Tax");
            _grid.Columns.Add("Loan", "Loans/Oth");
            _grid.Columns.Add("Net", "Net Pay");
            _grid.Columns.Add("Er", "ER Share");
            _grid.Columns.Add(UiKit.GridButton("Payslip", "Payslip", 76));
        }

        private void ConfigureAttendanceColumns()
        {
            _grid.Columns.Clear();
            _grid.Columns.Add("Date", "Date");
            _grid.Columns.Add("Name", "Employee");
            _grid.Columns.Add("Status", "Status");
            UiKit.ColorStatusColumn(_grid, "Status");
            _grid.Columns.Add("In", "Time In");
            _grid.Columns.Add("Out", "Time Out");
            _grid.Columns.Add("Hours", "Hours");
            _grid.Columns.Add("OT", "OT Hrs");
            _grid.Columns.Add("Notes", "Notes");
        }

        private void ConfigureLoanColumns()
        {
            _grid.Columns.Clear();
            _grid.Columns.Add("No", "Loan #");
            _grid.Columns.Add("Emp", "Employee");
            _grid.Columns.Add("Type", "Loan Type");
            _grid.Columns.Add("Date", "Granted");
            _grid.Columns.Add("Principal", "Principal");
            _grid.Columns.Add("Inst", "Per Payroll");
            _grid.Columns.Add("Bal", "Remaining");
            _grid.Columns.Add("Status", "Status");
            UiKit.ColorStatusColumn(_grid, "Status");
            _grid.Columns.Add(UiKit.GridButton("Action", "Action", 76));
        }

        private void ConfigureRemittanceColumns()
        {
            _grid.Columns.Clear();
            _grid.Columns.Add("Period", "Period");
            _grid.Columns.Add("Code", "Emp ID");
            _grid.Columns.Add("Name", "Employee");
            _grid.Columns.Add("Sss", "SSS+EC Tot");
            _grid.Columns.Add("SssNo", "SSS #");
            _grid.Columns.Add("Ph", "PhilHealth Tot");
            _grid.Columns.Add("PhNo", "PhilHealth #");
            _grid.Columns.Add("Pi", "Pag-IBIG Tot");
            _grid.Columns.Add("PiNo", "Pag-IBIG #");
            _grid.Columns.Add("Wht", "WHT");
            _grid.Columns.Add("Status", "Status");
            UiKit.ColorStatusColumn(_grid, "Status");
        }

        private async void OnGridClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0) return;
            if (_mode == PayrollViewMode.Periods && _grid.Columns[e.ColumnIndex].Name == "Payslip" &&
                _grid.Rows[e.RowIndex].Tag is ValueTuple<PayrollPeriod, PayrollRecord> item)
            {
                PayslipPrinter.ShowPreview(this, item.Item1, item.Item2);
            }
            else if (_mode == PayrollViewMode.BranchRuns && _grid.Columns[e.ColumnIndex].Name == "Open" &&
                _grid.Rows[e.RowIndex].Tag is PayrollPeriod openPeriod)
            {
                _pendingSelectPeriodId = openPeriod.PayrollPeriodId;
                _mode = PayrollViewMode.Periods;
                _cboPeriod.Visible = true;
                _cboView.SelectedIndex = 0;
            }
            else if (_mode == PayrollViewMode.Loans && _grid.Columns[e.ColumnIndex].Name == "Action" &&
                _grid.Rows[e.RowIndex].Tag is EmployeeLoan loan && loan.Status == "Active")
            {
                if (!Dialogs.Confirm(this, $"Cancel remaining loan balance {Theme.Money(loan.RemainingBalance)} for {loan.EmployeeName}?", "Cancel Loan")) return;
                try { await _api.CancelLoanAsync(loan.EmployeeLoanId); await LoadAsync(); }
                catch (Exception ex) { Dialogs.Error(this, "Unable to cancel loan.", ex); }
            }
        }

        private async void OnCompute(object? sender, EventArgs e)
        {
            using var dlg = new ComputePeriodDialog(_opsApi);
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                _pendingSelectPeriodId = dlg.CreatedPeriodId;
                if (dlg.CreatedMultiple)
                {
                    _mode = PayrollViewMode.BranchRuns;
                    _cboPeriod.Visible = false;
                    _cboView.SelectedIndex = 1;
                }
                else
                {
                    _mode = PayrollViewMode.Periods;
                    _cboPeriod.Visible = true;
                    if (_cboView.SelectedIndex != 0) _cboView.SelectedIndex = 0;
                    else await LoadAsync();
                }
            }
        }

        private async void OnSubmit(object? sender, EventArgs e)
        {
            if (_cboPeriod.SelectedIndex < 0 || _cboPeriod.SelectedIndex >= _periods.Count) return;
            var p = _periods[_cboPeriod.SelectedIndex];
            if (!Dialogs.Confirm(this, $"Submit payroll {p.PeriodCode} (Gross: {Theme.Money(p.TotalGross)}, Net: {Theme.Money(p.TotalNet)}) for Administrator Approval?", "Submit Payroll")) return;
            try { await _api.SubmitPeriodAsync(p.PayrollPeriodId); await LoadAsync(); }
            catch (Exception ex) { Dialogs.Error(this, "Unable to submit payroll.", ex); }
        }

        private async void OnAdminReview(object? sender, EventArgs e)
        {
            if (_cboPeriod.SelectedIndex < 0 || _cboPeriod.SelectedIndex >= _periods.Count) return;
            var p = _periods[_cboPeriod.SelectedIndex];
            using var dlg = new PayrollReviewDialog(p, _api);
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }

        private async void OnRelease(object? sender, EventArgs e)
        {
            if (_cboPeriod.SelectedIndex < 0 || _cboPeriod.SelectedIndex >= _periods.Count) return;
            var p = _periods[_cboPeriod.SelectedIndex];
            using var dlg = new PayrollReleaseDialog(p, _api);
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }

        private async void OnDeleteDraft(object? sender, EventArgs e)
        {
            if (_cboPeriod.SelectedIndex < 0 || _cboPeriod.SelectedIndex >= _periods.Count) return;
            var p = _periods[_cboPeriod.SelectedIndex];
            if (!Dialogs.Confirm(this, $"Delete unreleased payroll period {p.PeriodCode}?", "Delete Payroll Draft")) return;
            try { await _api.DeleteUnreleasedPeriodAsync(p.PayrollPeriodId); await LoadAsync(); }
            catch (Exception ex) { Dialogs.Error(this, "Unable to delete payroll period.", ex); }
        }

        private async void OnContributionConfig(object? sender, EventArgs e)
        {
            using var dlg = new ContributionConfigDialog(_api);
            await dlg.LoadDataAsync();
            dlg.ShowDialog(this);
        }

        private async void OnGrantLoan(object? sender, EventArgs e)
        {
            using var dlg = new GrantLoanDialog(_hrApi, _api);
            if (dlg.ShowDialog(this) == DialogResult.OK && _mode == PayrollViewMode.Loans)
                await LoadAsync();
        }

        private async void OnLogAttendance(object? sender, EventArgs e)
        {
            using var dlg = new AttendanceDialog(_hrApi, _api);
            if (dlg.ShowDialog(this) == DialogResult.OK && _mode == PayrollViewMode.Attendance)
                await LoadAsync();
        }

        private void OnExportPdf(object? sender, EventArgs e)
        {
            string title = _cboView.SelectedItem?.ToString() ?? "Payroll Summary";
            string periodLabel = _mode == PayrollViewMode.Periods && _cboPeriod.SelectedIndex >= 0 && _cboPeriod.SelectedIndex < _periods.Count
                ? $"{_periods[_cboPeriod.SelectedIndex].PeriodCode} ({_periods[_cboPeriod.SelectedIndex].StartDate:yyyy-MM-dd} to {_periods[_cboPeriod.SelectedIndex].EndDate:yyyy-MM-dd})"
                : DateTime.Now.ToString("MMMM yyyy");

            string? approvalInfo = null;
            if (_mode == PayrollViewMode.Periods && _cboPeriod.SelectedIndex >= 0 && _cboPeriod.SelectedIndex < _periods.Count)
            {
                var p = _periods[_cboPeriod.SelectedIndex];
                title = $"Payroll Summary - {p.PeriodCode}";
                approvalInfo = $"Status: {p.Status} | Prepared By: {p.ComputedBy ?? "-"} | Approved By: {p.ApprovedBy ?? "-"} | Released By: {p.ReleasedBy ?? p.FinalizedBy ?? "-"} (Ref: {p.ReleaseReference ?? "Pending"})";
            }

            ReportExport.ExportGridPdf(
                this, _grid, title, periodLabel, approvalInfo,
                ("Gross Pay", _lblLatestGross.Text),
                ("ER Contrib", _lblErCost.Text),
                ("Net Pay", _lblLatestNet.Text),
                ("Status", _lblStatus.Text));
        }

        // ------------------------------------------------------------------ DIALOGS

        [System.ComponentModel.DesignerCategory("Code")]
        private sealed class ComputePeriodDialog : DialogBase
        {
            private readonly PayrollApiService _api = new();
            private readonly OperationsApiService _ops;
            private readonly ComboBox _cboFreq = UiKit.Combo(185);
            private readonly ComboBox _cboBranch = UiKit.Combo(185);
            private readonly DateTimePicker _start = UiKit.DatePicker(185);
            private readonly DateTimePicker _end = UiKit.DatePicker(185);
            private sealed record BrOpt(int? Id, string Label) { public override string ToString() => Label; }
            public int? CreatedPeriodId { get; private set; }
            public bool CreatedMultiple { get; private set; }

            public ComputePeriodDialog(OperationsApiService ops) : base("Compute Payroll Run", 525, 365)
            {
                _ops = ops;
                _cboFreq.Items.AddRange(new object[] { "Biweekly", "SemiMonthly", "Monthly" });
                _cboFreq.SelectedIndex = 0;

                var monthStart = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
                _start.Value = DateTime.Today.Day <= 14 ? monthStart : monthStart.AddDays(14);
                SyncEndDate();
                _cboFreq.SelectedIndexChanged += (_, _) => SyncEndDate();
                _start.ValueChanged += (_, _) => SyncEndDate();

                var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
                var r1 = new FlowLayoutPanel { Width = 470, Height = 66, Margin = Padding.Empty, WrapContents = false };
                r1.Controls.Add(UiKit.Field("Pay Frequency", _cboFreq, 185));
                r1.Controls.Add(UiKit.Field("Branch Scope", _cboBranch, 240));

                var r2 = new FlowLayoutPanel { Width = 470, Height = 66, Margin = Padding.Empty, WrapContents = false };
                r2.Controls.Add(UiKit.Field("Start Date", _start, 185));
                r2.Controls.Add(UiKit.Field("End Date", _end, 240));

                stack.Controls.Add(r1);
                stack.Controls.Add(r2);
                Body.Controls.Add(stack);

                AddFooterButton("Compute Payroll", ButtonKind.Primary, async (s, _) =>
                {
                    if (s is Button b) b.Enabled = false;
                    try
                    {
                        var freq = _cboFreq.SelectedItem?.ToString() ?? "Biweekly";
                        var branchId = (_cboBranch.SelectedItem as BrOpt)?.Id;
                        if (branchId == -1)
                        {
                            var batch = await _api.ComputeAllBranchPeriodsAsync(_start.Value, _end.Value, freq);
                            CreatedPeriodId = batch.Periods.FirstOrDefault()?.PayrollPeriodId;
                            CreatedMultiple = batch.Count > 1;
                            Dialogs.Info(this, batch.Message, "Payroll Computed");
                        }
                        else
                        {
                            var created = await _api.ComputePeriodAsync(_start.Value, _end.Value, freq, branchId);
                            CreatedPeriodId = created.PayrollPeriodId;
                            CreatedMultiple = false;
                        }
                        DialogResult = DialogResult.OK;
                    }
                    catch (Exception ex) { Dialogs.Error(this, "Unable to compute payroll.", ex); }
                    finally { if (s is Button b2) b2.Enabled = true; }
                }, 150);
                AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);

                Load += async (_, _) =>
                {
                    bool hasBranches = Session.IsModuleEnabled(ErpModules.Branches);
                    if (hasBranches)
                    {
                        _cboBranch.Items.Add(new BrOpt(-1, "All Active Branches (1 Run Per Branch)"));
                        try
                        {
                            var brs = await _ops.GetBranchesAsync();
                            foreach (var b in brs.Where(x => x.IsActive).OrderByDescending(x => x.IsHeadOffice).ThenBy(x => x.BranchId))
                                _cboBranch.Items.Add(new BrOpt(b.BranchId, b.IsHeadOffice ? $"{b.BranchCode} — {b.BranchName} (Main)" : $"{b.BranchCode} — {b.BranchName}"));
                        }
                        catch { }
                        _cboBranch.Items.Add(new BrOpt(null, "Company-Wide (Combined Run)"));
                    }
                    else
                    {
                        _cboBranch.Items.Add(new BrOpt(null, "All Employees"));
                    }
                    _cboBranch.SelectedIndex = 0;
                    if (Session.ActiveBranchId.HasValue)
                    {
                        for (int i = 0; i < _cboBranch.Items.Count; i++)
                            if (((BrOpt)_cboBranch.Items[i]!).Id == Session.ActiveBranchId) _cboBranch.SelectedIndex = i;
                    }
                };
            }

            private void SyncEndDate()
            {
                string freq = _cboFreq.SelectedItem?.ToString() ?? "Biweekly";
                _end.Enabled = freq == "SemiMonthly";
                if (freq == "Biweekly")
                    _end.Value = _start.Value.Date.AddDays(13);
                else if (freq == "Monthly")
                    _end.Value = _start.Value.Date.AddMonths(1).AddDays(-1);
                else
                    _end.Value = _start.Value.Date.AddDays(14);
            }
        }

        [System.ComponentModel.DesignerCategory("Code")]
        private sealed class PayrollReviewDialog : DialogBase
        {
            private readonly PayrollPeriod _p;
            private readonly PayrollApiService _api;
            private readonly ComboBox _cboDecision = UiKit.Combo(240);
            private readonly TextBox _txtRemarks = UiKit.TextBox("Approval / return / rejection remarks...", 410);

            public PayrollReviewDialog(PayrollPeriod p, PayrollApiService api) : base($"Administrator Review — {p.PeriodCode}", 470, 340)
            {
                _p = p; _api = api;
                _cboDecision.Items.AddRange(new object[] { "Approve", "Return", "Reject" });
                _cboDecision.SelectedIndex = 0;

                var info = UiKit.Label($"Gross {Theme.Money(p.TotalGross)}  •  EE Statutory {Theme.Money(p.TotalEmployeeContributions + p.TotalWithholdingTax)}  •  Net {Theme.Money(p.TotalNet)}", 9f, Theme.Gold);
                info.AutoSize = true;

                var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
                stack.Controls.Add(info);
                stack.Controls.Add(UiKit.Field("Decision *", _cboDecision, 410));
                stack.Controls.Add(UiKit.Field("Remarks (Required for Return/Reject)", _txtRemarks, 410));
                Body.Controls.Add(stack);

                AddFooterButton("Submit Decision", ButtonKind.Primary, async (s, _) =>
                {
                    if (s is Button b) b.Enabled = false;
                    try
                    {
                        await _api.AdminReviewPeriodAsync(_p.PayrollPeriodId, _cboDecision.SelectedItem?.ToString() ?? "Approve", _txtRemarks.Text.Trim());
                        DialogResult = DialogResult.OK;
                    }
                    catch (Exception ex) { Dialogs.Error(this, "Unable to process review.", ex); }
                    finally { if (s is Button b2) b2.Enabled = true; }
                }, 150);
                AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);
            }
        }

        [System.ComponentModel.DesignerCategory("Code")]
        private sealed class PayrollReleaseDialog : DialogBase
        {
            private readonly PayrollPeriod _p;
            private readonly PayrollApiService _api;
            private readonly ComboBox _cboMethod = UiKit.Combo(190);
            private readonly TextBox _txtRef = UiKit.TextBox("Bank batch / check #", 190);
            private readonly DateTimePicker _dtRel = UiKit.DatePicker(190);
            private readonly TextBox _txtNotes = UiKit.TextBox("Disbursement notes (optional)", 400);

            public PayrollReleaseDialog(PayrollPeriod p, PayrollApiService api) : base($"Release Payroll Funds — {p.PeriodCode}", 470, 410)
            {
                _p = p; _api = api;
                _cboMethod.Items.AddRange(new object[] { PaymentMethods.BankTransfer, PaymentMethods.Cash, PaymentMethods.EWallet });
                _cboMethod.SelectedIndex = 0;
                _txtRef.Text = $"PAYREL-{DateTime.Now:yyyyMMdd}-{p.PayrollPeriodId:D3}";

                var info = UiKit.Label($"Net Disbursed to Employees: {Theme.Money(p.TotalNet)}\nTotal Expense Posted (Gross + ER Contrib): {Theme.Money(p.TotalGross + p.TotalEmployerContributions)}", 9f, Theme.Gold);
                info.AutoSize = true;

                var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
                stack.Controls.Add(info);
                var r1 = new FlowLayoutPanel { Width = 420, Height = 66, Margin = Padding.Empty, WrapContents = false };
                r1.Controls.Add(UiKit.Field("Payment Method", _cboMethod, 190));
                r1.Controls.Add(UiKit.Field("Release Reference # *", _txtRef, 190));
                stack.Controls.Add(r1);
                stack.Controls.Add(UiKit.Field("Release Date", _dtRel, 190));
                stack.Controls.Add(UiKit.Field("Notes", _txtNotes, 400));
                Body.Controls.Add(stack);

                AddFooterButton("Release & Post", ButtonKind.Primary, async (s, _) =>
                {
                    if (s is Button b) b.Enabled = false;
                    try
                    {
                        await _api.ReleasePeriodAsync(_p.PayrollPeriodId, new ReleasePayrollDto
                        {
                            PaymentMethod = _cboMethod.SelectedItem?.ToString() ?? PaymentMethods.BankTransfer,
                            ReleaseReference = _txtRef.Text.Trim(),
                            ReleaseDate = _dtRel.Value,
                            Notes = _txtNotes.Text.Trim()
                        });
                        Dialogs.Info(this, $"Payroll {p.PeriodCode} released and posted to Finance!");
                        DialogResult = DialogResult.OK;
                    }
                    catch (Exception ex) { Dialogs.Error(this, "Unable to release payroll.", ex); }
                    finally { if (s is Button b2) b2.Enabled = true; }
                }, 150);
                AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);
            }
        }

        [System.ComponentModel.DesignerCategory("Code")]
        private sealed class ContributionConfigDialog : DialogBase
        {
            private readonly PayrollApiService _api;
            private readonly NumericUpDown _sssEe = UiKit.Number(0, 50, 2, 130);
            private readonly NumericUpDown _sssEr = UiKit.Number(0, 50, 2, 130);
            private readonly NumericUpDown _sssMin = UiKit.Number(0, 1000000, 2, 130);
            private readonly NumericUpDown _sssMax = UiKit.Number(0, 1000000, 2, 130);
            private readonly NumericUpDown _sssEc = UiKit.Number(0, 5000, 2, 130);
            private readonly NumericUpDown _phRate = UiKit.Number(0, 50, 2, 130);
            private readonly NumericUpDown _phFloor = UiKit.Number(0, 1000000, 2, 130);
            private readonly NumericUpDown _phCeil = UiKit.Number(0, 1000000, 2, 130);
            private readonly NumericUpDown _piEe = UiKit.Number(0, 50, 2, 130);
            private readonly NumericUpDown _piEr = UiKit.Number(0, 50, 2, 130);
            private readonly NumericUpDown _piCap = UiKit.Number(0, 1000000, 2, 130);
            private readonly NumericUpDown _taxExempt = UiKit.Number(0, 1000000, 2, 130);
            private readonly Button _save;

            public ContributionConfigDialog(PayrollApiService api) : base("Statutory Contribution & Tax Configuration", 600, 520)
            {
                _api = api;
                var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
                var r1 = new FlowLayoutPanel { Width = 540, Height = 64, Margin = Padding.Empty, WrapContents = false };
                r1.Controls.Add(UiKit.Field("SSS EE (%)", _sssEe, 125));
                r1.Controls.Add(UiKit.Field("SSS ER (%)", _sssEr, 125));
                r1.Controls.Add(UiKit.Field("SSS Min Credit", _sssMin, 125));
                r1.Controls.Add(UiKit.Field("SSS Max Credit", _sssMax, 125));

                var r2 = new FlowLayoutPanel { Width = 540, Height = 64, Margin = Padding.Empty, WrapContents = false };
                r2.Controls.Add(UiKit.Field("SSS EC/Mo (₱)", _sssEc, 125));
                r2.Controls.Add(UiKit.Field("PhilHealth (%)", _phRate, 125));
                r2.Controls.Add(UiKit.Field("PH Floor (₱)", _phFloor, 125));
                r2.Controls.Add(UiKit.Field("PH Ceiling (₱)", _phCeil, 125));

                var r3 = new FlowLayoutPanel { Width = 540, Height = 64, Margin = Padding.Empty, WrapContents = false };
                r3.Controls.Add(UiKit.Field("Pag-IBIG EE (%)", _piEe, 125));
                r3.Controls.Add(UiKit.Field("Pag-IBIG ER (%)", _piEr, 125));
                r3.Controls.Add(UiKit.Field("Pag-IBIG Cap", _piCap, 125));
                r3.Controls.Add(UiKit.Field("WHT Exempt/Mo", _taxExempt, 125));

                stack.Controls.Add(UiKit.Label("Configured rates apply prospectively while preserving historical payroll deduction records.", 9f, Theme.Muted));
                stack.Controls.Add(r1);
                stack.Controls.Add(r2);
                stack.Controls.Add(r3);
                Body.Controls.Add(stack);

                _save = AddFooterButton("Save Rules", ButtonKind.Primary, OnSave, 130);
                _save.Enabled = Session.IsAdminOrAbove;
                AddFooterButton("Close", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);
            }

            public async Task LoadDataAsync()
            {
                try
                {
                    var bundle = await _api.GetContributionConfigAsync();
                    var c = bundle.Active;
                    _sssEe.Value = c.SssEmployeeRatePercent;
                    _sssEr.Value = c.SssEmployerRatePercent;
                    _sssMin.Value = c.SssMinSalaryCredit;
                    _sssMax.Value = c.SssMaxSalaryCredit;
                    _sssEc.Value = c.SssEcMonthlyAmount;
                    _phRate.Value = c.PhilHealthTotalRatePercent;
                    _phFloor.Value = c.PhilHealthFloor;
                    _phCeil.Value = c.PhilHealthCeiling;
                    _piEe.Value = c.PagIbigEmployeeRatePercent;
                    _piEr.Value = c.PagIbigEmployerRatePercent;
                    _piCap.Value = c.PagIbigSalaryCap;
                    _taxExempt.Value = c.MonthlyTaxExemptThreshold;
                }
                catch { }
            }

            private async void OnSave(object? sender, EventArgs e)
            {
                _save.Enabled = false;
                try
                {
                    await _api.SaveContributionConfigAsync(new PayrollContributionConfig
                    {
                        SssEmployeeRatePercent = _sssEe.Value,
                        SssEmployerRatePercent = _sssEr.Value,
                        SssMinSalaryCredit = _sssMin.Value,
                        SssMaxSalaryCredit = _sssMax.Value,
                        SssEcMonthlyAmount = _sssEc.Value,
                        PhilHealthTotalRatePercent = _phRate.Value,
                        PhilHealthFloor = _phFloor.Value,
                        PhilHealthCeiling = _phCeil.Value,
                        PagIbigEmployeeRatePercent = _piEe.Value,
                        PagIbigEmployerRatePercent = _piEr.Value,
                        PagIbigSalaryCap = _piCap.Value,
                        MonthlyTaxExemptThreshold = _taxExempt.Value,
                        EffectiveFrom = DateTime.UtcNow
                    });
                    Dialogs.Info(this, "Statutory contribution configuration updated.");
                    DialogResult = DialogResult.OK;
                }
                catch (Exception ex) { Dialogs.Error(this, "Unable to save contribution configuration.", ex); }
                finally { _save.Enabled = true; }
            }
        }

        [System.ComponentModel.DesignerCategory("Code")]
        private sealed class GrantLoanDialog : DialogBase
        {
            private readonly HrApiService _hr;
            private readonly PayrollApiService _pay;
            private readonly ComboBox _cboEmp = UiKit.Combo(400);
            private readonly ComboBox _cboType = UiKit.Combo(190);
            private readonly NumericUpDown _numPrincipal = UiKit.Number(1, 10000000, 2, 190, 1000m);
            private readonly NumericUpDown _numInstallment = UiKit.Number(1, 10000000, 2, 190, 500m);
            private readonly TextBox _txtNotes = UiKit.TextBox("Optional reason / remarks", 400);
            private sealed record EmpOpt(int Id, string Name) { public override string ToString() => Name; }

            public GrantLoanDialog(HrApiService hr, PayrollApiService pay) : base("Grant Employee Loan / Advance", 470, 420)
            {
                _hr = hr; _pay = pay;
                _cboType.Items.AddRange(new object[] { "Cash Advance", "Company Loan", "SSS Loan", "Pag-IBIG Loan" });
                _cboType.SelectedIndex = 0;

                var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
                stack.Controls.Add(UiKit.Field("Employee *", _cboEmp, 400));
                var r1 = new FlowLayoutPanel { Width = 420, Height = 66, Margin = Padding.Empty, WrapContents = false };
                r1.Controls.Add(UiKit.Field("Loan Type", _cboType, 190));
                r1.Controls.Add(UiKit.Field("Principal Amount (₱) *", _numPrincipal, 190));
                stack.Controls.Add(r1);
                stack.Controls.Add(UiKit.Field("Deduction Per Payroll (₱) *", _numInstallment, 190));
                stack.Controls.Add(UiKit.Field("Notes", _txtNotes, 400));
                Body.Controls.Add(stack);

                AddFooterButton("Grant Loan", ButtonKind.Primary, async (s, _) =>
                {
                    if (_cboEmp.SelectedItem is not EmpOpt emp) { Dialogs.Warn(this, "Select an employee."); return; }
                    if (s is Button b) b.Enabled = false;
                    try
                    {
                        await _pay.CreateLoanAsync(new CreateEmployeeLoanDto
                        {
                            EmployeeId = emp.Id,
                            LoanType = _cboType.SelectedItem?.ToString() ?? "Cash Advance",
                            PrincipalAmount = _numPrincipal.Value,
                            InstallmentAmount = _numInstallment.Value,
                            Notes = _txtNotes.Text.Trim()
                        });
                        DialogResult = DialogResult.OK;
                    }
                    catch (Exception ex) { Dialogs.Error(this, "Unable to grant loan.", ex); }
                    finally { if (s is Button b2) b2.Enabled = true; }
                }, 130);
                AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);

                Load += async (_, _) =>
                {
                    try
                    {
                        var emps = await _hr.GetEmployeesAsync(activeOnly: true);
                        foreach (var emp in emps) _cboEmp.Items.Add(new EmpOpt(emp.EmployeeId, $"{emp.FullName} ({emp.EmployeeCode})"));
                        if (_cboEmp.Items.Count > 0) _cboEmp.SelectedIndex = 0;
                    }
                    catch (Exception ex) { Dialogs.Error(this, "Unable to load employees.", ex); }
                };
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
                _cboStatus.Items.AddRange(new object[] { "Present", "Half-Day", "Absent", "On Leave" });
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
                    try
                    {
                        var emps = await _hr.GetEmployeesAsync(activeOnly: true);
                        foreach (var emp in emps) _cboEmp.Items.Add(new EmpOpt(emp.EmployeeId, $"{emp.FullName} ({emp.EmployeeCode})"));
                        if (_cboEmp.Items.Count > 0) _cboEmp.SelectedIndex = 0;
                    }
                    catch (Exception ex) { Dialogs.Error(this, "Unable to load employees.", ex); }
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
