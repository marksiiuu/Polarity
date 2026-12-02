using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.WinForms.Services;

namespace Polarity.WinForms.Ui
{
    public class FinancePage : PageBase
    {
        private readonly FinanceApiService _api = new();
        private enum ViewMode { Transactions, Payables, Receivables, Payments }
        private ViewMode _mode = ViewMode.Transactions;

        private Label _lblIncome = null!;
        private Label _lblExpense = null!;
        private Label _lblNet = null!;
        private Label _lblPayables = null!;
        private Label _lblReceivables = null!;

        private ComboBox _cboView = null!;
        private DateTimePicker _dtFrom = null!;
        private DateTimePicker _dtTo = null!;
        private TextBox _txtSearch = null!;
        private Panel _chartPanel = null!;
        private DataGridView _grid = null!;
        private GridPager _pager = null!;

        private List<CashFlowPoint> _cashFlow = new();

        public FinancePage()
            : base("Finance Management", "Track income, expenses, cash flow, accounts payable/receivable, and payment records.")
        {
            AddActions(
                UiKit.Button("+ Record Expense", ButtonKind.Primary, 155, OnRecordExpense),
                UiKit.Button("+ Add Payable", ButtonKind.Secondary, 130, OnAddPayable),
                UiKit.Button("+ Add Receivable", ButtonKind.Secondary, 145, OnAddReceivable),
                UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync())
            );

            SetCards(
                UiKit.SummaryCard("Total Income", out _lblIncome, out _, Theme.Success),
                UiKit.SummaryCard("Total Expenses", out _lblExpense, out _, Theme.Danger),
                UiKit.SummaryCard("Net Cash Flow", out _lblNet, out _, Theme.Gold),
                UiKit.SummaryCard("Accounts Payable", out _lblPayables, out _, Theme.Warning),
                UiKit.SummaryCard("Accounts Receivable", out _lblReceivables, out _, Theme.Info)
            );

            _cboView = UiKit.Combo(200);
            _cboView.Items.AddRange(new object[] { "Transaction Ledger", "Accounts Payable", "Accounts Receivable", "Payment History" });
            _cboView.SelectedIndex = 0;
            _cboView.SelectedIndexChanged += async (_, _) => { _mode = (ViewMode)_cboView.SelectedIndex; await LoadAsync(); };

            _dtFrom = UiKit.DatePicker(120); _dtFrom.Value = DateTime.Today.AddMonths(-3);
            _dtTo = UiKit.DatePicker(120); _dtTo.Value = DateTime.Today;
            _txtSearch = UiKit.SearchBox("Search category, ref, description…", 240);
            var btnApply = UiKit.Button("Apply", ButtonKind.Secondary, 85, async (_, _) => await LoadAsync());
            AddFilters(_cboView, _dtFrom, _dtTo, _txtSearch, btnApply);

            // Split: top Cash Flow chart (180px), bottom DataGridView
            var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Navy };
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            split.RowStyles.Add(new RowStyle(SizeType.Absolute, 185));
            split.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var chartSec = UiKit.Section("6-Month Cash Flow (Income vs. Expenses)", null, out var chartBody);
            chartSec.Margin = new Padding(0, 0, 0, 12);
            _chartPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Card };
            _chartPanel.Paint += DrawCashFlowChart;
            _chartPanel.Resize += (_, _) => _chartPanel.Invalidate();
            chartBody.Controls.Add(_chartPanel);

            _grid = UiKit.Grid();
            _grid.CellContentClick += OnGridClick;

            split.Controls.Add(chartSec, 0, 0);
            split.Controls.Add(_grid, 0, 1);

            SetContent(split);
            _pager = new GridPager(_grid);
            SetFooter(_pager);
        }

        public override async Task LoadAsync()
        {
            ShowLoading("Loading financial records…");
            try
            {
                var summary = await _api.GetSummaryAsync(_dtFrom.Value.Date, _dtTo.Value.Date.AddDays(1));
                _lblIncome.Text = Theme.Money(summary.TotalIncome);
                _lblExpense.Text = Theme.Money(summary.TotalExpenses);
                _lblNet.Text = Theme.Money(summary.NetCashFlow);
                _lblNet.ForeColor = summary.NetCashFlow >= 0 ? Theme.Gold : Theme.Danger;
                _lblPayables.Text = Theme.Money(summary.OutstandingPayables);
                _lblReceivables.Text = Theme.Money(summary.OutstandingReceivables);

                _cashFlow = summary.MonthlyCashFlow;
                _chartPanel.Invalidate();

                ConfigureColumns();

                if (_mode == ViewMode.Transactions)
                {
                    var txs = await _api.GetTransactionsAsync(_dtFrom.Value.Date, _dtTo.Value.Date.AddDays(1), null, _txtSearch.Text.Trim());
                    _pager.SetRows(txs.Select(t => new object[]
                    {
                        t.TransactionDate.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                        t.TransactionType, t.Category, t.Reference ?? "—",
                        t.PaymentMethod ?? "—", Theme.Money(t.Amount), t.Description ?? "", t.CreatedBy ?? ""
                    }).ToList());
                    if (txs.Count == 0) ShowEmpty("No financial transactions in this date range."); else HideState();
                }
                else if (_mode == ViewMode.Payables)
                {
                    var list = await _api.GetPayablesAsync();
                    _pager.SetRows(list.Select(a => new object[]
                    {
                        a.ReferenceNumber, a.SupplierName, a.IssueDate.ToLocalTime().ToString("yyyy-MM-dd"),
                        a.DueDate.ToLocalTime().ToString("yyyy-MM-dd"),
                        Theme.Money(a.TotalAmount), Theme.Money(a.PaidAmount),
                        Theme.Money(a.TotalAmount - a.PaidAmount), a.Status,
                        a.Status == BalanceStatus.Paid ? "—" : "Pay"
                    }).ToList(), list.Select(a => (object?)a).ToList());
                    if (list.Count == 0) ShowEmpty("No accounts payable records."); else HideState();
                }
                else if (_mode == ViewMode.Receivables)
                {
                    var list = await _api.GetReceivablesAsync();
                    _pager.SetRows(list.Select(a => new object[]
                    {
                        a.ReferenceNumber, a.CustomerName, a.IssueDate.ToLocalTime().ToString("yyyy-MM-dd"),
                        a.DueDate.ToLocalTime().ToString("yyyy-MM-dd"),
                        Theme.Money(a.TotalAmount), Theme.Money(a.PaidAmount),
                        Theme.Money(a.TotalAmount - a.PaidAmount), a.Status,
                        a.Status == BalanceStatus.Paid ? "—" : "Collect"
                    }).ToList(), list.Select(a => (object?)a).ToList());
                    if (list.Count == 0) ShowEmpty("No accounts receivable records."); else HideState();
                }
                else
                {
                    var list = await _api.GetPaymentsAsync();
                    _pager.SetRows(list.Select(p => new object[]
                    {
                        p.PaymentNumber, p.PaymentDate.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                        p.TargetType, p.TargetReference, p.PaymentMethod, Theme.Money(p.Amount),
                        p.Reference ?? "—", p.RecordedBy
                    }).ToList());
                    if (list.Count == 0) ShowEmpty("No payment records yet."); else HideState();
                }
            }
            catch (Exception ex) { ShowError("Unable to load finance data: " + ex.Message, LoadAsync); }
        }

        private void ConfigureColumns()
        {
            _grid.Columns.Clear();
            if (_mode == ViewMode.Transactions)
            {
                _grid.Columns.Add("Date", "Date");
                _grid.Columns.Add("Type", "Type");
                _grid.Columns.Add("Category", "Category");
                _grid.Columns.Add("Ref", "Reference");
                _grid.Columns.Add("Method", "Method");
                _grid.Columns.Add("Amount", "Amount");
                _grid.Columns.Add("Desc", "Description");
                _grid.Columns.Add("By", "Recorded By");
            }
            else if (_mode == ViewMode.Payables || _mode == ViewMode.Receivables)
            {
                _grid.Columns.Add("Ref", "Ref #");
                _grid.Columns.Add("Party", _mode == ViewMode.Payables ? "Supplier" : "Customer");
                _grid.Columns.Add("Issued", "Issue Date");
                _grid.Columns.Add("Due", "Due Date");
                _grid.Columns.Add("Total", "Total");
                _grid.Columns.Add("Paid", "Paid");
                _grid.Columns.Add("Balance", "Balance");
                _grid.Columns.Add("Status", "Status");
                UiKit.ColorStatusColumn(_grid, "Status");
                _grid.Columns.Add(UiKit.GridButton("Action", "", 85));
            }
            else
            {
                _grid.Columns.Add("PayNo", "Payment #");
                _grid.Columns.Add("Date", "Date");
                _grid.Columns.Add("Type", "Type");
                _grid.Columns.Add("Target", "Target Ref");
                _grid.Columns.Add("Method", "Method");
                _grid.Columns.Add("Amount", "Amount");
                _grid.Columns.Add("Ref", "External Ref");
                _grid.Columns.Add("By", "Recorded By");
            }
        }

        private async void OnGridClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Columns[e.ColumnIndex].Name != "Action") return;
            var tag = _grid.Rows[e.RowIndex].Tag;
            if (tag is AccountPayable ap && ap.Status != BalanceStatus.Paid)
            {
                using var dlg = new RecordPaymentDialog("AP", ap.AccountPayableId, ap.ReferenceNumber, ap.SupplierName, ap.TotalAmount - ap.PaidAmount);
                if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
            }
            else if (tag is AccountReceivable ar && ar.Status != BalanceStatus.Paid)
            {
                using var dlg = new RecordPaymentDialog("AR", ar.AccountReceivableId, ar.ReferenceNumber, ar.CustomerName, ar.TotalAmount - ar.PaidAmount);
                if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
            }
        }

        private async void OnRecordExpense(object? sender, EventArgs e)
        {
            using var dlg = new RecordExpenseDialog();
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }

        private async void OnAddPayable(object? sender, EventArgs e)
        {
            using var dlg = new CreateBalanceDialog(true);
            if (dlg.ShowDialog(this) == DialogResult.OK) { _cboView.SelectedIndex = 1; await LoadAsync(); }
        }

        private async void OnAddReceivable(object? sender, EventArgs e)
        {
            using var dlg = new CreateBalanceDialog(false);
            if (dlg.ShowDialog(this) == DialogResult.OK) { _cboView.SelectedIndex = 2; await LoadAsync(); }
        }

        private void DrawCashFlowChart(object? sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int w = _chartPanel.ClientSize.Width, h = _chartPanel.ClientSize.Height;
            if (w < 100 || h < 60) return;

            int left = 60, right = 16, top = 8, bottom = 26;
            int plotW = w - left - right, plotH = h - top - bottom;
            decimal max = _cashFlow.Count > 0 ? Math.Max(_cashFlow.Max(x => x.Income), _cashFlow.Max(x => x.Expense)) : 0;
            if (max <= 0) max = 1000m;

            using var gridPen = new Pen(Theme.Border, 1);
            using var lblBrush = new SolidBrush(Theme.Muted);
            using var lblFont = Theme.Font(8);
            using var incBrush = new SolidBrush(Theme.Success);
            using var expBrush = new SolidBrush(Theme.Danger);

            for (int i = 0; i <= 2; i++)
            {
                int y = top + i * plotH / 2;
                g.DrawLine(gridPen, left, y, w - right, y);
                decimal v = max * (2 - i) / 2m;
                g.DrawString(v >= 1000 ? $"₱{v / 1000m:0.#}k" : $"₱{v:0}", lblFont, lblBrush, 4, y - 7);
            }

            if (_cashFlow.Count == 0) return;
            float slot = (float)plotW / _cashFlow.Count;
            float bw = Math.Max(8, Math.Min(24, slot * 0.28f));

            for (int i = 0; i < _cashFlow.Count; i++)
            {
                var pt = _cashFlow[i];
                float cx = left + i * slot + slot / 2f;
                float ih = (float)(pt.Income / max) * plotH;
                float eh = (float)(pt.Expense / max) * plotH;

                if (ih > 0) g.FillRectangle(incBrush, cx - bw - 2, top + plotH - ih, bw, ih);
                if (eh > 0) g.FillRectangle(expBrush, cx + 2, top + plotH - eh, bw, eh);

                string m = CultureInfo.CurrentCulture.DateTimeFormat.GetAbbreviatedMonthName(pt.Month);
                g.DrawString(m, lblFont, lblBrush, cx - 12, top + plotH + 6);
            }
        }
    }
}

