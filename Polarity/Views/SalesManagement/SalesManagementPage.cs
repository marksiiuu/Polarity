using System.Windows.Forms;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    /// <summary>
    /// Sales Management page: sales history, date &amp; status filters, receipt reprint,
    /// voids, and item returns.
    /// </summary>
    [System.ComponentModel.DesignerCategory("Code")]
    public class SalesManagementPage : PageBase
    {
        private readonly SalesApiService _api = new();
        private readonly Action _onOpenPos;

        private Label _lblCount = null!;
        private Label _lblNetSales = null!;
        private Label _lblRefunds = null!;
        private Label _lblVoided = null!;

        private DateTimePicker _dtFrom = null!;
        private DateTimePicker _dtTo = null!;
        private ComboBox _cboStatus = null!;
        private TextBox _txtSearch = null!;
        private DataGridView _grid = null!;
        private GridPager _pager = null!;

        private List<SaleSummaryDto> _sales = new();

        public SalesManagementPage(Action onOpenPos)
            : base("Sales Management", "Review POS transactions, reprint receipts, and process voids or returns.")
        {
            _onOpenPos = onOpenPos;

            AddActions(
                UiKit.Button("+ New POS Sale", ButtonKind.Primary, 145, (_, _) => _onOpenPos()),
                UiKit.Button("Export PDF", ButtonKind.Secondary, 115, OnExportPdf),
                UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync())
            );

            SetCards(
                UiKit.SummaryCard("Transactions", out _lblCount, out _, Theme.Info),
                UiKit.SummaryCard("Net Sales", out _lblNetSales, out _, Theme.Success),
                UiKit.SummaryCard("Total Refunded", out _lblRefunds, out _, Theme.Warning),
                UiKit.SummaryCard("Voided Sales", out _lblVoided, out _, Theme.Danger)
            );

            _dtFrom = UiKit.DatePicker(125);
            _dtFrom.Value = DateTime.Today.AddDays(-30);
            _dtTo = UiKit.DatePicker(125);
            _dtTo.Value = DateTime.Today;

            _cboStatus = UiKit.Combo(165);
            _cboStatus.Items.AddRange(new object[]
            {
                "All Status", SaleStatus.Completed, SaleStatus.PartiallyReturned, SaleStatus.Returned, SaleStatus.Voided
            });
            _cboStatus.SelectedIndex = 0;

            _txtSearch = UiKit.SearchBox("Invoice #, customer, or cashier…", 260);

            var btnApply = UiKit.Button("Apply", ButtonKind.Secondary, 85, async (_, _) => await LoadAsync());

            AddFilters(
                _cboStatus,
                UiKit.FilterLabel("From:", _dtFrom), _dtFrom,
                UiKit.FilterLabel("To:", _dtTo), _dtTo,
                _txtSearch, btnApply);

            _grid = UiKit.Grid();
            _grid.Columns.Add("SaleId", "ID");
            _grid.Columns.Add("SaleNumber", "Invoice #");
            _grid.Columns.Add("Date", "Date");
            _grid.Columns.Add("Customer", "Customer");
            _grid.Columns.Add("Items", "Items");
            _grid.Columns.Add("Payment", "Payment");
            _grid.Columns.Add("TaxClass", "VAT Class");
            _grid.Columns.Add("Tax", "VAT / Tax");
            _grid.Columns.Add("Total", "Total");
            _grid.Columns.Add("Refunded", "Refunded");
            _grid.Columns.Add("Cashier", "Cashier");
            _grid.Columns.Add("Status", "Status");

            _grid.Columns["SaleId"]!.Visible = false;
            _grid.Columns["SaleNumber"]!.FillWeight = 95;
            _grid.Columns["Date"]!.FillWeight = 85;
            _grid.Columns["Customer"]!.FillWeight = 105;
            _grid.Columns["Items"]!.FillWeight = 42;
            _grid.Columns["Payment"]!.FillWeight = 60;
            _grid.Columns["TaxClass"]!.FillWeight = 72;
            _grid.Columns["Tax"]!.FillWeight = 65;
            _grid.Columns["Total"]!.FillWeight = 75;
            _grid.Columns["Refunded"]!.FillWeight = 70;
            _grid.Columns["Cashier"]!.FillWeight = 90;
            _grid.Columns["Status"]!.FillWeight = 80;

            UiKit.ColorStatusColumn(_grid, "Status");
            _grid.Columns.Add(UiKit.GridButton("View", "Details", 82));
            _grid.CellContentClick += OnGridClick;
            _grid.CellDoubleClick += OnGridClick;

            SetContent(_grid);
            _pager = new GridPager(_grid);
            SetFooter(_pager);
        }

        public override async Task LoadAsync()
        {
            if (_dtFrom.Value.Date > _dtTo.Value.Date)
            {
                Dialogs.Warn(this, "'From' date cannot be later than 'To' date.");
                return;
            }
            ShowLoading("Loading sales transactions…");
            try
            {
                string? status = _cboStatus.SelectedIndex <= 0 ? null : _cboStatus.SelectedItem?.ToString();
                _sales = await _api.GetSalesAsync(
                    _dtFrom.Value.Date,
                    _dtTo.Value.Date.AddDays(1),
                    status,
                    _txtSearch.Text.Trim(),
                    branchId: Session.ActiveBranchId);

                var valid = _sales.Where(s => s.Status != SaleStatus.Voided).ToList();
                _lblCount.Text = _sales.Count.ToString("#,##0");
                _lblNetSales.Text = Theme.Money(valid.Sum(s => s.Total - s.RefundedAmount));
                _lblRefunds.Text = Theme.Money(valid.Sum(s => s.RefundedAmount));
                _lblVoided.Text = _sales.Count(s => s.Status == SaleStatus.Voided).ToString("#,##0");

                var rows = _sales.Select(s => new object[]
                {
                    s.SaleId,
                    s.SaleNumber,
                    s.SaleDate.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                    s.CustomerName ?? "Walk-in",
                    s.ItemCount,
                    s.PaymentMethod,
                    s.TaxClassification,
                    Theme.Money(s.TaxAmount),
                    Theme.Money(s.Total),
                    Theme.Money(s.RefundedAmount),
                    s.CashierName,
                    s.Status,
                    "Details"
                }).ToList();

                var tags = _sales.Select(s => (object?)s.SaleId).ToList();
                _pager.SetRows(rows, tags);

                if (_sales.Count == 0)
                    ShowEmpty("No sales match the selected filters.");
                else
                    HideState();
            }
            catch (Exception ex)
            {
                ShowError("Unable to load sales: " + ex.Message, LoadAsync);
            }
        }

        private void OnExportPdf(object? sender, EventArgs e)
        {
            try
            {
                string period = $"{_dtFrom.Value:yyyy-MM-dd} to {_dtTo.Value:yyyy-MM-dd}";
                ReportExport.ExportGridPdf(
                    this,
                    _grid,
                    "Sales Transactions Report",
                    period,
                    null,
                    ("Transactions", _lblCount.Text),
                    ("Net Sales", _lblNetSales.Text),
                    ("Total Refunded", _lblRefunds.Text),
                    ("Voided Sales", _lblVoided.Text));
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Unable to export sales PDF report.", ex);
            }
        }

        private async void OnGridClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0) return;
            if (sender == _grid && e.ColumnIndex >= 0 && _grid.Columns[e.ColumnIndex] is DataGridViewButtonColumn == false && e.RowIndex >= 0)
            {
                // allow double click anywhere, single click on button
            }
            if (_grid.Rows[e.RowIndex].Tag is not int saleId) return;

            using var dlg = new SaleDetailDialog(saleId);
            dlg.ShowDialog(this);
            if (dlg.Changed)
                await LoadAsync();
        }
    }
}

