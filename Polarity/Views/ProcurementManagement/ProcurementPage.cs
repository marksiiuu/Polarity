using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    [System.ComponentModel.DesignerCategory("Code")]
    public class ProcurementPage : PageBase
    {
        private readonly ProcurementApiService _api = new();
        private enum ViewMode { Orders, Requests, Receipts }
        private ViewMode _mode = ViewMode.Orders;

        private Label _lblTotalPos = null!;
        private Label _lblPendingApproval = null!;
        private Label _lblAwaitingDelivery = null!;
        private Label _lblTotalSpend = null!;

        private ComboBox _cboView = null!;
        private TextBox _txtSearch = null!;
        private DataGridView _grid = null!;
        private GridPager _pager = null!;

        public ProcurementPage()
            : base("Procurement Management", "Manage purchase requests, orders, approvals (price checks & delay discounts), and linked delivery status.")
        {
            AddActions(
                UiKit.Button("+ New Purchase Order", ButtonKind.Primary, 175, OnNewPo),
                UiKit.Button("+ Purchase Request", ButtonKind.Secondary, 155, OnNewPr),
                UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync())
            );

            SetCards(
                UiKit.SummaryCard("Total Purchase Orders", out _lblTotalPos, out _, Theme.Info),
                UiKit.SummaryCard("Pending Approval", out _lblPendingApproval, out _, Theme.Warning),
                UiKit.SummaryCard("Awaiting Delivery", out _lblAwaitingDelivery, out _, Theme.Gold),
                UiKit.SummaryCard("Total Received Value", out _lblTotalSpend, out _, Theme.Success)
            );

            _cboView = UiKit.Combo(200);
            _cboView.Items.AddRange(new object[] { "Purchase Orders", "Purchase Requests", "Goods Receipts (History)" });
            _cboView.SelectedIndex = 0;
            _cboView.SelectedIndexChanged += async (_, _) =>
            {
                _mode = (ViewMode)_cboView.SelectedIndex;
                await LoadAsync();
            };

            _txtSearch = UiKit.SearchBox("Search PO #, supplier…", 260);
            var btnSearch = UiKit.Button("Search", ButtonKind.Secondary, 115, async (_, _) => await LoadAsync());
            AddFilters(_cboView, _txtSearch, btnSearch);

            _grid = UiKit.Grid();
            _grid.CellContentClick += OnGridClick;
            SetContent(_grid);

            _pager = new GridPager(_grid);
            SetFooter(_pager);
        }

        public override async Task LoadAsync()
        {
            ShowLoading("Loading procurement data…");
            try
            {
                var ordersTask = _api.GetOrdersAsync(search: _txtSearch.Text.Trim());
                var receiptsTask = _api.GetReceiptsAsync();
                await Task.WhenAll(ordersTask, receiptsTask);

                var orders = ordersTask.Result;
                var receipts = receiptsTask.Result;

                _lblTotalPos.Text = orders.Count.ToString("#,##0");
                _lblPendingApproval.Text = orders.Count(o => o.Status == PurchaseOrderStatus.PendingApproval).ToString("#,##0");
                _lblAwaitingDelivery.Text = orders.Count(o => o.Status == PurchaseOrderStatus.Approved || o.Status == PurchaseOrderStatus.PartiallyReceived).ToString("#,##0");
                _lblTotalSpend.Text = Theme.Money(receipts.Sum(r => r.TotalCost));

                ConfigureColumns();

                if (_mode == ViewMode.Orders)
                {
                    var rows = orders.Select(o =>
                    {
                        string priceChg = o.PriceVarianceAmount == 0m
                            ? "No Change"
                            : (o.PriceVarianceAmount > 0m ? $"+{Theme.Money(o.PriceVarianceAmount)}" : $"-{Theme.Money(Math.Abs(o.PriceVarianceAmount))}");
                        string delayStr = o.IsDelayed
                            ? (o.DelayDiscountAmount > 0m ? $"Delayed (-{Theme.Money(o.DelayDiscountAmount)})" : "Delayed")
                            : "On Schedule";
                        return new object[]
                        {
                            o.PurchaseOrderId, o.PoNumber, o.OrderDate.ToLocalTime().ToString("yyyy-MM-dd"),
                            o.SupplierName, o.LinkedDeliveryNumber ?? "Pending",
                            o.ExpectedDeliveryDate?.ToLocalTime().ToString("yyyy-MM-dd") ?? "—",
                            priceChg, delayStr, Theme.Money(o.TotalAmount), o.Status, "Details"
                        };
                    }).ToList();
                    _pager.SetRows(rows, orders.Select(o => (object?)o).ToList());
                    if (orders.Count == 0) ShowEmpty("No purchase orders yet. Click '+ New Purchase Order' to create one.");
                    else HideState();
                }
                else if (_mode == ViewMode.Requests)
                {
                    var reqs = await _api.GetRequestsAsync();
                    var rows = reqs.Select(r => new object[]
                    {
                        r.PurchaseRequestId, r.RequestNumber, r.RequestDate.ToLocalTime().ToString("yyyy-MM-dd"),
                        r.RequestedBy, r.NeededByDate?.ToLocalTime().ToString("yyyy-MM-dd") ?? "—",
                        r.Items.Count, r.Status,
                        r.Status == PurchaseRequestStatus.Pending ? "Approve" :
                        r.Status == PurchaseRequestStatus.Approved ? "Create PO" : "—"
                    }).ToList();
                    _pager.SetRows(rows, reqs.Select(r => (object?)r).ToList());
                    if (reqs.Count == 0) ShowEmpty("No purchase requests yet.");
                    else HideState();
                }
                else
                {
                    var rows = receipts.Select(r => new object[]
                    {
                        r.GoodsReceiptId, r.ReceiptNumber, r.ReceivedDate.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                        r.PoNumber, r.SupplierName, r.DeliveryNoteNumber ?? "—",
                        r.Items.Count, r.TaxClassification, Theme.Money(r.InputVatAmount), Theme.Money(r.TotalCost), r.ReceivedBy
                    }).ToList();
                    _pager.SetRows(rows);
                    if (receipts.Count == 0) ShowEmpty("No goods receipts recorded yet.");
                    else HideState();
                }
            }
            catch (Exception ex)
            {
                ShowError("Unable to load procurement data: " + ex.Message, LoadAsync);
            }
        }

        private void ConfigureColumns()
        {
            _grid.Columns.Clear();
            if (_mode == ViewMode.Orders)
            {
                _grid.Columns.Add("Id", "ID"); _grid.Columns["Id"]!.Visible = false;
                _grid.Columns.Add("PoNumber", "PO #");
                _grid.Columns.Add("Date", "Order Date");
                _grid.Columns.Add("Supplier", "Supplier");
                _grid.Columns.Add("Delivery", "Delivery #");
                _grid.Columns.Add("Expected", "Expected Arrival");
                _grid.Columns.Add("PriceChg", "Price Change");
                _grid.Columns.Add("Delay", "Delay / Discount");
                _grid.Columns.Add("Total", "Total Amount");
                _grid.Columns.Add("Status", "Status");
                UiKit.ColorStatusColumn(_grid, "Status");
                _grid.Columns.Add(UiKit.GridButton("Action", "Details", 85));
            }
            else if (_mode == ViewMode.Requests)
            {
                _grid.Columns.Add("Id", "ID"); _grid.Columns["Id"]!.Visible = false;
                _grid.Columns.Add("ReqNumber", "PR #");
                _grid.Columns.Add("Date", "Date");
                _grid.Columns.Add("By", "Requested By");
                _grid.Columns.Add("Needed", "Needed By");
                _grid.Columns.Add("Items", "Items");
                _grid.Columns.Add("Status", "Status");
                UiKit.ColorStatusColumn(_grid, "Status");
                _grid.Columns.Add(UiKit.GridButton("Action", "", 95));
            }
            else
            {
                _grid.Columns.Add("Id", "ID"); _grid.Columns["Id"]!.Visible = false;
                _grid.Columns.Add("GrNumber", "Receipt #");
                _grid.Columns.Add("Date", "Received Date");
                _grid.Columns.Add("PoNumber", "PO #");
                _grid.Columns.Add("Supplier", "Supplier");
                _grid.Columns.Add("Dr", "Delivery Note");
                _grid.Columns.Add("Items", "Lines");
                _grid.Columns.Add("TaxClass", "VAT Class");
                _grid.Columns.Add("Vat", "Input VAT");
                _grid.Columns.Add("Cost", "Total Cost");
                _grid.Columns.Add("By", "Received By");
            }
        }

        private async void OnGridClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Columns[e.ColumnIndex].Name != "Action") return;
            var tag = _grid.Rows[e.RowIndex].Tag;

            if (tag is PurchaseOrder po)
            {
                using var dlg = new PoDetailDialog(po.PurchaseOrderId);
                dlg.ShowDialog(this);
                if (dlg.Changed) await LoadAsync();
            }
            else if (tag is PurchaseRequest pr)
            {
                if (pr.Status == PurchaseRequestStatus.Pending)
                {
                    if (Dialogs.Confirm(this, $"Approve purchase request {pr.RequestNumber}?", "Approve PR"))
                    {
                        try
                        {
                            await _api.ApproveRequestAsync(pr.PurchaseRequestId);
                            await LoadAsync();
                        }
                        catch (Exception ex)
                        {
                            Dialogs.Error(this, "Unable to approve purchase request.", ex);
                        }
                    }
                }
                else if (pr.Status == PurchaseRequestStatus.Approved)
                {
                    using var dlg = new CreatePoDialog(pr);
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                        _cboView.SelectedIndex = 0;
                }
            }
        }

        private async void OnNewPo(object? sender, EventArgs e)
        {
            using var dlg = new CreatePoDialog();
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }

        private async void OnNewPr(object? sender, EventArgs e)
        {
            using var dlg = new CreatePrDialog();
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                _cboView.SelectedIndex = 1;
                await LoadAsync();
            }
        }
    }
}

