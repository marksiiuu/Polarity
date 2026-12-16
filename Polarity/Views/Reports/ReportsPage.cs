using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    [System.ComponentModel.DesignerCategory("Code")]
    public class ReportsPage : PageBase
    {
        private readonly ReportApiService _api = new();
        private readonly ComboBox _cboType = UiKit.Combo(200);
        private readonly ComboBox _cboPreset = UiKit.Combo(120);
        private readonly DateTimePicker _dtFrom = UiKit.DatePicker(112);
        private readonly DateTimePicker _dtTo = UiKit.DatePicker(112);
        private readonly TextBox _txtSearch = UiKit.SearchBox("Filter results…", 165);

        private readonly Label[] _cardTitles = new Label[4];
        private readonly Label[] _cardValues = new Label[4];
        private readonly Label _lblQuickSummary = UiKit.Label("Loading quick summary…", 9f, Theme.Text, true);
        private readonly LinkLabel[] _detailLinks = new LinkLabel[4];
        private readonly Panel _chartPanel = new();
        private readonly DataGridView _grid = UiKit.Grid();
        private readonly GridPager _pager;

        private ReportDataDto? _current;

        private record ReportTypeOpt(string Key, string Label) { public override string ToString() => Label; }

        public ReportsPage()
            : base("Reports", "Generate business reports with charts, date filters, PDF export, and print.")
        {
            AddActions(
                UiKit.Button("Export PDF", ButtonKind.Primary, 115, OnExportPdf),
                UiKit.Button("Print", ButtonKind.Secondary, 85, OnPrint),
                UiKit.Button("Audit Logs", ButtonKind.Secondary, 105, OnOpenAuditLogs),
                UiKit.Button("↻ Generate", ButtonKind.Secondary, 110, async (_, _) => await LoadAsync())
            );

            var cards = new Panel[4];
            for (int i = 0; i < 4; i++)
            {
                Color accent = i switch
                {
                    0 => Theme.Success,
                    1 => Theme.Danger,
                    2 => Theme.Info,
                    _ => Theme.Gold
                };
                cards[i] = UiKit.SummaryCard(
                    i switch { 0 => "Income", 1 => "Expenses", 2 => "Quick Data Summary", _ => "Profit" },
                    out _cardValues[i], out _cardTitles[i], accent);
            }
            SetCards(cards);

            _cboType.Width = 290;
            _cboType.DropDownWidth = 350;
            _cboType.Items.Add(new ReportTypeOpt("summary", "Summary — All Modules Overview"));
            _cboType.Items.Add(new ReportTypeOpt("pending_modules", "Pending — All Pending Reports (Each Module)"));
            _cboType.Items.Add(new ReportTypeOpt("approved_modules", "Approved — All Approved Reports (Each Module)"));
            _cboType.Items.Add(new ReportTypeOpt("sales", "Sales — Sales Summary"));
            if (Session.IsManagerOrAbove)
            {
                _cboType.Items.Add(new ReportTypeOpt("sales_by_product", "Sales — Sales by Product"));
                _cboType.Items.Add(new ReportTypeOpt("sales_by_employee", "Sales — Sales by Employee"));
                if (Session.IsModuleEnabled(ErpModules.Branches))
                    _cboType.Items.Add(new ReportTypeOpt("sales_by_branch", "Sales — Sales by Branch"));
            }

            _cboType.Items.Add(new ReportTypeOpt("inventory", "Inventory — Valuation & Stock"));
            if (Session.IsModuleEnabled(ErpModules.Inventory))
            {
                _cboType.Items.Add(new ReportTypeOpt("stock_movements", "Inventory — Stock Movements"));
                _cboType.Items.Add(new ReportTypeOpt("low_stock", "Inventory — Low Stock Alerts"));
            }
            if (Session.IsManagerOrAbove && Session.IsModuleEnabled(ErpModules.Finance))
                _cboType.Items.Add(new ReportTypeOpt("product_profitability", "Inventory — Product Profitability"));

            _cboType.Items.Add(new ReportTypeOpt("audit_logs", "Audit Logs — All System Movements"));
            if (Session.IsManagerOrAbove)
            {
                _cboType.Items.Add(new ReportTypeOpt("approvals", "Approvals — Workflow & SLA Summary"));
                _cboType.Items.Add(new ReportTypeOpt("user_activity", "System — User Activity"));
                _cboType.Items.Add(new ReportTypeOpt("voided_transactions", "System — Voided & Cancelled Tx"));
            }

            if (Session.IsManagerOrAbove && Session.IsModuleEnabled(ErpModules.Procurement))
            {
                _cboType.Items.Add(new ReportTypeOpt("procurement", "Procurement — Purchase Orders"));
                _cboType.Items.Add(new ReportTypeOpt("supplier_purchases", "Procurement — Supplier Purchases"));
                _cboType.Items.Add(new ReportTypeOpt("purchase_cost_history", "Procurement — Purchase Cost History"));
                _cboType.Items.Add(new ReportTypeOpt("procurement_approvals", "Procurement — Approval History"));
            }
            if (Session.IsModuleEnabled(ErpModules.Deliveries))
                _cboType.Items.Add(new ReportTypeOpt("deliveries", "Operations — Delivery Report"));

            if (Session.IsManagerOrAbove && Session.IsModuleEnabled(ErpModules.Finance))
            {
                _cboType.Items.Add(new ReportTypeOpt("finance", "Finance — Transaction Ledger"));
                _cboType.Items.Add(new ReportTypeOpt("income_statement", "Finance — Income Statement (P&L)"));
                _cboType.Items.Add(new ReportTypeOpt("income_breakdown", "Finance — Income Breakdown"));
                _cboType.Items.Add(new ReportTypeOpt("expense_breakdown", "Finance — Expense Breakdown"));
                _cboType.Items.Add(new ReportTypeOpt("cash_flow", "Finance — Cash Flow Statement"));
                _cboType.Items.Add(new ReportTypeOpt("ar_aging", "Finance — Accounts Receivable Aging"));
                _cboType.Items.Add(new ReportTypeOpt("ap_aging", "Finance — Accounts Payable Aging"));
                if (Session.IsModuleEnabled(ErpModules.Branches))
                    _cboType.Items.Add(new ReportTypeOpt("branch_profitability", "Finance — Branch Profitability"));
                _cboType.Items.Add(new ReportTypeOpt("vat", "Finance — VAT & Tax Summary"));
            }

            if (Session.IsManagerOrAbove && Session.IsModuleEnabled(ErpModules.Payroll))
            {
                _cboType.Items.Add(new ReportTypeOpt("payroll", "Payroll — Payroll Summary"));
                _cboType.Items.Add(new ReportTypeOpt("payroll_deductions", "Payroll — Deductions Breakdown"));
                _cboType.Items.Add(new ReportTypeOpt("sss_contributions", "Payroll — SSS Contributions"));
                _cboType.Items.Add(new ReportTypeOpt("philhealth_contributions", "Payroll — PhilHealth Contributions"));
                _cboType.Items.Add(new ReportTypeOpt("pagibig_contributions", "Payroll — Pag-IBIG Contributions"));
                _cboType.Items.Add(new ReportTypeOpt("withholding_tax", "Payroll — BIR Withholding Tax"));
                _cboType.Items.Add(new ReportTypeOpt("payroll_approvals", "Payroll — Approval History"));
                _cboType.Items.Add(new ReportTypeOpt("unreleased_payroll", "Payroll — Unreleased Payroll"));
            }

            if (Session.IsManagerOrAbove)
            {
                _cboType.Items.Add(new ReportTypeOpt("employees", "HR — Employee Summary"));
                _cboType.Items.Add(new ReportTypeOpt("hiring_history", "HR — Hiring History"));
                _cboType.Items.Add(new ReportTypeOpt("termination_history", "HR — Termination History"));
                _cboType.Items.Add(new ReportTypeOpt("employees_by_dept", "HR — Employees per Department"));
                if (Session.IsModuleEnabled(ErpModules.Branches))
                    _cboType.Items.Add(new ReportTypeOpt("employees_by_branch", "HR — Employees per Branch"));
            }
            _cboType.SelectedIndex = 0;
            _cboType.SelectedIndexChanged += async (_, _) => await LoadAsync();

            _cboPreset.Items.AddRange(new object[] { "Daily (Today)", "Weekly (7d)", "Monthly (30d)", "Yearly (1y)", "Custom" });
            _cboPreset.SelectedIndex = 2;
            _cboPreset.SelectedIndexChanged += OnPresetChanged;

            _dtFrom.Value = DateTime.Today.AddDays(-30);
            _dtTo.Value = DateTime.Today;

            var btnApply = UiKit.Button("Apply", ButtonKind.Secondary, 95, async (_, _) => await LoadAsync());
            AddFilters(
                _cboType, _cboPreset,
                UiKit.FilterLabel("From:", _dtFrom), _dtFrom,
                UiKit.FilterLabel("To:", _dtTo), _dtTo,
                _txtSearch, btnApply);

            var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Theme.Navy };
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            split.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
            split.RowStyles.Add(new RowStyle(SizeType.Absolute, 145));
            split.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var summaryStrip = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Card,
                Margin = new Padding(0, 0, 0, 10),
                Padding = new Padding(12, 8, 12, 8)
            };
            summaryStrip.Paint += (_, e) =>
            {
                using var pen = new Pen(Theme.Border, 1);
                e.Graphics.DrawRectangle(pen, 0, 0, summaryStrip.Width - 1, summaryStrip.Height - 1);
            };
            _lblQuickSummary.Location = new Point(12, 7);
            _lblQuickSummary.AutoSize = true;
            _lblQuickSummary.ForeColor = Theme.Gold;
            summaryStrip.Controls.Add(_lblQuickSummary);

            var detailFlow = new FlowLayoutPanel
            {
                Location = new Point(10, 31),
                Size = new Size(920, 26),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = Theme.Card,
                WrapContents = false,
                Margin = Padding.Empty
            };
            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                var lnk = new LinkLabel
                {
                    AutoSize = true,
                    Font = Theme.Font(8.5f),
                    LinkColor = Theme.Text,
                    ActiveLinkColor = Theme.Gold,
                    VisitedLinkColor = Theme.Text,
                    LinkBehavior = LinkBehavior.HoverUnderline,
                    Margin = new Padding(0, 2, 18, 0),
                    Visible = false
                };
                lnk.Click += (_, _) => OnDetailMetricClicked(idx);
                _detailLinks[i] = lnk;
                detailFlow.Controls.Add(lnk);
            }
            summaryStrip.Controls.Add(detailFlow);

            var chartSec = UiKit.Section("Report Chart", null, out var chartBody);
            chartSec.Margin = new Padding(0, 0, 0, 10);
            _chartPanel.Dock = DockStyle.Fill;
            _chartPanel.BackColor = Theme.Card;
            _chartPanel.Paint += DrawChart;
            _chartPanel.Resize += (_, _) => _chartPanel.Invalidate();
            chartBody.Controls.Add(_chartPanel);

            split.Controls.Add(summaryStrip, 0, 0);
            split.Controls.Add(chartSec, 0, 1);
            split.Controls.Add(_grid, 0, 2);

            SetContent(split);
            _pager = new GridPager(_grid);
            SetFooter(_pager);
        }

        private void OnPresetChanged(object? sender, EventArgs e)
        {
            switch (_cboPreset.SelectedIndex)
            {
                case 0: _dtFrom.Value = DateTime.Today; _dtTo.Value = DateTime.Today; break;
                case 1: _dtFrom.Value = DateTime.Today.AddDays(-7); _dtTo.Value = DateTime.Today; break;
                case 2: _dtFrom.Value = DateTime.Today.AddDays(-30); _dtTo.Value = DateTime.Today; break;
                case 3: _dtFrom.Value = DateTime.Today.AddYears(-1); _dtTo.Value = DateTime.Today; break;
            }
        }

        public override async Task LoadAsync()
        {
            if (_dtFrom.Value.Date > _dtTo.Value.Date)
            {
                Dialogs.Warn(this, "'From' date cannot be later than 'To' date.");
                return;
            }
            var opt = _cboType.SelectedItem as ReportTypeOpt ?? new ReportTypeOpt("sales", "Sales Report");
            ShowLoading($"Generating {opt.Label}…");
            try
            {
                _current = await _api.GetReportAsync(opt.Key, _dtFrom.Value, _dtTo.Value, _txtSearch.Text.Trim(), Session.ActiveBranchId);

                var ex = _current.ExecutiveSummary;
                string branchBadge = string.IsNullOrWhiteSpace(Session.ActiveBranchName) ? "All Branches" : Session.ActiveBranchName;

                if (_current.Cards.Count > 0)
                {
                    for (int i = 0; i < 4; i++)
                    {
                        if (i < _current.Cards.Count)
                        {
                            string lbl = _current.Cards[i].Label;
                            _cardTitles[i].Text = lbl.ToUpperInvariant();
                            _cardValues[i].Text = _current.Cards[i].Value;
                            _cardValues[i].ForeColor = ResolveCardAccent(lbl, i);
                        }
                        else
                        {
                            _cardTitles[i].Text = "";
                            _cardValues[i].Text = "—";
                            _cardValues[i].ForeColor = Theme.Muted;
                        }
                    }
                }
                else if (ex != null)
                {
                    if (ex.IncludeFinancials)
                    {
                        _cardTitles[0].Text = "INCOME (PERIOD)";
                        _cardValues[0].Text = Theme.Money(ex.Income);
                        _cardValues[0].ForeColor = Theme.Success;

                        _cardTitles[1].Text = "EXPENSES (PERIOD)";
                        _cardValues[1].Text = Theme.Money(ex.Expenses);
                        _cardValues[1].ForeColor = Theme.Danger;

                        _cardTitles[2].Text = "QUICK SUMMARY (SOLD / APR)";
                        _cardValues[2].Text = Session.IsModuleEnabled(ErpModules.Procurement)
                            ? $"{ex.ProductsSoldUnits:#,##0.##} Sold • {ex.ApprovedOrdersCount:#,##0} Apr POs"
                            : $"{ex.ProductsSoldUnits:#,##0.##} Sold • {ex.ApprovedProductsCount:#,##0} SKUs";
                        _cardValues[2].ForeColor = Theme.Info;

                        _cardTitles[3].Text = "NET PROFIT (PERIOD)";
                        _cardValues[3].Text = Theme.Money(ex.Profit);
                        _cardValues[3].ForeColor = ex.Profit >= 0 ? Theme.Gold : Theme.Danger;
                    }
                    else
                    {
                        _cardTitles[0].Text = "SALES INCOME (PERIOD)";
                        _cardValues[0].Text = Theme.Money(ex.Income);
                        _cardValues[0].ForeColor = Theme.Success;

                        _cardTitles[1].Text = "PRODUCTS SOLD";
                        _cardValues[1].Text = $"{ex.ProductsSoldUnits:#,##0.##} units";
                        _cardValues[1].ForeColor = Theme.Info;

                        _cardTitles[2].Text = "ACTIVE PRODUCTS";
                        _cardValues[2].Text = $"{ex.ApprovedProductsCount:#,##0} SKUs";
                        _cardValues[2].ForeColor = Theme.Text;

                        _cardTitles[3].Text = "SALES TRANSACTIONS";
                        _cardValues[3].Text = $"{ex.SalesTransactions:#,##0} orders";
                        _cardValues[3].ForeColor = Theme.Gold;
                    }
                }

                _lblQuickSummary.Text = ex != null
                    ? (ex.IncludeFinancials
                        ? $"[{branchBadge}]  SUMMARY:  Income: {Theme.Money(ex.Income)}  |  Expenses: {Theme.Money(ex.Expenses)}  |  Net Profit: {Theme.Money(ex.Profit)}  |  {ex.QuickSummaryText}"
                        : $"[{branchBadge}]  SUMMARY:  Sales: {Theme.Money(ex.Income)}  |  {ex.QuickSummaryText}")
                    : $"[{branchBadge}]  {_current.Title}";

                for (int i = 0; i < 4; i++)
                {
                    if (i < _current.Cards.Count)
                    {
                        _detailLinks[i].Text = $"{_current.Cards[i].Label}: {_current.Cards[i].Value}";
                        _detailLinks[i].Tag = _current.Cards[i].Label;
                        _detailLinks[i].Visible = true;
                    }
                    else
                    {
                        _detailLinks[i].Visible = false;
                    }
                }

                _grid.Columns.Clear();
                _grid.ScrollBars = ScrollBars.Both;
                _grid.ShowCellToolTips = true;
                _grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCells;
                foreach (var c in _current.Columns)
                {
                    int idx = _grid.Columns.Add(c.Key, c.Header);
                    var col = _grid.Columns[idx];
                    if (c.Key is "items" or "details" or "notes")
                    {
                        col.MinimumWidth = 230;
                        col.FillWeight = 220f;
                        col.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
                        col.DefaultCellStyle.Padding = new Padding(4, 4, 4, 4);
                    }
                    else if (c.Key is "cls" or "tax" or "act" or "by" or "cby" or "rby" or "sup" or "cust" or "party")
                    {
                        col.MinimumWidth = 135;
                        col.FillWeight = 125f;
                    }
                    else
                    {
                        col.MinimumWidth = 95;
                        col.FillWeight = 90f;
                    }
                }

                var rows = _current.Rows.Select(r =>
                    _current.Columns.Select(c => (object)(r.TryGetValue(c.Key, out var v) ? v : "")).ToArray()
                ).ToList();
                _pager.SetRows(rows);
                if (_grid.Columns.Contains("status"))
                    UiKit.ColorStatusColumn(_grid, "status");
                _chartPanel.Invalidate();

                if (_current.Rows.Count == 0) ShowEmpty("No records match the selected report criteria.");
                else HideState();
            }
            catch (Exception ex) { ShowError("Unable to generate report: " + ex.Message, LoadAsync); }
        }

        private static Color ResolveCardAccent(string label, int index)
        {
            if (label.Contains("Pending", StringComparison.OrdinalIgnoreCase) ||
                label.Contains("Low", StringComparison.OrdinalIgnoreCase) ||
                label.Contains("Voided", StringComparison.OrdinalIgnoreCase) ||
                label.Contains("Overdue", StringComparison.OrdinalIgnoreCase) ||
                label.Contains("Expense", StringComparison.OrdinalIgnoreCase))
                return Theme.Warning;
            if (label.Contains("Approved", StringComparison.OrdinalIgnoreCase) ||
                label.Contains("Completed", StringComparison.OrdinalIgnoreCase) ||
                label.Contains("Sales", StringComparison.OrdinalIgnoreCase) ||
                label.Contains("Revenue", StringComparison.OrdinalIgnoreCase))
                return Theme.Success;
            if (label.Contains("Value", StringComparison.OrdinalIgnoreCase) ||
                label.Contains("Profit", StringComparison.OrdinalIgnoreCase))
                return Theme.Gold;
            return index switch { 0 => Theme.Info, 1 => Theme.Warning, 2 => Theme.Success, _ => Theme.Gold };
        }

        private void OnDetailMetricClicked(int cardIndex)
        {
            if (_current == null || _current.Rows.Count == 0) return;
            var label = _detailLinks[cardIndex].Tag as string;
            if (string.IsNullOrWhiteSpace(label)) return;

            string? statusFilter = label switch
            {
                var l when l.Contains("Approved", StringComparison.OrdinalIgnoreCase) => "Approved",
                var l when l.Contains("Pending", StringComparison.OrdinalIgnoreCase) => "Pending",
                var l when l.Contains("Rejected", StringComparison.OrdinalIgnoreCase) => "Rejected",
                var l when l.Contains("Submitted", StringComparison.OrdinalIgnoreCase) => "",
                _ => null
            };
            if (statusFilter == null) return;

            var rows = _current.Rows
                .Where(r => string.IsNullOrEmpty(statusFilter) || r.Values.Any(v => v.Contains(statusFilter, StringComparison.OrdinalIgnoreCase)))
                .Select(r => _current.Columns.Select(c => (object)(r.TryGetValue(c.Key, out var v) ? v : "")).ToArray())
                .ToList();
            _pager.SetRows(rows);
        }

        private string DateRangeLabel =>
            string.IsNullOrWhiteSpace(Session.ActiveBranchName)
                ? $"{_dtFrom.Value:yyyy-MM-dd} to {_dtTo.Value:yyyy-MM-dd} (All Branches Consolidated)"
                : $"{_dtFrom.Value:yyyy-MM-dd} to {_dtTo.Value:yyyy-MM-dd} ({Session.ActiveBranchName})";

        private async void OnOpenAuditLogs(object? sender, EventArgs e)
        {
            for (int i = 0; i < _cboType.Items.Count; i++)
            {
                if (_cboType.Items[i] is ReportTypeOpt opt && opt.Key == "audit_logs")
                {
                    if (_cboType.SelectedIndex == i) await LoadAsync();
                    else _cboType.SelectedIndex = i;
                    return;
                }
            }
        }

        private void OnExportPdf(object? sender, EventArgs e)
        {
            if (_current == null)
            {
                Dialogs.Warn(this, "Generate a report before exporting to PDF.");
                return;
            }
            try
            {
                using var sfd = new SaveFileDialog
                {
                    Filter = "PDF Files (*.pdf)|*.pdf",
                    FileName = $"{ReportExport.SanitizeFileName(_current.Title)}_{DateTime.Now:yyyyMMdd}.pdf"
                };
                if (sfd.ShowDialog(this) != DialogResult.OK) return;
                ReportExport.ExportPdf(sfd.FileName, _current, DateRangeLabel);
                Dialogs.Info(this, $"PDF report exported cleanly to:\n{sfd.FileName}");
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Unable to export PDF report.", ex);
            }
        }

        private void OnPrint(object? sender, EventArgs e)
        {
            if (_current == null)
            {
                Dialogs.Warn(this, "Generate a report before printing.");
                return;
            }
            try
            {
                ReportExport.PrintReport(this, _current, DateRangeLabel);
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Unable to open print preview.", ex);
            }
        }

        private void DrawChart(object? sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int w = _chartPanel.ClientSize.Width, h = _chartPanel.ClientSize.Height;
            if (_current == null || _current.Chart.Count == 0 || w < 100 || h < 60) return;

            int left = 64, right = 18, top = 10, bottom = 26;
            int plotW = w - left - right, plotH = h - top - bottom;
            decimal max = _current.Chart.Max(x => x.Value);
            if (max <= 0) max = 100;

            using var gridPen = new Pen(Theme.Border, 1);
            using var lblBrush = new SolidBrush(Theme.Muted);
            using var barBrush = new SolidBrush(Theme.Gold);
            using var lblFont = Theme.Font(8);

            for (int i = 0; i <= 2; i++)
            {
                int y = top + i * plotH / 2;
                g.DrawLine(gridPen, left, y, w - right, y);
                decimal v = max * (2 - i) / 2m;
                g.DrawString(v >= 1000 ? $"{v / 1000m:0.#}k" : $"{v:0.#}", lblFont, lblBrush, 4, y - 7);
            }

            int n = _current.Chart.Count;
            float slot = (float)plotW / n;
            float bw = Math.Max(10, Math.Min(38, slot * 0.55f));
            for (int i = 0; i < n; i++)
            {
                var b = _current.Chart[i];
                float bh = (float)(b.Value / max) * plotH;
                float x = left + i * slot + (slot - bw) / 2f;
                if (bh > 0) g.FillRectangle(barBrush, x, top + plotH - bh, bw, bh);

                string lbl = b.Label.Length > 10 ? b.Label[..9] + "…" : b.Label;
                g.DrawString(lbl, lblFont, lblBrush, x, top + plotH + 6);
            }
        }
    }
}

 