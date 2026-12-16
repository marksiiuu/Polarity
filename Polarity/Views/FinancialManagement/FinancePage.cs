using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    [System.ComponentModel.DesignerCategory("Code")]
    public class FinancePage : PageBase
    {
        private readonly FinanceApiService _api = new();
        private enum ViewMode { Transactions, Payables, Receivables, Payments, Statements, ProductCosting, CostHistory, Aging, BranchPnl }
        private ViewMode _mode = ViewMode.Transactions;

        private Label _lblIncome = null!, _lblIncomeCap = null!;
        private Label _lblExpense = null!, _lblExpenseCap = null!;
        private Label _lblProfit = null!, _lblProfitCap = null!;
        private Label _lblNet = null!, _lblNetCap = null!;
        private Label _lblPayables = null!;
        private Label _lblReceivables = null!;
        private Button _btnAllocations = null!;
        private ComboBox _cboAgingType = null!;

        private ComboBox _cboView = null!;
        private ComboBox _cboPeriodMode = null!;
        private DateTimePicker _dtMonth = null!;
        private ComboBox _cboQuarter = null!;
        private NumericUpDown _numYear = null!;
        private DateTimePicker _dtFrom = null!;
        private DateTimePicker _dtTo = null!;
        private TextBox _txtSearch = null!;
        private bool _syncingPeriod;

        private Panel _contentHost = null!;
        private TableLayoutPanel _split = null!;
        private Panel _chartPanel = null!;
        private DataGridView _grid = null!;
        private GridPager _pager = null!;

        private TabControl _taxTabs = null!;
        private Label _lblStatementsPeriod = null!;
        private DataGridView _gridStatements = null!;

        private Label _lblVatOut = null!;
        private Label _lblVatOutCap = null!;
        private Label _lblVatIn = null!;
        private Label _lblVatInCap = null!;
        private Label _lblVatNet = null!;
        private Label _lblVatNetCap = null!;
        private Label _lblVatDue = null!;
        private Label _lblVatDueCap = null!;
        private Label _lblVatBanner = null!;
        private DataGridView _gridVatSummary = null!;
        private DataGridView _gridVatAdjustments = null!;

        private ComboBox _cboTxSource = null!;
        private TextBox _txtTxSearch = null!;
        private Label _lblTxCount = null!;
        private DataGridView _gridTaxTxs = null!;

        private DataGridView _gridTaxPayments = null!;

        private ComboBox _cboCfgStatus = null!;
        private NumericUpDown _numCfgVat = null!;
        private NumericUpDown _numCfgCorp = null!;
        private ComboBox _cboCfgDefaultClass = null!;
        private CheckBox _chkCfgInclusive = null!;
        private TextBox _txtCfgTin = null!;
        private DateTimePicker _dtCfgEffective = null!;
        private TextBox _txtCfgNotes = null!;
        private Button _btnSaveCfg = null!;
        private DataGridView _gridCfgHistory = null!;

        private TaxWorkspaceDto? _taxWorkspace;
        private List<CashFlowPoint> _cashFlow = new();

        public FinancePage()
            : base("Finance Management", "Cash flow, tax payments, payables & receivables.")
        {
            var btnPayTax = UiKit.Button("Pay Tax", ButtonKind.Secondary, 92, OnPayTax);
            btnPayTax.BackColor = Color.FromArgb(40, 52, 82);
            btnPayTax.ForeColor = Theme.Gold;
            btnPayTax.FlatAppearance.BorderColor = Theme.Gold;
            btnPayTax.Margin = new Padding(8, 0, 0, 6);

            var btnIncome = UiKit.Button("Income", ButtonKind.Secondary, 92, OnRecordIncome);
            btnIncome.BackColor = Color.FromArgb(24, 58, 48);
            btnIncome.ForeColor = Color.FromArgb(145, 240, 200);
            btnIncome.FlatAppearance.BorderColor = Theme.Success;
            btnIncome.Margin = new Padding(8, 0, 0, 6);

            var btnCats = UiKit.Button("Categories", ButtonKind.Secondary, 108, OnManageCategories);
            btnCats.Margin = new Padding(8, 0, 0, 6);

            var btnAddReceivable = UiKit.Button("Add Receivables", ButtonKind.Secondary, 145, OnAddReceivable);
            btnAddReceivable.BackColor = Color.FromArgb(24, 62, 52);
            btnAddReceivable.ForeColor = Color.FromArgb(145, 240, 200);
            btnAddReceivable.FlatAppearance.BorderColor = Theme.Success;
            btnAddReceivable.Margin = new Padding(8, 0, 0, 6);

            var btnAddPayable = UiKit.Button("Add Payables", ButtonKind.Secondary, 132, OnAddPayable);
            btnAddPayable.BackColor = Color.FromArgb(66, 50, 24);
            btnAddPayable.ForeColor = Color.FromArgb(255, 210, 125);
            btnAddPayable.FlatAppearance.BorderColor = Theme.Warning;
            btnAddPayable.Margin = new Padding(8, 0, 0, 6);

            var btnExpense = UiKit.Button("Expense", ButtonKind.Primary, 96, OnRecordExpense);
            btnExpense.Margin = new Padding(8, 0, 0, 6);
            var btnRefresh = UiKit.Button("↻", ButtonKind.Secondary, 44, async (_, _) => await LoadAsync());
            btnRefresh.Margin = new Padding(8, 0, 0, 6);

            AddActions(
                btnExpense,
                btnIncome,
                btnPayTax,
                btnCats,
                btnAddReceivable,
                btnAddPayable,
                btnRefresh
            );

            SetCards(
                UiKit.SummaryCard("Total Revenue", out _lblIncome, out _lblIncomeCap, Theme.Success),
                UiKit.SummaryCard("COGS & OpEx", out _lblExpense, out _lblExpenseCap, Theme.Danger),
                UiKit.SummaryCard("Net Profit", out _lblProfit, out _lblProfitCap, Theme.Gold),
                UiKit.SummaryCard("Net Cash Flow", out _lblNet, out _lblNetCap, Theme.Info),
                UiKit.SummaryCard("Accounts Payable", out _lblPayables, out _, Theme.Warning),
                UiKit.SummaryCard("Accounts Receivable", out _lblReceivables, out _, Theme.Info)
            );

            BuildFilters();

            _contentHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Navy };

            _split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Navy };
            _split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            _split.RowStyles.Add(new RowStyle(SizeType.Absolute, 185));
            _split.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var chartSec = UiKit.Section("6-Month Cash Flow (Income vs. Expenses)", null, out var chartBody);
            chartSec.Margin = new Padding(0, 0, 0, 12);
            _chartPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Card };
            _chartPanel.Paint += DrawCashFlowChart;
            _chartPanel.Resize += (_, _) => _chartPanel.Invalidate();
            chartBody.Controls.Add(_chartPanel);

            _grid = UiKit.Grid();
            _grid.CellContentClick += OnGridClick;
            UiKit.EnableRowDetailPreview(_grid, "Financial Record");

            _split.Controls.Add(chartSec, 0, 0);
            _split.Controls.Add(_grid, 0, 1);

            _taxTabs = BuildTaxWorkspaceTabs();
            _taxTabs.Visible = false;

            _contentHost.Controls.Add(_split);
            _contentHost.Controls.Add(_taxTabs);
            SetContent(_contentHost);

            _pager = new GridPager(_grid);
            SetFooter(_pager);
        }

        private void BuildFilters()
        {
            _cboView = UiKit.Combo(268);
            _cboView.DropDownWidth = 320;
            _cboView.Items.AddRange(new object[]
            {
                "Transaction Ledger",
                "Accounts Payable",
                "Accounts Receivable",
                "Payment History",
                "Financial Statements & Tax",
                "Product Costing & Margin",
                "Purchase Cost History",
                "AR / AP Aging & Overdue",
                "Branch P&L & Allocations"
            });
            _cboView.SelectedIndex = 0;
            _cboView.SelectedIndexChanged += async (_, _) =>
            {
                _mode = (ViewMode)_cboView.SelectedIndex;
                _cboAgingType.Visible = _mode == ViewMode.Aging;
                _btnAllocations.Visible = _mode == ViewMode.BranchPnl && Session.IsAdminOrAbove;
                await LoadAsync();
            };

            _cboPeriodMode = UiKit.Combo(120);
            _cboPeriodMode.Items.AddRange(new object[] { "Monthly", "Quarterly", "Annual", "Custom" });
            _cboPeriodMode.SelectedIndex = 0;
            _cboPeriodMode.SelectedIndexChanged += async (_, _) =>
            {
                SyncPeriodControls();
                await LoadAsync();
            };

            var monthStart = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            _dtMonth = new DateTimePicker
            {
                Format = DateTimePickerFormat.Custom,
                CustomFormat = "MMMM yyyy",
                ShowUpDown = true,
                Font = Theme.Body,
                Width = 185,
                Value = monthStart,
                Margin = new Padding(0, 0, 8, 0)
            };
            UiKit.AttachDatePickerAutoFit(_dtMonth, 185);
            _dtMonth.ValueChanged += async (_, _) =>
            {
                if (_syncingPeriod) return;
                SyncPeriodControls();
                await LoadAsync();
            };

            _cboQuarter = UiKit.Combo(74);
            _cboQuarter.Items.AddRange(new object[] { "Q1", "Q2", "Q3", "Q4" });
            _cboQuarter.SelectedIndex = (DateTime.Today.Month - 1) / 3;
            _cboQuarter.SelectedIndexChanged += async (_, _) =>
            {
                if (_syncingPeriod) return;
                SyncPeriodControls();
                await LoadAsync();
            };

            _numYear = UiKit.Number(2000m, 2100m, 0, 88, DateTime.Today.Year);
            _numYear.ValueChanged += async (_, _) =>
            {
                if (_syncingPeriod) return;
                SyncPeriodControls();
                await LoadAsync();
            };

            _dtFrom = UiKit.DatePicker(128);
            _dtTo = UiKit.DatePicker(128);
            _dtFrom.Value = monthStart;
            _dtTo.Value = monthStart.AddMonths(1).AddDays(-1);

            _cboAgingType = UiKit.Combo(145);
            _cboAgingType.Items.AddRange(new object[] { "AR (Receivable)", "AP (Payable)" });
            _cboAgingType.SelectedIndex = 0;
            _cboAgingType.Visible = false;
            _cboAgingType.SelectedIndexChanged += async (_, _) => { if (_mode == ViewMode.Aging) await LoadAsync(); };

            _btnAllocations = UiKit.Button("Allocations", ButtonKind.Secondary, 112, OnConfigureAllocations);
            _btnAllocations.Visible = false;

            _txtSearch = UiKit.SearchBox("Search ref, desc, product…", 215);
            _txtSearch.KeyDown += async (_, e) => { if (e.KeyCode == Keys.Enter) await LoadAsync(); };
            var btnApply = UiKit.Button("Apply", ButtonKind.Secondary, 72, async (_, _) => await LoadAsync());
            var btnPdf = UiKit.Button("Export PDF", ButtonKind.Secondary, 100, OnExportPdf);

            AddFilters(
                _cboView, _cboPeriodMode, _dtMonth, _cboQuarter, _numYear,
                UiKit.FilterLabel("From:", _dtFrom), _dtFrom,
                UiKit.FilterLabel("To:", _dtTo), _dtTo,
                _cboAgingType, _btnAllocations, _txtSearch, btnApply, btnPdf);
            SyncPeriodControls();
        }

        private void SyncPeriodControls()
        {
            _syncingPeriod = true;
            try
            {
                string mode = _cboPeriodMode.SelectedItem?.ToString() ?? "Monthly";
                _dtMonth.Visible = mode == "Monthly";
                _cboQuarter.Visible = mode == "Quarterly";
                _numYear.Visible = mode is "Quarterly" or "Annual";
                _dtFrom.Visible = mode == "Custom";
                _dtTo.Visible = mode == "Custom";

                if (mode == "Monthly")
                {
                    var m = new DateTime(_dtMonth.Value.Year, _dtMonth.Value.Month, 1);
                    _dtFrom.Value = m;
                    _dtTo.Value = m.AddMonths(1).AddDays(-1);
                }
                else if (mode == "Quarterly")
                {
                    int q = Math.Clamp(_cboQuarter.SelectedIndex + 1, 1, 4);
                    int y = (int)_numYear.Value;
                    var qStart = new DateTime(y, (q - 1) * 3 + 1, 1);
                    _dtFrom.Value = qStart;
                    _dtTo.Value = qStart.AddMonths(3).AddDays(-1);
                }
                else if (mode == "Annual")
                {
                    int y = (int)_numYear.Value;
                    _dtFrom.Value = new DateTime(y, 1, 1);
                    _dtTo.Value = new DateTime(y, 12, 31);
                }
            }
            finally
            {
                _syncingPeriod = false;
            }
        }

        private (DateTime FromLocal, DateTime ToLocalExclusive, string Mode, string Key, string Label) ResolvePeriod()
        {
            string mode = _cboPeriodMode.SelectedItem?.ToString() ?? "Monthly";
            if (mode == "Monthly")
            {
                var start = new DateTime(_dtMonth.Value.Year, _dtMonth.Value.Month, 1);
                return (start, start.AddMonths(1), "Monthly", $"{start:yyyy-MM}", $"{start:MMMM yyyy}");
            }
            if (mode == "Quarterly")
            {
                int q = Math.Clamp(_cboQuarter.SelectedIndex + 1, 1, 4);
                int y = (int)_numYear.Value;
                var start = new DateTime(y, (q - 1) * 3 + 1, 1);
                var endEx = start.AddMonths(3);
                return (start, endEx, "Quarterly", $"{y}-Q{q}", $"Q{q} {y} ({start:MMM}–{endEx.AddDays(-1):MMM})");
            }
            if (mode == "Annual")
            {
                int y = (int)_numYear.Value;
                var start = new DateTime(y, 1, 1);
                return (start, start.AddYears(1), "Annual", $"{y}", $"FY {y}");
            }
            var d1 = _dtFrom.Value.Date;
            var d2 = _dtTo.Value.Date < d1 ? d1 : _dtTo.Value.Date;
            return (d1, d2.AddDays(1), "Custom", $"{d1:yyyy-MM-dd}..{d2:yyyy-MM-dd}", $"{d1:yyyy-MM-dd} to {d2:yyyy-MM-dd}");
        }

        private TabControl BuildTaxWorkspaceTabs()
        {
            var tabs = UiKit.Tabs(150, 34);
            tabs.TabPages.Add(BuildStatementsTab());
            tabs.TabPages.Add(BuildVatSummaryTab());
            tabs.TabPages.Add(BuildTaxTransactionsTab());
            tabs.TabPages.Add(BuildTaxPaymentsTab());
            tabs.TabPages.Add(BuildTaxConfigurationTab());
            return tabs;
        }

        private TabPage BuildStatementsTab()
        {
            var page = new TabPage("Financial Statements") { BackColor = Theme.Navy, Padding = new Padding(0, 8, 0, 0) };
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Navy };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            _lblStatementsPeriod = UiKit.Label("Financial Statements • Income Statement, Balance Sheet & Cash Flow", 9.5f, Theme.Muted);
            _lblStatementsPeriod.UseMnemonic = false;
            _lblStatementsPeriod.Padding = new Padding(2, 4, 2, 10);
            layout.SizeChanged += (_, _) => _lblStatementsPeriod.MaximumSize = new Size(Math.Max(360, layout.ClientSize.Width - 12), 0);

            _gridStatements = UiKit.Grid();
            _gridStatements.Columns.Add("Statement", "Statement");
            _gridStatements.Columns.Add("LineItem", "Line Item");
            _gridStatements.Columns.Add("Amount", "Amount");
            UiKit.ConfigureAuditGrid(_gridStatements,
                ("Statement", 75f, 120, false),
                ("LineItem", 185f, 220, true),
                ("Amount", 95f, 120, true));
            UiKit.EnableRowDetailPreview(_gridStatements, "Statement Line Item");

            layout.Controls.Add(_lblStatementsPeriod, 0, 0);
            layout.Controls.Add(_gridStatements, 0, 1);
            page.Controls.Add(layout);
            return page;
        }

        private TabPage BuildVatSummaryTab()
        {
            var page = new TabPage("1. VAT Summary") { BackColor = Theme.Navy, Padding = new Padding(0, 8, 0, 0) };
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Theme.Navy };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 110));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var kpiRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, BackColor = Theme.Navy, Margin = new Padding(0, 0, 0, 8) };
            for (int i = 0; i < 4; i++) kpiRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));

            var c1 = UiKit.SummaryCard("Output VAT (Sales)", out _lblVatOut, out _lblVatOutCap, Theme.Info);
            var c2 = UiKit.SummaryCard("Eligible Input VAT", out _lblVatIn, out _lblVatInCap, Theme.Success);
            var c3 = UiKit.SummaryCard("Net VAT Payable", out _lblVatNet, out _lblVatNetCap, Theme.Gold);
            var c4 = UiKit.SummaryCard("Unpaid VAT / Credit", out _lblVatDue, out _lblVatDueCap, Theme.Warning);
            c1.Margin = new Padding(0, 0, 8, 0);
            c2.Margin = new Padding(0, 0, 8, 0);
            c3.Margin = new Padding(0, 0, 8, 0);
            c4.Margin = Padding.Empty;
            kpiRow.Controls.Add(c1, 0, 0);
            kpiRow.Controls.Add(c2, 1, 0);
            kpiRow.Controls.Add(c3, 2, 0);
            kpiRow.Controls.Add(c4, 3, 0);

            var actionStrip = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = Theme.CardAlt,
                Padding = new Padding(12, 8, 12, 8),
                Margin = new Padding(0, 2, 0, 10)
            };
            actionStrip.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            actionStrip.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            _lblVatBanner = UiKit.Label("VAT Summary", 9.5f, Theme.Text);
            _lblVatBanner.UseMnemonic = false;
            _lblVatBanner.Anchor = AnchorStyles.Left;
            _lblVatBanner.Margin = new Padding(0, 4, 12, 4);

            var btnPayVat = UiKit.Button("Pay VAT", ButtonKind.Primary, 108, OnPayVatQuick);
            btnPayVat.Margin = new Padding(8, 0, 0, 0);
            var btnAdj = UiKit.Button("Tax Adjustment", ButtonKind.Secondary, 145, OnRecordAdjustment);
            btnAdj.Margin = new Padding(0);
            var stripBtns = new FlowLayoutPanel
            {
                AutoSize = true,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight,
                BackColor = Theme.CardAlt,
                Margin = Padding.Empty
            };
            stripBtns.Controls.Add(btnAdj);
            stripBtns.Controls.Add(btnPayVat);

            actionStrip.Controls.Add(_lblVatBanner, 0, 0);
            actionStrip.Controls.Add(stripBtns, 1, 0);
            void SyncVatBannerWidth()
            {
                if (actionStrip.ClientSize.Width <= 0) return;
                int w = Math.Max(220, actionStrip.ClientSize.Width - stripBtns.Width - 40);
                _lblVatBanner.MaximumSize = new Size(w, 0);
            }
            actionStrip.SizeChanged += (_, _) => SyncVatBannerWidth();
            actionStrip.HandleCreated += (_, _) => SyncVatBannerWidth();
            stripBtns.SizeChanged += (_, _) => SyncVatBannerWidth();

            var bodySplit = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Navy };
            bodySplit.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bodySplit.RowStyles.Add(new RowStyle(SizeType.Percent, 64));
            bodySplit.RowStyles.Add(new RowStyle(SizeType.Percent, 36));

            _gridVatSummary = UiKit.Grid();
            _gridVatSummary.Columns.Add("Section", "Section");
            _gridVatSummary.Columns.Add("LineItem", "VAT / Tax Metric");
            _gridVatSummary.Columns.Add("Amount", "Amount / Status");
            _gridVatSummary.Columns.Add("Details", "Calculation Basis");
            UiKit.ConfigureAuditGrid(_gridVatSummary,
                ("Section", 68f, 90, false),
                ("LineItem", 125f, 145, true),
                ("Amount", 95f, 115, true),
                ("Details", 185f, 180, true));
            UiKit.EnableRowDetailPreview(_gridVatSummary, "VAT Summary Line");

            var adjSec = UiKit.Section("Tax Adjustments (Selected Period)", null, out var adjBody);
            adjSec.Margin = new Padding(0, 10, 0, 0);
            _gridVatAdjustments = UiKit.Grid();
            _gridVatAdjustments.Columns.Add("No", "Adj #");
            _gridVatAdjustments.Columns.Add("Date", "Date");
            _gridVatAdjustments.Columns.Add("Period", "Period");
            _gridVatAdjustments.Columns.Add("Type", "Adjustment Type");
            _gridVatAdjustments.Columns.Add("Amount", "Signed Amount");
            _gridVatAdjustments.Columns.Add("Ref", "Reference");
            _gridVatAdjustments.Columns.Add("Reason", "Reason");
            _gridVatAdjustments.Columns.Add("By", "Recorded By");
            UiKit.ConfigureAuditGrid(_gridVatAdjustments,
                ("No", 85f, 90, false),
                ("Date", 82f, 90, false),
                ("Period", 72f, 80, false),
                ("Type", 125f, 130, true),
                ("Amount", 95f, 105, false),
                ("Ref", 85f, 90, true),
                ("Reason", 145f, 140, true),
                ("By", 95f, 95, true));
            UiKit.EnableRowDetailPreview(_gridVatAdjustments, "Tax Adjustment");
            adjBody.Controls.Add(_gridVatAdjustments);

            bodySplit.Controls.Add(_gridVatSummary, 0, 0);
            bodySplit.Controls.Add(adjSec, 0, 1);

            layout.Controls.Add(kpiRow, 0, 0);
            layout.Controls.Add(actionStrip, 0, 1);
            layout.Controls.Add(bodySplit, 0, 2);
            page.Controls.Add(layout);
            return page;
        }

        private TabPage BuildTaxTransactionsTab()
        {
            var page = new TabPage("2. Tax Transactions") { BackColor = Theme.Navy, Padding = new Padding(0, 8, 0, 0) };
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Navy };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var bar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                BackColor = Theme.CardAlt,
                Padding = new Padding(10, 8, 10, 8),
                Margin = new Padding(0, 0, 0, 10)
            };
            var lblSrc = UiKit.Label("Source:", 9.5f, Theme.Muted);
            lblSrc.Padding = new Padding(0, 6, 4, 0);
            _cboTxSource = UiKit.Combo(160);
            _cboTxSource.Items.AddRange(new object[] { "All Sources", "POS / Sales", "Procurement", "Tax Adjustment" });
            _cboTxSource.SelectedIndex = 0;
            _cboTxSource.SelectedIndexChanged += (_, _) => BindTaxTransactionsGrid();

            _txtTxSearch = UiKit.SearchBox("Filter doc #, customer, supplier, classification…", 270);
            _txtTxSearch.TextChanged += (_, _) => BindTaxTransactionsGrid();

            _lblTxCount = UiKit.Label("0 transactions", 9.5f, Theme.Gold);
            _lblTxCount.Padding = new Padding(12, 6, 0, 0);
            _lblTxCount.AutoSize = true;

            bar.Controls.Add(lblSrc);
            bar.Controls.Add(_cboTxSource);
            bar.Controls.Add(_txtTxSearch);
            bar.Controls.Add(_lblTxCount);

            _gridTaxTxs = UiKit.Grid();
            _gridTaxTxs.Columns.Add("Date", "Date");
            _gridTaxTxs.Columns.Add("Source", "Source");
            _gridTaxTxs.Columns.Add("Doc", "Document #");
            _gridTaxTxs.Columns.Add("Party", "Customer / Supplier");
            _gridTaxTxs.Columns.Add("PartyVat", "Party VAT");
            _gridTaxTxs.Columns.Add("Class", "Classification");
            _gridTaxTxs.Columns.Add("Mode", "Mode");
            _gridTaxTxs.Columns.Add("Rate", "Rate");
            _gridTaxTxs.Columns.Add("Net", "Net (₱)");
            _gridTaxTxs.Columns.Add("Vat", "VAT (₱)");
            _gridTaxTxs.Columns.Add("Gross", "Gross (₱)");
            _gridTaxTxs.Columns.Add("Status", "Status");
            UiKit.ConfigureAuditGrid(_gridTaxTxs,
                ("Date", 105f, 115, false),
                ("Source", 85f, 95, false),
                ("Doc", 100f, 105, true),
                ("Party", 130f, 125, true),
                ("PartyVat", 85f, 90, true),
                ("Class", 90f, 95, false),
                ("Mode", 82f, 88, false),
                ("Rate", 55f, 60, false),
                ("Net", 88f, 90, false),
                ("Vat", 82f, 85, false),
                ("Gross", 88f, 90, false),
                ("Status", 82f, 85, true));
            UiKit.EnableRowDetailPreview(_gridTaxTxs, "Tax Transaction");

            layout.Controls.Add(bar, 0, 0);
            layout.Controls.Add(_gridTaxTxs, 0, 1);
            page.Controls.Add(layout);
            return page;
        }

        private TabPage BuildTaxPaymentsTab()
        {
            var page = new TabPage("3. Tax Payments") { BackColor = Theme.Navy, Padding = new Padding(0, 8, 0, 0) };
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Navy };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var bar = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = Theme.CardAlt,
                Padding = new Padding(12, 8, 12, 8),
                Margin = new Padding(0, 0, 0, 10)
            };
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            var note = UiKit.Label(
                "Recorded payments create Expense entries in Financial Transactions and reduce remaining Tax Payable without altering original POS/Sales/Procurement tax records.",
                9f, Theme.Muted);
            note.UseMnemonic = false;
            note.Anchor = AnchorStyles.Left;
            note.Margin = new Padding(0, 4, 14, 4);

            var btnPay = UiKit.Button("Record Tax Payment", ButtonKind.Primary, 175, OnPayTax);
            btnPay.Margin = Padding.Empty;
            bar.Controls.Add(note, 0, 0);
            bar.Controls.Add(btnPay, 1, 0);
            void SyncTaxPayNoteWidth()
            {
                if (bar.ClientSize.Width <= 0) return;
                note.MaximumSize = new Size(Math.Max(260, bar.ClientSize.Width - btnPay.Width - 44), 0);
            }
            bar.SizeChanged += (_, _) => SyncTaxPayNoteWidth();
            bar.HandleCreated += (_, _) => SyncTaxPayNoteWidth();
            btnPay.SizeChanged += (_, _) => SyncTaxPayNoteWidth();

            _gridTaxPayments = UiKit.Grid();
            _gridTaxPayments.Columns.Add("PayNo", "Payment #");
            _gridTaxPayments.Columns.Add("Date", "Date Paid");
            _gridTaxPayments.Columns.Add("Type", "Tax Type");
            _gridTaxPayments.Columns.Add("Period", "Tax Period");
            _gridTaxPayments.Columns.Add("Payable", "Amount Payable");
            _gridTaxPayments.Columns.Add("Paid", "Actual Paid");
            _gridTaxPayments.Columns.Add("Unpaid", "Remaining");
            _gridTaxPayments.Columns.Add("Method", "Method");
            _gridTaxPayments.Columns.Add("BirRef", "BIR Ref #");
            _gridTaxPayments.Columns.Add("Doc", "Supporting Doc");
            _gridTaxPayments.Columns.Add("By", "Recorded By");
            _gridTaxPayments.Columns.Add("Notes", "Notes");
            UiKit.ConfigureAuditGrid(_gridTaxPayments,
                ("PayNo", 92f, 98, false),
                ("Date", 82f, 90, false),
                ("Type", 108f, 115, true),
                ("Period", 75f, 82, false),
                ("Payable", 92f, 96, false),
                ("Paid", 88f, 92, false),
                ("Unpaid", 92f, 96, true),
                ("Method", 78f, 82, false),
                ("BirRef", 95f, 98, true),
                ("Doc", 95f, 98, true),
                ("By", 92f, 95, true),
                ("Notes", 120f, 120, true));
            UiKit.EnableRowDetailPreview(_gridTaxPayments, "Tax Payment Record");

            layout.Controls.Add(bar, 0, 0);
            layout.Controls.Add(_gridTaxPayments, 0, 1);
            page.Controls.Add(layout);
            return page;
        }

        private TabPage BuildTaxConfigurationTab()
        {
            var page = new TabPage("4. Tax Configuration") { BackColor = Theme.Navy, Padding = new Padding(0, 8, 0, 0) };
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Navy };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var cfgSec = UiKit.Section(
                "Tenant VAT & Corporate Tax Configuration",
                "Saving creates a new effective-dated record while preserving historical rates for past transactions.",
                out var cfgBody);
            cfgSec.Dock = DockStyle.Top;
            cfgSec.AutoSize = true;
            cfgSec.AutoSizeMode = AutoSizeMode.GrowAndShrink;

            var cfgStack = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                Padding = new Padding(0, 4, 0, 0)
            };

            _cboCfgStatus = UiKit.Combo(175);
            _cboCfgStatus.Items.AddRange(VatRegistrationStatuses.All);
            _cboCfgStatus.SelectedIndex = 0;

            _numCfgVat = UiKit.Number(0m, 100m, 2, 120, 12m);
            _numCfgCorp = UiKit.Number(0m, 100m, 2, 120, 20m);

            _cboCfgDefaultClass = UiKit.Combo(155);
            _cboCfgDefaultClass.Items.AddRange(TaxClassifications.All);
            _cboCfgDefaultClass.SelectedIndex = 0;

            _txtCfgTin = UiKit.TextBox("000-000-000-000", 175);
            _dtCfgEffective = UiKit.DatePicker(155);
            _chkCfgInclusive = new CheckBox
            {
                Text = "Default Prices VAT-Inclusive",
                Checked = true,
                AutoSize = true,
                Font = Theme.Body,
                ForeColor = Theme.Text,
                BackColor = Theme.Card,
                Margin = new Padding(4, 24, 18, 0)
            };
            _txtCfgNotes = UiKit.TextBox("Reason for rate / VAT status update", 300);
            _btnSaveCfg = UiKit.Button("Save Configuration", ButtonKind.Primary, 175, OnSaveTaxConfiguration);
            _btnSaveCfg.Margin = new Padding(8, 16, 0, 0);

            var row1 = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = new Padding(0, 0, 0, 8),
                WrapContents = true
            };
            row1.Controls.Add(UiKit.Field("VAT Registration Status *", _cboCfgStatus, 185));
            row1.Controls.Add(UiKit.Field("VAT Rate (%) *", _numCfgVat, 125));
            row1.Controls.Add(UiKit.Field("Corp Income Tax (%) *", _numCfgCorp, 145));
            row1.Controls.Add(UiKit.Field("Default Classification *", _cboCfgDefaultClass, 165));
            row1.Controls.Add(UiKit.Field("Company TIN", _txtCfgTin, 180));

            var row2 = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Margin = Padding.Empty,
                WrapContents = true
            };
            row2.Controls.Add(UiKit.Field("Effective From *", _dtCfgEffective, 160));
            row2.Controls.Add(_chkCfgInclusive);
            row2.Controls.Add(UiKit.Field("Change Notes", _txtCfgNotes, 305));
            row2.Controls.Add(_btnSaveCfg);

            void SyncCfgRowWidths()
            {
                if (cfgBody.ClientSize.Width <= 0) return;
                int rowW = Math.Max(480, cfgBody.ClientSize.Width - 20);
                row1.MaximumSize = new Size(rowW, 0);
                row2.MaximumSize = new Size(rowW, 0);
            }
            cfgBody.SizeChanged += (_, _) => SyncCfgRowWidths();
            cfgBody.HandleCreated += (_, _) => SyncCfgRowWidths();

            cfgStack.Controls.Add(row1);
            cfgStack.Controls.Add(row2);
            cfgBody.Controls.Add(cfgStack);

            var histSec = UiKit.Section("Effective Tax Rate & Configuration History", null, out var histBody);
            histSec.Margin = new Padding(0, 10, 0, 0);
            _gridCfgHistory = UiKit.Grid();
            _gridCfgHistory.Columns.Add("Effective", "Effective From");
            _gridCfgHistory.Columns.Add("VatStatus", "VAT Status");
            _gridCfgHistory.Columns.Add("VatRate", "VAT %");
            _gridCfgHistory.Columns.Add("CorpRate", "Corp Tax %");
            _gridCfgHistory.Columns.Add("Mode", "Default Pricing");
            _gridCfgHistory.Columns.Add("Class", "Default Class");
            _gridCfgHistory.Columns.Add("Tin", "TIN");
            _gridCfgHistory.Columns.Add("State", "Status");
            _gridCfgHistory.Columns.Add("By", "Updated By");
            _gridCfgHistory.Columns.Add("Notes", "Notes");
            UiKit.ConfigureAuditGrid(_gridCfgHistory,
                ("Effective", 105f, 115, false),
                ("VatStatus", 100f, 105, true),
                ("VatRate", 65f, 68, false),
                ("CorpRate", 75f, 78, false),
                ("Mode", 95f, 100, false),
                ("Class", 90f, 95, false),
                ("Tin", 95f, 100, false),
                ("State", 72f, 75, false),
                ("By", 95f, 100, true),
                ("Notes", 145f, 130, true));
            UiKit.EnableRowDetailPreview(_gridCfgHistory, "Tax Configuration Record");
            histBody.Controls.Add(_gridCfgHistory);

            layout.Controls.Add(cfgSec, 0, 0);
            layout.Controls.Add(histSec, 0, 1);
            page.Controls.Add(layout);
            return page;
        }

        public override async Task LoadAsync()
        {
            ShowLoading("Loading financial records…");
            try
            {
                var p = ResolvePeriod();
                bool isStatements = _mode == ViewMode.Statements;
                _split.Visible = !isStatements;
                _taxTabs.Visible = isStatements;
                _pager.Visible = !isStatements;

                var summary = await _api.GetSummaryAsync(p.FromLocal, p.ToLocalExclusive, Session.ActiveBranchId);
                _lblIncome.Text = Theme.Money(summary.TotalRevenue);
                _lblIncomeCap.Text = $"Gross Profit: {Theme.Money(summary.GrossProfit)}";

                decimal combinedCost = summary.CostOfGoodsSold + summary.TotalExpenses;
                _lblExpense.Text = Theme.Money(combinedCost);
                _lblExpenseCap.Text = $"COGS {Theme.Money(summary.CostOfGoodsSold)} | OpEx {Theme.Money(summary.TotalExpenses)}";

                _lblProfit.Text = Theme.Money(summary.NetProfit);
                _lblProfit.ForeColor = summary.NetProfit >= 0 ? Theme.Gold : Theme.Danger;
                _lblProfitCap.Text = summary.TotalRevenue > 0
                    ? $"Margin {Math.Round(summary.NetProfit * 100m / summary.TotalRevenue, 1):0.#}%"
                    : "Accrual Profit";

                _lblNet.Text = Theme.Money(summary.NetCashFlow);
                _lblNet.ForeColor = summary.NetCashFlow >= 0 ? Theme.Info : Theme.Danger;
                _lblNetCap.Text = $"In {Theme.Money(summary.CashInflow)} | Out {Theme.Money(summary.CashOutflow)}";

                _lblPayables.Text = Theme.Money(summary.OutstandingPayables);
                _lblReceivables.Text = Theme.Money(summary.OutstandingReceivables);

                _cashFlow = summary.MonthlyCashFlow;
                _chartPanel.Invalidate();

                if (!isStatements)
                {
                    ConfigureColumns();
                    string searchTerm = _txtSearch.Text.Trim();

                    if (_mode == ViewMode.Transactions)
                    {
                        var txs = await _api.GetTransactionsAsync(p.FromLocal, p.ToLocalExclusive, null, searchTerm, Session.ActiveBranchId);
                        _pager.SetRows(txs.Select(t => new object[]
                        {
                            t.TransactionDate.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                            t.TransactionType, t.Category, t.Reference ?? "—",
                            t.PaymentMethod ?? "—", Theme.Money(t.Amount), t.Description ?? "", t.CreatedBy ?? ""
                        }).ToList());
                        if (txs.Count == 0) ShowEmpty("No financial transactions in this period."); else HideState();
                    }
                    else if (_mode == ViewMode.Payables)
                    {
                        var list = await _api.GetPayablesAsync(Session.ActiveBranchId);
                        if (!string.IsNullOrWhiteSpace(searchTerm))
                            list = list.Where(a => a.ReferenceNumber.Contains(searchTerm, StringComparison.OrdinalIgnoreCase) || a.SupplierName.Contains(searchTerm, StringComparison.OrdinalIgnoreCase)).ToList();
                        _pager.SetRows(list.Select(a => new object[]
                        {
                            a.ReferenceNumber, a.SupplierName, a.PaymentTerms ?? "—", a.IssueDate.ToLocalTime().ToString("yyyy-MM-dd"),
                            a.DueDate.ToLocalTime().ToString("yyyy-MM-dd"),
                            Theme.Money(a.TotalAmount), Theme.Money(a.PaidAmount),
                            Theme.Money(a.TotalAmount - a.PaidAmount),
                            (a.Status != BalanceStatus.Paid && a.DueDate.Date < DateTime.UtcNow.Date) ? BalanceStatus.Overdue : a.Status,
                            a.Status == BalanceStatus.Paid ? "—" : "Pay"
                        }).ToList(), list.Select(a => (object?)a).ToList());
                        if (list.Count == 0) ShowEmpty("No accounts payable records."); else HideState();
                    }
                    else if (_mode == ViewMode.Receivables)
                    {
                        var list = await _api.GetReceivablesAsync(Session.ActiveBranchId);
                        if (!string.IsNullOrWhiteSpace(searchTerm))
                            list = list.Where(a => a.ReferenceNumber.Contains(searchTerm, StringComparison.OrdinalIgnoreCase) || a.CustomerName.Contains(searchTerm, StringComparison.OrdinalIgnoreCase)).ToList();
                        _pager.SetRows(list.Select(a => new object[]
                        {
                            a.ReferenceNumber, a.CustomerName, a.PaymentTerms ?? "—", a.IssueDate.ToLocalTime().ToString("yyyy-MM-dd"),
                            a.DueDate.ToLocalTime().ToString("yyyy-MM-dd"),
                            Theme.Money(a.TotalAmount), Theme.Money(a.PaidAmount),
                            Theme.Money(a.TotalAmount - a.PaidAmount),
                            (a.Status != BalanceStatus.Paid && a.DueDate.Date < DateTime.UtcNow.Date) ? BalanceStatus.Overdue : a.Status,
                            a.Status == BalanceStatus.Paid ? "—" : "Collect"
                        }).ToList(), list.Select(a => (object?)a).ToList());
                        if (list.Count == 0) ShowEmpty("No accounts receivable records."); else HideState();
                    }
                    else if (_mode == ViewMode.Payments)
                    {
                        var list = await _api.GetPaymentsAsync(Session.ActiveBranchId);
                        if (!string.IsNullOrWhiteSpace(searchTerm))
                            list = list.Where(pay => pay.PaymentNumber.Contains(searchTerm, StringComparison.OrdinalIgnoreCase) || pay.TargetReference.Contains(searchTerm, StringComparison.OrdinalIgnoreCase)).ToList();
                        _pager.SetRows(list.Select(pay => new object[]
                        {
                            pay.PaymentNumber, pay.PaymentDate.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                            pay.TargetType, pay.TargetReference, pay.PaymentMethod, Theme.Money(pay.Amount),
                            pay.Reference ?? "—", pay.RecordedBy
                        }).ToList());
                        if (list.Count == 0) ShowEmpty("No payment records yet."); else HideState();
                    }
                    else if (_mode == ViewMode.ProductCosting)
                    {
                        var list = await _api.GetProductProfitabilityAsync(p.FromLocal, p.ToLocalExclusive, Session.ActiveBranchId);
                        if (!string.IsNullOrWhiteSpace(searchTerm))
                            list = list.Where(x => x.ProductCode.Contains(searchTerm, StringComparison.OrdinalIgnoreCase) || x.ProductName.Contains(searchTerm, StringComparison.OrdinalIgnoreCase)).ToList();
                        _pager.SetRows(list.Select(x => new object[]
                        {
                            x.ProductCode, x.ProductName, x.CostingMethod,
                            x.QuantityOnHand.ToString("0.##"),
                            Theme.Money(x.CurrentInventoryCost), Theme.Money(x.LastPurchaseCost), Theme.Money(x.SellingPrice),
                            Theme.Money(x.ProfitPerUnit), $"{x.ProfitMarginPercent:0.##}%", $"{x.MarkupPercent:0.##}%",
                            x.UnitsSold.ToString("0.##"), Theme.Money(x.TotalSalesRevenue), Theme.Money(x.TotalCogs), Theme.Money(x.GrossProfit)
                        }).ToList());
                        if (list.Count == 0) ShowEmpty("No product costing records found."); else HideState();
                    }
                    else if (_mode == ViewMode.CostHistory)
                    {
                        var list = await _api.GetCostHistoryAsync(branchId: Session.ActiveBranchId);
                        if (!string.IsNullOrWhiteSpace(searchTerm))
                            list = list.Where(x => x.ProductName.Contains(searchTerm, StringComparison.OrdinalIgnoreCase) || x.PoNumber.Contains(searchTerm, StringComparison.OrdinalIgnoreCase) || x.SupplierName.Contains(searchTerm, StringComparison.OrdinalIgnoreCase)).ToList();
                        _pager.SetRows(list.Select(x => new object[]
                        {
                            x.RecordedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                            $"{x.ProductCode} — {x.ProductName}",
                            x.SupplierName, x.PoNumber, x.ReceiptNumber,
                            x.ReceivedQuantity.ToString("0.##"),
                            Theme.Money(x.PurchaseUnitCost), Theme.Money(x.AdditionalAcquisitionCost),
                            Theme.Money(x.UnitCostExVat), Theme.Money(x.PreviousAverageCost), Theme.Money(x.NewAverageCost)
                        }).ToList());
                        if (list.Count == 0) ShowEmpty("No historical Goods Receipt cost changes recorded yet."); else HideState();
                    }
                    else if (_mode == ViewMode.Aging)
                    {
                        string tgt = _cboAgingType.SelectedIndex == 1 ? "AP" : "AR";
                        var aging = await _api.GetAgingAsync(tgt, Session.ActiveBranchId);
                        var items = aging.Items;
                        if (!string.IsNullOrWhiteSpace(searchTerm))
                            items = items.Where(x => x.ReferenceNumber.Contains(searchTerm, StringComparison.OrdinalIgnoreCase) || x.PartyName.Contains(searchTerm, StringComparison.OrdinalIgnoreCase)).ToList();
                        _pager.SetRows(items.Select(x => new object[]
                        {
                            x.ReferenceNumber, x.PartyName, x.PaymentTerms ?? "—",
                            x.DueDate.ToLocalTime().ToString("yyyy-MM-dd"),
                            x.DaysOverdue.ToString("#,##0"), x.AgingBucket,
                            Theme.Money(x.TotalAmount), Theme.Money(x.PaidAmount), Theme.Money(x.Balance),
                            x.Status
                        }).ToList());
                        if (items.Count == 0) ShowEmpty($"No outstanding {tgt} balances for aging analysis."); else HideState();
                    }
                    else if (_mode == ViewMode.BranchPnl)
                    {
                        var list = await _api.GetBranchProfitabilityAsync(p.FromLocal, p.ToLocalExclusive);
                        _pager.SetRows(list.Select(x => new object[]
                        {
                            x.BranchCode, x.BranchName, x.SalesCount.ToString("#,##0"),
                            Theme.Money(x.SalesRevenue), Theme.Money(x.OtherIncome), Theme.Money(x.CostOfGoodsSold),
                            Theme.Money(x.GrossProfit), Theme.Money(x.OperatingExpenses), Theme.Money(x.PayrollExpenses),
                            Theme.Money(x.AllocatedSharedExpenses), Theme.Money(x.NetProfit), $"{x.ProfitMarginPercent:0.##}%"
                        }).ToList());
                        if (list.Count == 0) ShowEmpty("No branch financial activity in selected period."); else HideState();
                    }
                    return;
                }

                var stTask = _api.GetStatementsAsync(p.FromLocal, p.ToLocalExclusive, Session.ActiveBranchId);
                var wsTask = _api.GetTaxWorkspaceAsync(p.FromLocal, p.ToLocalExclusive, p.Mode, p.Key, p.Label, Session.ActiveBranchId);
                await Task.WhenAll(stTask, wsTask);

                BindStatementsGrid(stTask.Result, wsTask.Result.Summary);
                _taxWorkspace = wsTask.Result;
                BindTaxWorkspace(_taxWorkspace);
                HideState();
            }
            catch (Exception ex) { ShowError("Unable to load finance data: " + ex.Message, LoadAsync); }
        }

        private void BindStatementsGrid(FinancialStatementsDto st, TaxSummaryDto tax)
        {
            _lblStatementsPeriod.Text =
                $"Statements for {tax.PeriodLabel} ({tax.PeriodMode})  •  VAT Status: {tax.VatRegistrationStatus} ({tax.EffectiveVatRatePercent:0.##}%)  •  Corp Tax: {tax.CorporateTaxRatePercent:0.##}%";

            _gridStatements.Rows.Clear();
            var rows = new List<object[]>
            {
                new object[] { "INCOME STATEMENT", "Gross Sales Revenue (ex-VAT)", Theme.Money(st.GrossSalesRevenue) },
                new object[] { "INCOME STATEMENT", "Less: Sales Returns & Voids (ex-VAT)", "-" + Theme.Money(st.SalesReturnsAndVoids) },
                new object[] { "INCOME STATEMENT", "Net Sales Revenue (ex-VAT)", Theme.Money(st.NetSalesRevenue) },
                new object[] { "INCOME STATEMENT", "Other Income", Theme.Money(st.OtherIncome) },
                new object[] { "INCOME STATEMENT", "Cost of Goods Sold (COGS)", "-" + Theme.Money(st.CostOfGoodsSold) },
                new object[] { "INCOME STATEMENT", "Gross Profit", Theme.Money(st.GrossProfit) },
                new object[] { "INCOME STATEMENT", "Operating Expenses", "-" + Theme.Money(st.OperatingExpenses) },
                new object[] { "INCOME STATEMENT", "Payroll Expenses", "-" + Theme.Money(st.PayrollExpenses) },
                new object[] { "INCOME STATEMENT", "Operating Income (EBIT)", Theme.Money(st.OperatingIncome) },
                new object[] { "INCOME STATEMENT", $"Corporate Income Tax ({st.TaxRatePercent:0.##}%)", "-" + Theme.Money(st.IncomeTaxExpense) },
                new object[] { "INCOME STATEMENT", "Net Income After Tax", Theme.Money(st.NetIncomeAfterTax) },
                new object[] { "BALANCE SHEET", "Cash & Bank Balance", Theme.Money(st.CashAndBankBalance) },
                new object[] { "BALANCE SHEET", "Inventory Asset Value", Theme.Money(st.InventoryAssetValue) },
                new object[] { "BALANCE SHEET", "Accounts Receivable", Theme.Money(st.AccountsReceivableBalance) },
                new object[] { "BALANCE SHEET", "Total Assets", Theme.Money(st.TotalAssets) },
                new object[] { "BALANCE SHEET", "Accounts Payable", Theme.Money(st.AccountsPayableBalance) },
                new object[] { "BALANCE SHEET", $"Net VAT Payable (Out {Theme.Money(tax.OutputVat)} − In {Theme.Money(tax.EligibleInputVat)} ± Adj {Theme.Money(tax.TaxAdjustments)} − Paid {Theme.Money(tax.VatPaid)})", tax.VatPaid > 0 && st.VatPayableBalance <= 0 ? $"{Theme.Money(0)} (PAID)" : (tax.AvailableVatCredit > 0 ? $"{Theme.Money(0)} (Credit: {Theme.Money(tax.AvailableVatCredit)})" : Theme.Money(st.VatPayableBalance)) },
                new object[] { "BALANCE SHEET", $"Income Tax Payable (Assessed {Theme.Money(st.IncomeTaxExpense)} − Paid {Theme.Money(st.IncomeTaxPaid)})", st.IncomeTaxPaid > 0 && st.TaxPayableBalance <= 0 ? $"{Theme.Money(0)} (PAID)" : Theme.Money(st.TaxPayableBalance) },
                new object[] { "BALANCE SHEET", "Total Liabilities", Theme.Money(st.TotalLiabilities) },
                new object[] { "BALANCE SHEET", "Owner's Equity", Theme.Money(st.OwnersEquity) },
                new object[] { "CASH FLOW", "Cash Inflow (Sales incl. VAT & AR Collections)", Theme.Money(st.CashFromSalesAndAr) },
                new object[] { "CASH FLOW", "Cash Paid for Operating Expenses & AP", "-" + Theme.Money(st.CashPaidForExpensesAndAp) },
                new object[] { "CASH FLOW", "Cash Paid for Payroll", "-" + Theme.Money(st.CashPaidForPayroll) },
                new object[] { "CASH FLOW", "Cash Paid for Inventory Purchases", "-" + Theme.Money(st.CashPaidForInventoryPurchases) },
                new object[] { "CASH FLOW", "Cash Paid for Taxes (VAT & Income Tax)", "-" + Theme.Money(st.CashPaidForTaxes) },
                new object[] { "CASH FLOW", "Net Cash Flow (Period)", Theme.Money(st.NetCashFlowPeriod) }
            };
            foreach (var r in rows) _gridStatements.Rows.Add(r);
        }

        private void BindTaxWorkspace(TaxWorkspaceDto ws)
        {
            var s = ws.Summary;

            _lblVatOut.Text = Theme.Money(s.OutputVat);
            _lblVatOutCap.Text = $"VATable Sales: {Theme.Money(s.TotalVatableSales)}";

            _lblVatIn.Text = Theme.Money(s.EligibleInputVat);
            _lblVatInCap.Text = $"VATable Purchases: {Theme.Money(s.TotalVatablePurchases)}";

            _lblVatNet.Text = Theme.Money(s.NetVatPayable);
            _lblVatNet.ForeColor = s.NetVatPayable > 0 ? Theme.Gold : Theme.Success;
            _lblVatNetCap.Text = s.AvailableVatCredit > 0
                ? $"Available VAT Credit: {Theme.Money(s.AvailableVatCredit)}"
                : $"Adjustments: {Theme.Money(s.TaxAdjustments)}";

            if (s.VatPaid > 0 && s.RemainingVatPayable <= 0)
            {
                _lblVatDue.Text = "PAID";
                _lblVatDue.ForeColor = Theme.Success;
                _lblVatDueCap.Text = $"Paid: {Theme.Money(s.VatPaid)}";
            }
            else if (s.AvailableVatCredit > 0)
            {
                _lblVatDue.Text = Theme.Money(s.AvailableVatCredit);
                _lblVatDue.ForeColor = Theme.Success;
                _lblVatDueCap.Text = "Carry-over VAT Credit";
            }
            else
            {
                _lblVatDue.Text = Theme.Money(s.RemainingVatPayable);
                _lblVatDue.ForeColor = s.RemainingVatPayable > 0 ? Theme.Warning : Theme.Text;
                _lblVatDueCap.Text = $"Paid: {Theme.Money(s.VatPaid)} • Unpaid";
            }

            _lblVatBanner.Text =
                $"{s.PeriodLabel} ({s.PeriodMode})  •  {s.VatRegistrationStatus} ({s.EffectiveVatRatePercent:0.##}% VAT)  •  Default: {(s.DefaultIsTaxInclusive ? "VAT-Inclusive" : "VAT-Exclusive")} ({s.DefaultTaxClassification})";

            _gridVatSummary.Rows.Clear();
            string vatStatusText = s.VatPaid > 0 && s.RemainingVatPayable <= 0
                ? $"{Theme.Money(0)} (Paid {Theme.Money(s.VatPaid)})"
                : (s.RemainingVatPayable > 0 ? $"{Theme.Money(s.RemainingVatPayable)} (Unpaid)" : Theme.Money(0));
            string corpStatusText = s.CorporateTaxPaid > 0 && s.RemainingCorporateTaxPayable <= 0
                ? $"{Theme.Money(0)} (Paid {Theme.Money(s.CorporateTaxPaid)})"
                : (s.RemainingCorporateTaxPayable > 0 ? $"{Theme.Money(s.RemainingCorporateTaxPayable)} (Unpaid)" : Theme.Money(0));

            var vatRows = new List<object[]>
            {
                new object[] { "OUTPUT VAT", "Total VATable Sales (Net ex-VAT)", Theme.Money(s.TotalVatableSales), "Completed VATable POS & Sales less returns/voids" },
                new object[] { "OUTPUT VAT", $"Output VAT ({s.EffectiveVatRatePercent:0.##}%)", Theme.Money(s.OutputVat), s.VatRegistrationStatus == VatRegistrationStatuses.NonVat ? "Entity is Non-VAT (0% Output VAT)" : "Collected Output VAT from VATable sales less returns" },
                new object[] { "OUTPUT VAT", "VAT-Exempt Sales", Theme.Money(s.VatExemptSales), "Sales classified as VAT-Exempt (0% VAT)" },
                new object[] { "OUTPUT VAT", "Zero-Rated Sales", Theme.Money(s.ZeroRatedSales), "Sales classified as Zero-Rated (0% VAT)" },
                new object[] { "INPUT VAT", "Total VATable Purchases (Net ex-VAT)", Theme.Money(s.TotalVatablePurchases), "Completed/Received Purchase Orders & Receipts" },
                new object[] { "INPUT VAT", "Eligible Input VAT", Theme.Money(s.EligibleInputVat), "Creditable Input VAT from VAT-Registered suppliers" },
                new object[] { "INPUT VAT", "Non-Creditable Purchases", Theme.Money(s.NonCreditablePurchases), "Exempt / Non-VAT supplier purchases (not creditable)" },
                new object[] { "NET VAT", "Tax Adjustments", Theme.Money(s.TaxAdjustments), "Recorded manual VAT adjustments / credit carry-overs" },
                new object[] { "NET VAT", "Net VAT Payable", Theme.Money(s.NetVatPayable), "Max(0, Output VAT − Eligible Input VAT + Adjustments)" },
                new object[] { "NET VAT", "Available VAT Credit", Theme.Money(s.AvailableVatCredit), "Excess Input VAT credit when Raw Net VAT < ₱0.00" },
                new object[] { "SETTLEMENT", "VAT Paid (Recorded Remittances)", Theme.Money(s.VatPaid), "Sum of Tax Payments & prior VAT remittance entries" },
                new object[] { "SETTLEMENT", "Remaining VAT Balance", vatStatusText, "Auto-calculation never marks taxes paid until payment is recorded" },
                new object[] { "INCOME TAX", $"Corporate Income Tax ({s.CorporateTaxRatePercent:0.##}%)", Theme.Money(s.CorporateTaxExpense), $"Applied on positive Operating Income ({Theme.Money(s.OperatingIncome)})" },
                new object[] { "INCOME TAX", "Remaining Corporate Tax Balance", corpStatusText, $"Assessed {Theme.Money(s.CorporateTaxExpense)} − Paid {Theme.Money(s.CorporateTaxPaid)}" }
            };
            foreach (var r in vatRows) _gridVatSummary.Rows.Add(r);

            _gridVatAdjustments.Rows.Clear();
            foreach (var a in ws.Adjustments)
            {
                _gridVatAdjustments.Rows.Add(
                    a.AdjustmentNumber,
                    a.AdjustmentDate.ToLocalTime().ToString("yyyy-MM-dd"),
                    a.TaxPeriod,
                    a.AdjustmentType,
                    (a.SignedAmount >= 0 ? "+" : "-") + Theme.Money(Math.Abs(a.SignedAmount)),
                    a.Reference ?? "—",
                    a.Reason,
                    a.RecordedBy ?? "—");
            }

            BindTaxTransactionsGrid();

            _gridTaxPayments.Rows.Clear();
            foreach (var p in ws.Payments)
            {
                decimal remAfter = Math.Max(0m, p.AmountPayable - p.AmountPaid);
                _gridTaxPayments.Rows.Add(
                    p.PaymentNumber,
                    p.PaymentDate.ToLocalTime().ToString("yyyy-MM-dd"),
                    p.TaxType,
                    p.TaxPeriod,
                    Theme.Money(p.AmountPayable),
                    Theme.Money(p.AmountPaid),
                    remAfter <= 0 ? $"{Theme.Money(0)} (Paid)" : Theme.Money(remAfter),
                    p.PaymentMethod,
                    p.BirReferenceNumber ?? "—",
                    p.SupportingDocument ?? "—",
                    p.RecordedBy ?? "—",
                    p.Notes ?? "");
            }

            var cfg = ws.ActiveConfiguration;
            _cboCfgStatus.SelectedItem = VatRegistrationStatuses.All.Contains(cfg.VatRegistrationStatus)
                ? cfg.VatRegistrationStatus
                : VatRegistrationStatuses.VatRegistered;
            _numCfgVat.Value = Math.Clamp(cfg.VatRatePercent, _numCfgVat.Minimum, _numCfgVat.Maximum);
            _numCfgCorp.Value = Math.Clamp(cfg.CorporateTaxRatePercent, _numCfgCorp.Minimum, _numCfgCorp.Maximum);
            _cboCfgDefaultClass.SelectedItem = TaxClassifications.All.Contains(cfg.DefaultTaxClassification)
                ? cfg.DefaultTaxClassification
                : TaxClassifications.Vatable;
            _txtCfgTin.Text = cfg.TinNumber ?? "";
            _chkCfgInclusive.Checked = cfg.DefaultIsTaxInclusive;
            _dtCfgEffective.Value = cfg.EffectiveFrom.Year >= 2000 ? cfg.EffectiveFrom.ToLocalTime().Date : DateTime.Today;
            _txtCfgNotes.Text = "";

            _gridCfgHistory.Rows.Clear();
            foreach (var h in ws.ConfigurationHistory)
            {
                _gridCfgHistory.Rows.Add(
                    h.EffectiveFrom.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                    h.VatRegistrationStatus,
                    $"{h.VatRatePercent:0.##}%",
                    $"{h.CorporateTaxRatePercent:0.##}%",
                    h.DefaultIsTaxInclusive ? "VAT-Inclusive" : "VAT-Exclusive",
                    h.DefaultTaxClassification,
                    h.TinNumber ?? "—",
                    h.IsActive ? "Active" : "Historical",
                    h.UpdatedBy ?? "—",
                    h.Notes ?? "");
            }
        }

        private void BindTaxTransactionsGrid()
        {
            _gridTaxTxs.Rows.Clear();
            if (_taxWorkspace == null)
            {
                _lblTxCount.Text = "0 transactions";
                return;
            }

            string src = _cboTxSource.SelectedItem?.ToString() ?? "All Sources";
            string q = _txtTxSearch.Text.Trim();

            var filtered = _taxWorkspace.Transactions.Where(t =>
            {
                if (src != "All Sources" && !string.Equals(t.SourceModule, src, StringComparison.OrdinalIgnoreCase))
                    return false;
                if (q.Length > 0 &&
                    !t.DocumentNumber.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                    !t.PartyName.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                    !t.TaxClassification.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                    !t.SourceModule.Contains(q, StringComparison.OrdinalIgnoreCase))
                    return false;
                return true;
            }).ToList();

            foreach (var t in filtered)
            {
                string vatStr = (t.VatAmount < 0 ? "-" : "") + Theme.Money(Math.Abs(t.VatAmount));
                _gridTaxTxs.Rows.Add(
                    t.Date.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                    t.SourceModule,
                    t.DocumentNumber,
                    t.PartyName,
                    t.PartyVatStatus,
                    t.TaxClassification,
                    t.PricingMode,
                    $"{t.EffectiveRatePercent:0.##}%",
                    Theme.Money(t.NetAmount),
                    vatStr,
                    Theme.Money(t.GrossAmount),
                    t.Status);
            }

            decimal netVatSum = filtered.Sum(t => t.VatAmount);
            _lblTxCount.Text = $"{filtered.Count} items • Filtered Net VAT Impact: {Theme.Money(netVatSum)}";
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
                UiKit.ConfigureAuditGrid(_grid,
                    ("Date", 105f, 115, false),
                    ("Type", 78f, 82, false),
                    ("Category", 105f, 105, true),
                    ("Ref", 95f, 95, true),
                    ("Method", 78f, 82, false),
                    ("Amount", 92f, 96, false),
                    ("Desc", 175f, 160, true),
                    ("By", 95f, 95, true));
            }
            else if (_mode == ViewMode.Payables || _mode == ViewMode.Receivables)
            {
                _grid.Columns.Add("Ref", "Ref #");
                _grid.Columns.Add("Party", _mode == ViewMode.Payables ? "Supplier" : "Customer");
                _grid.Columns.Add("Terms", "Terms");
                _grid.Columns.Add("Issued", "Issue Date");
                _grid.Columns.Add("Due", "Due Date");
                _grid.Columns.Add("Total", "Total");
                _grid.Columns.Add("Paid", "Paid");
                _grid.Columns.Add("Balance", "Balance");
                _grid.Columns.Add("Status", "Status");
                UiKit.ColorStatusColumn(_grid, "Status");
                _grid.Columns.Add(UiKit.GridButton("Action", "", 85));
                UiKit.ConfigureAuditGrid(_grid,
                    ("Ref", 88f, 92, false),
                    ("Party", 135f, 130, true),
                    ("Terms", 72f, 75, false),
                    ("Issued", 82f, 88, false),
                    ("Due", 82f, 88, false),
                    ("Total", 88f, 90, false),
                    ("Paid", 82f, 85, false),
                    ("Balance", 88f, 90, false),
                    ("Status", 78f, 82, false));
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
                UiKit.ConfigureAuditGrid(_grid,
                    ("PayNo", 92f, 96, false),
                    ("Date", 102f, 112, false),
                    ("Type", 70f, 72, false),
                    ("Target", 95f, 98, true),
                    ("Method", 78f, 82, false),
                    ("Amount", 92f, 96, false),
                    ("Ref", 100f, 98, true),
                    ("By", 95f, 96, true));
            }
            else if (_mode == ViewMode.ProductCosting)
            {
                _grid.Columns.Add("Code", "SKU");
                _grid.Columns.Add("Name", "Product");
                _grid.Columns.Add("Method", "Costing");
                _grid.Columns.Add("Qoh", "Stock");
                _grid.Columns.Add("AvgCost", "Inv Cost");
                _grid.Columns.Add("LastCost", "Last Purch");
                _grid.Columns.Add("Price", "Sell Price");
                _grid.Columns.Add("UnitProf", "Profit/Unit");
                _grid.Columns.Add("Margin", "Margin %");
                _grid.Columns.Add("Markup", "Markup %");
                _grid.Columns.Add("Sold", "Sold");
                _grid.Columns.Add("Rev", "Sales Rev");
                _grid.Columns.Add("Cogs", "COGS");
                _grid.Columns.Add("Gross", "Gross Profit");
                UiKit.ConfigureAuditGrid(_grid,
                    ("Code", 76f, 78, false),
                    ("Name", 130f, 125, true),
                    ("Method", 78f, 80, false),
                    ("Qoh", 58f, 60, false),
                    ("AvgCost", 80f, 82, false),
                    ("LastCost", 80f, 82, false),
                    ("Price", 80f, 82, false),
                    ("UnitProf", 80f, 82, false),
                    ("Margin", 68f, 70, false),
                    ("Markup", 68f, 70, false),
                    ("Sold", 58f, 60, false),
                    ("Rev", 85f, 86, false),
                    ("Cogs", 80f, 82, false),
                    ("Gross", 88f, 90, false));
            }
            else if (_mode == ViewMode.CostHistory)
            {
                _grid.Columns.Add("Date", "Received");
                _grid.Columns.Add("Prod", "Product");
                _grid.Columns.Add("Sup", "Supplier");
                _grid.Columns.Add("Po", "PO #");
                _grid.Columns.Add("Gr", "Receipt #");
                _grid.Columns.Add("Qty", "Qty Recv");
                _grid.Columns.Add("Pu", "Purch Cost");
                _grid.Columns.Add("Add", "Addtl Cost");
                _grid.Columns.Add("ExVat", "Unit ex-VAT");
                _grid.Columns.Add("PrevAvg", "Prev Avg Cost");
                _grid.Columns.Add("NewAvg", "New Avg Cost");
                UiKit.ConfigureAuditGrid(_grid,
                    ("Date", 102f, 112, false),
                    ("Prod", 140f, 135, true),
                    ("Sup", 115f, 115, true),
                    ("Po", 88f, 92, false),
                    ("Gr", 88f, 92, false),
                    ("Qty", 66f, 68, false),
                    ("Pu", 82f, 85, false),
                    ("Add", 78f, 80, false),
                    ("ExVat", 82f, 85, false),
                    ("PrevAvg", 88f, 90, false),
                    ("NewAvg", 88f, 90, false));
            }
            else if (_mode == ViewMode.Aging)
            {
                _grid.Columns.Add("Ref", "Ref #");
                _grid.Columns.Add("Party", "Party");
                _grid.Columns.Add("Terms", "Terms");
                _grid.Columns.Add("Due", "Due Date");
                _grid.Columns.Add("Days", "Days Overdue");
                _grid.Columns.Add("Bucket", "Aging Bucket");
                _grid.Columns.Add("Total", "Total");
                _grid.Columns.Add("Paid", "Paid");
                _grid.Columns.Add("Bal", "Balance");
                _grid.Columns.Add("Status", "Status");
                UiKit.ColorStatusColumn(_grid, "Status");
                UiKit.ConfigureAuditGrid(_grid,
                    ("Ref", 90f, 95, false),
                    ("Party", 135f, 130, true),
                    ("Terms", 75f, 78, false),
                    ("Due", 85f, 90, false),
                    ("Days", 78f, 82, false),
                    ("Bucket", 95f, 98, false),
                    ("Total", 88f, 92, false),
                    ("Paid", 85f, 88, false),
                    ("Bal", 88f, 92, false),
                    ("Status", 78f, 82, false));
            }
            else if (_mode == ViewMode.BranchPnl)
            {
                _grid.Columns.Add("Code", "Code");
                _grid.Columns.Add("Branch", "Branch");
                _grid.Columns.Add("Cnt", "Sales #");
                _grid.Columns.Add("Rev", "Sales Rev");
                _grid.Columns.Add("Oth", "Other Inc");
                _grid.Columns.Add("Cogs", "COGS");
                _grid.Columns.Add("Gross", "Gross Profit");
                _grid.Columns.Add("OpEx", "Direct OpEx");
                _grid.Columns.Add("Pay", "Payroll Exp");
                _grid.Columns.Add("Shared", "Shared Alloc");
                _grid.Columns.Add("Net", "Net Profit");
                _grid.Columns.Add("Margin", "Margin %");
                UiKit.ConfigureAuditGrid(_grid,
                    ("Code", 72f, 75, false),
                    ("Branch", 125f, 120, true),
                    ("Cnt", 65f, 68, false),
                    ("Rev", 88f, 90, false),
                    ("Oth", 82f, 85, false),
                    ("Cogs", 82f, 85, false),
                    ("Gross", 88f, 90, false),
                    ("OpEx", 85f, 88, false),
                    ("Pay", 85f, 88, false),
                    ("Shared", 85f, 88, false),
                    ("Net", 88f, 90, false),
                    ("Margin", 70f, 72, false));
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

        private async void OnRecordIncome(object? sender, EventArgs e)
        {
            using var dlg = new RecordIncomeDialog();
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }

        private async void OnManageCategories(object? sender, EventArgs e)
        {
            using var dlg = new ManageCategoriesDialog();
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }

        private async void OnConfigureAllocations(object? sender, EventArgs e)
        {
            using var dlg = new BranchAllocationsDialog();
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }

        private void OnExportPdf(object? sender, EventArgs e)
        {
            var p = ResolvePeriod();
            var title = _cboView.SelectedItem?.ToString() ?? "Finance Report";
            DataGridView targetGrid = _mode == ViewMode.Statements
                ? (_taxTabs.SelectedIndex switch { 1 => _gridVatSummary, 2 => _gridTaxTxs, 3 => _gridTaxPayments, _ => _gridStatements })
                : _grid;

            if (_mode == ViewMode.Statements && _taxTabs.SelectedIndex == 1) title = "VAT & Tax Summary Report";
            else if (_mode == ViewMode.Statements && _taxTabs.SelectedIndex == 0) title = "Financial Statements (Income, Balance Sheet & Cash Flow)";

            ReportExport.ExportGridPdf(
                this, targetGrid, title, p.Label, null,
                ("Revenue", _lblIncome.Text),
                ("COGS & OpEx", _lblExpense.Text),
                ("Net Profit", _lblProfit.Text),
                ("Cash Flow", _lblNet.Text));
        }

        private async void OnPayTax(object? sender, EventArgs e)
        {
            var p = ResolvePeriod();
            using var dlg = new PayTaxDialog(p.FromLocal, p.ToLocalExclusive, p.Mode, p.Key, p.Label, "Corporate Income Tax");
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }

        private async void OnPayVatQuick(object? sender, EventArgs e)
        {
            var p = ResolvePeriod();
            using var dlg = new PayTaxDialog(p.FromLocal, p.ToLocalExclusive, p.Mode, p.Key, p.Label, "Net VAT Payable");
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }

        private async void OnRecordAdjustment(object? sender, EventArgs e)
        {
            var p = ResolvePeriod();
            using var dlg = new TaxAdjustmentDialog(p.Key, p.Label);
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }

        private async void OnSaveTaxConfiguration(object? sender, EventArgs e)
        {
            _btnSaveCfg.Enabled = false;
            try
            {
                await _api.UpdateTaxConfigurationAsync(new UpdateTaxConfigurationRequest
                {
                    VatRegistrationStatus = _cboCfgStatus.SelectedItem?.ToString() ?? VatRegistrationStatuses.VatRegistered,
                    VatRatePercent = _numCfgVat.Value,
                    CorporateTaxRatePercent = _numCfgCorp.Value,
                    DefaultIsTaxInclusive = _chkCfgInclusive.Checked,
                    DefaultTaxClassification = _cboCfgDefaultClass.SelectedItem?.ToString() ?? TaxClassifications.Vatable,
                    TinNumber = string.IsNullOrWhiteSpace(_txtCfgTin.Text) ? null : _txtCfgTin.Text.Trim(),
                    EffectiveFrom = _dtCfgEffective.Value.Date == DateTime.Today ? DateTime.UtcNow : _dtCfgEffective.Value.Date.ToUniversalTime(),
                    Notes = string.IsNullOrWhiteSpace(_txtCfgNotes.Text) ? "Updated via Finance Tax Configuration" : _txtCfgNotes.Text.Trim()
                });
                Dialogs.Info(this, "Tax configuration saved. Historical rate history has been preserved.");
                await LoadAsync();
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to save tax configuration.", ex); }
            finally { _btnSaveCfg.Enabled = true; }
        }

        private void OnTaxSettings(object? sender, EventArgs e)
        {
            _cboView.SelectedIndex = (int)ViewMode.Statements;
            _taxTabs.SelectedIndex = 4;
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

            int left = 74, right = 18, top = 10, bottom = 28;
            int plotW = w - left - right, plotH = h - top - bottom;
            decimal max = _cashFlow.Count > 0 ? Math.Max(_cashFlow.Max(x => x.Income), _cashFlow.Max(x => x.Expense)) : 0;
            if (max <= 0) max = 1000m;

            using var gridPen = new Pen(Theme.Border, 1);
            using var lblBrush = new SolidBrush(Theme.Muted);
            using var lblFont = Theme.Font(8);
            using var incBrush = new SolidBrush(Theme.Success);
            using var expBrush = new SolidBrush(Theme.Danger);
            using var rightFmt = new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center };

            for (int i = 0; i <= 2; i++)
            {
                int y = top + i * plotH / 2;
                g.DrawLine(gridPen, left, y, w - right, y);
                decimal v = max * (2 - i) / 2m;
                string txt = v >= 1000 ? $"₱{v / 1000m:0.#}k" : $"₱{v:0}";
                g.DrawString(txt, lblFont, lblBrush, new RectangleF(2, y - 9, left - 8, 18), rightFmt);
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

