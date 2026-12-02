using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    public class FinancePage : PageBase
    {
        private readonly FinanceApiService _api = new();
        private enum ViewMode { Transactions, Payables, Receivables, Payments, Statements }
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
            var btnAddReceivable = UiKit.Button("+ Add Receivable", ButtonKind.Secondary, 150, OnAddReceivable);
            btnAddReceivable.BackColor = Color.FromArgb(24, 62, 52);
            btnAddReceivable.ForeColor = Color.FromArgb(145, 240, 200);
            btnAddReceivable.FlatAppearance.BorderColor = Theme.Success;

            var btnAddPayable = UiKit.Button("+ Add Payable", ButtonKind.Secondary, 138, OnAddPayable);
            btnAddPayable.BackColor = Color.FromArgb(66, 50, 24);
            btnAddPayable.ForeColor = Color.FromArgb(255, 210, 125);
            btnAddPayable.FlatAppearance.BorderColor = Theme.Warning;

            AddActions(
                UiKit.Button("+ Record Expense", ButtonKind.Primary, 155, OnRecordExpense),
                btnAddReceivable,
                btnAddPayable,
                UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync())
            );

            SetCards(
                UiKit.SummaryCard("Total Income", out _lblIncome, out _, Theme.Success),
                UiKit.SummaryCard("Total Expenses", out _lblExpense, out _, Theme.Danger),
                UiKit.SummaryCard("Net Cash Flow", out _lblNet, out _, Theme.Gold),
                UiKit.SummaryCard("Accounts Payable", out _lblPayables, out _, Theme.Warning),
                UiKit.SummaryCard("Accounts Receivable", out _lblReceivables, out _, Theme.Info)
            );

            _cboView = UiKit.Combo(220);
            _cboView.Items.AddRange(new object[]
            {
                "Transaction Ledger", "Accounts Payable", "Accounts Receivable", "Payment History", "Financial Statements & Tax"
            });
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
                else if (_mode == ViewMode.Payments)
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
                else
                {
                    var st = await _api.GetStatementsAsync(_dtFrom.Value.Date, _dtTo.Value.Date.AddDays(1));
                    var rows = new List<object[]>
                    {
                        new object[] { "INCOME STATEMENT", "Gross Sales Revenue", Theme.Money(st.GrossSalesRevenue) },
                        new object[] { "INCOME STATEMENT", "Less: Sales Returns & Voids", "-" + Theme.Money(st.SalesReturnsAndVoids) },
                        new object[] { "INCOME STATEMENT", "Net Sales Revenue", Theme.Money(st.NetSalesRevenue) },
                        new object[] { "INCOME STATEMENT", "Other Income", Theme.Money(st.OtherIncome) },
                        new object[] { "INCOME STATEMENT", "Cost of Goods Sold (COGS)", "-" + Theme.Money(st.CostOfGoodsSold) },
                        new object[] { "INCOME STATEMENT", "Gross Profit", Theme.Money(st.GrossProfit) },
                        new object[] { "INCOME STATEMENT", "Operating Expenses", "-" + Theme.Money(st.OperatingExpenses) },
                        new object[] { "INCOME STATEMENT", "Payroll Expenses", "-" + Theme.Money(st.PayrollExpenses) },
                        new object[] { "INCOME STATEMENT", "Operating Income (EBIT)", Theme.Money(st.OperatingIncome) },
                        new object[] { "INCOME STATEMENT", $"Income Tax ({st.TaxRatePercent:0.##}%)", "-" + Theme.Money(st.IncomeTaxExpense) },
                        new object[] { "INCOME STATEMENT", "Net Income After Tax", Theme.Money(st.NetIncomeAfterTax) },
                        new object[] { "BALANCE SHEET", "Cash & Bank Balance", Theme.Money(st.CashAndBankBalance) },
                        new object[] { "BALANCE SHEET", "Inventory Asset Value", Theme.Money(st.InventoryAssetValue) },
                        new object[] { "BALANCE SHEET", "Accounts Receivable", Theme.Money(st.AccountsReceivableBalance) },
                        new object[] { "BALANCE SHEET", "Total Assets", Theme.Money(st.TotalAssets) },
                        new object[] { "BALANCE SHEET", "Accounts Payable", Theme.Money(st.AccountsPayableBalance) },
                        new object[] { "BALANCE SHEET", "Tax Payable", Theme.Money(st.TaxPayableBalance) },
                        new object[] { "BALANCE SHEET", "Total Liabilities", Theme.Money(st.TotalLiabilities) },
                        new object[] { "BALANCE SHEET", "Owner's Equity", Theme.Money(st.OwnersEquity) },
                        new object[] { "CASH FLOW", "Cash Inflow (Sales & AR Collections)", Theme.Money(st.CashFromSalesAndAr) },
                        new object[] { "CASH FLOW", "Cash Paid for Operating Expenses & AP", "-" + Theme.Money(st.CashPaidForExpensesAndAp) },
                        new object[] { "CASH FLOW", "Cash Paid for Payroll", "-" + Theme.Money(st.CashPaidForPayroll) },
                        new object[] { "CASH FLOW", "Cash Paid for Inventory Purchases", "-" + Theme.Money(st.CashPaidForInventoryPurchases) },
                        new object[] { "CASH FLOW", "Net Cash Flow (Period)", Theme.Money(st.NetCashFlowPeriod) }
                    };
                    _pager.SetRows(rows);
                    HideState();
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
            else if (_mode == ViewMode.Payments)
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
            else
            {
                _grid.Columns.Add("Statement", "Statement");
                _grid.Columns.Add("LineItem", "Line Item");
                _grid.Columns.Add("Amount", "Amount");
                _grid.Columns["Statement"]!.FillWeight = 70;
                _grid.Columns["LineItem"]!.FillWeight = 160;
                _grid.Columns["Amount"]!.FillWeight = 80;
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

