using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    [System.ComponentModel.DesignerCategory("Code")]
    public class ProcurementPage : PageBase
    {
        private readonly ProcurementApiService _api = new();
        private readonly OperationsApiService _opsApi = new();
        private enum ViewMode { Orders, Requests, Receipts }
        private ViewMode _mode = ViewMode.Orders;
        private List<Branch> _branches = new();

        private Label _lblTotalPos = null!;
        private Label _lblPendingApproval = null!;
        private Label _lblAwaitingDelivery = null!;
        private Label _lblTotalSpend = null!;

        private readonly ComboBox _cboView;
        private readonly TextBox _txtSearch;
        private readonly DataGridView _grid;
        private readonly GridPager _pager;

        public ProcurementPage()
            : base("Procurement Management", "Manage purchase requests, orders, approvals (price checks & delay discounts), and linked delivery status.")
        {
            if (Session.IsManagerOrAbove)
            {
                AddActions(
                    UiKit.Button("+ New Purchase Order", ButtonKind.Primary, 175, OnNewPo),
                    UiKit.Button("+ Purchase Request", ButtonKind.Secondary, 155, OnNewPr),
                    UiKit.Button("Approvals", ButtonKind.Secondary, 115, (_, _) =>
                    {
                        using var dlg = new ApprovalInboxDialog("Procurement");
                        if (dlg.ShowDialog(this) == DialogResult.OK) _ = LoadAsync();
                    }),
                    UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync())
                );
            }
            else
            {
                AddActions(
                    UiKit.Button("+ Purchase Request", ButtonKind.Primary, 155, OnNewPr),
                    UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync())
                );
            }

            SetCards(
                UiKit.SummaryCard("Total Purchase Orders", out _lblTotalPos, out _, Theme.Info),
                UiKit.SummaryCard("Pending Orders", out _lblPendingApproval, out _, Theme.Warning),
                UiKit.SummaryCard("Awaiting Delivery", out _lblAwaitingDelivery, out _, Theme.Gold),
                UiKit.SummaryCard("Total Received Value", out _lblTotalSpend, out _, Theme.Success)
            );

            _cboView = UiKit.Combo(210);
            if (Session.IsManagerOrAbove)
            {
                _cboView.Items.AddRange(new object[] { "Purchase Orders", "Purchase Requests", "Goods Receipts (History)" });
                _mode = ViewMode.Orders;
            }
            else
            {
                _cboView.Items.Add("Purchase Requests");
                _mode = ViewMode.Requests;
            }
            _cboView.SelectedIndex = 0;
            _cboView.SelectedIndexChanged += async (_, _) =>
            {
                _mode = !Session.IsManagerOrAbove
                    ? ViewMode.Requests
                    : (ViewMode)_cboView.SelectedIndex;
                await LoadAsync();
            };

            _txtSearch = UiKit.SearchBox("Search PO / PR #, supplier…", 260);
            var btnSearch = UiKit.Button("Search", ButtonKind.Secondary, 115, async (_, _) => await LoadAsync());
            AddFilters(_cboView, _txtSearch, btnSearch);

            _grid = UiKit.Grid();
            _grid.CellContentClick += OnGridClick;
            SetContent(_grid);

            _pager = new GridPager(_grid);
            SetFooter(_pager);
        }

        private string BranchLabel(int? branchId)
        {
            if (!branchId.HasValue) return "Main / All";
            var b = _branches.FirstOrDefault(x => x.BranchId == branchId.Value);
            if (b == null) return $"Branch #{branchId.Value}";
            return b.IsHeadOffice ? $"{b.BranchCode} (Main)" : b.BranchCode;
        }

        public override async Task LoadAsync()
        {
            ShowLoading("Loading procurement data…");
            try
            {
                if (Session.IsModuleEnabled(ErpModules.Branches))
                {
                    try { _branches = await _opsApi.GetBranchesAsync(); } catch { }
                }
                ConfigureColumns();

                if (!Session.IsManagerOrAbove || _mode == ViewMode.Requests)
                {
                    var reqs = await _api.GetRequestsAsync(branchId: Session.ActiveBranchId);
                    var term = _txtSearch.Text.Trim();
                    var filtered = string.IsNullOrWhiteSpace(term)
                        ? reqs
                        : reqs.Where(r => r.RequestNumber.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                                          r.RequestedBy.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();

                    if (Session.IsManagerOrAbove)
                    {
                        var ordersSummary = await _api.GetOrdersAsync(search: "", branchId: Session.ActiveBranchId);
                        _lblTotalPos.Text = ordersSummary.Count.ToString("#,##0");
                        _lblPendingApproval.Text = filtered.Count(r => r.Status == PurchaseRequestStatus.Pending).ToString("#,##0");
                        _lblAwaitingDelivery.Text = ordersSummary.Count(o => o.Status == PurchaseOrderStatus.Approved || o.Status == PurchaseOrderStatus.PartiallyReceived).ToString("#,##0");
                        _lblTotalSpend.Text = Theme.Money(filtered.Where(r => r.Status == PurchaseRequestStatus.Approved).Sum(r => r.Items.Sum(i => i.Quantity * i.EstimatedUnitCost)));
                    }
                    else
                    {
                        _lblTotalPos.Text = filtered.Count.ToString("#,##0");
                        _lblPendingApproval.Text = filtered.Count(r => r.Status == PurchaseRequestStatus.Pending).ToString("#,##0");
                        _lblAwaitingDelivery.Text = filtered.Count(r => r.Status == PurchaseRequestStatus.Approved).ToString("#,##0");
                        _lblTotalSpend.Text = Theme.Money(filtered.Sum(r => r.Items.Sum(i => i.Quantity * i.EstimatedUnitCost)));
                    }

                    bool hasBranches = Session.IsModuleEnabled(ErpModules.Branches);
                    var mainBranchId = _branches.FirstOrDefault(b => b.IsHeadOffice)?.BranchId;
                    var rows = filtered.Select(r => new object[]
                    {
                        r.PurchaseRequestId, r.RequestNumber, r.RequestDate.ToLocalTime().ToString("yyyy-MM-dd"),
                        BranchLabel(r.BranchId),
                        r.RequestedBy, r.NeededByDate?.ToLocalTime().ToString("yyyy-MM-dd") ?? "—",
                        r.Items.Count, r.Status,
                        !Session.IsManagerOrAbove ? "View"
                        : r.Status == PurchaseRequestStatus.Pending ? "Approve"
                        : r.Status == PurchaseRequestStatus.Approved ? "Create PO" : "View",
                        Session.IsManagerOrAbove && r.Status == PurchaseRequestStatus.Pending ? "Reject"
                        : (Session.IsManagerOrAbove && hasBranches && r.Status == PurchaseRequestStatus.Approved && r.BranchId.HasValue && r.BranchId != mainBranchId
                            ? "From Main"
                            : "Timeline")
                    }).ToList();
                    _pager.SetRows(rows, filtered.Select(r => (object?)r).ToList());
                    if (filtered.Count == 0) ShowEmpty("No purchase requests found.");
                    else HideState();
                    return;
                }

                var ordersTask = _api.GetOrdersAsync(search: _txtSearch.Text.Trim(), branchId: Session.ActiveBranchId);
                var receiptsTask = _api.GetReceiptsAsync(branchId: Session.ActiveBranchId);
                await Task.WhenAll(ordersTask, receiptsTask);

                var orders = ordersTask.Result;
                var receipts = receiptsTask.Result;

                _lblTotalPos.Text = orders.Count.ToString("#,##0");
                _lblPendingApproval.Text = orders.Count(o => o.Status == PurchaseOrderStatus.PendingApproval).ToString("#,##0");
                _lblAwaitingDelivery.Text = orders.Count(o => o.Status == PurchaseOrderStatus.Approved || o.Status == PurchaseOrderStatus.PartiallyReceived).ToString("#,##0");
                _lblTotalSpend.Text = Theme.Money(receipts.Sum(r => r.TotalCost));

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
                            BranchLabel(o.BranchId), o.SupplierName, o.LinkedDeliveryNumber ?? "Pending",
                            o.ExpectedDeliveryDate?.ToLocalTime().ToString("yyyy-MM-dd") ?? "—",
                            priceChg, delayStr, string.IsNullOrWhiteSpace(o.PaymentMethod) ? PaymentMethods.Cash : o.PaymentMethod,
                            Theme.Money(o.TotalAmount), o.Status, "Details"
                        };
                    }).ToList();
                    _pager.SetRows(rows, orders.Select(o => (object?)o).ToList());
                    if (orders.Count == 0) ShowEmpty("No purchase orders yet. Click '+ New Purchase Order' to create one.");
                    else HideState();
                }
                else
                {
                    var rows = receipts.Select(r => new object[]
                    {
                        r.GoodsReceiptId, r.ReceiptNumber, r.ReceivedDate.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                        r.PoNumber, BranchLabel(r.BranchId), r.SupplierName, r.DeliveryNoteNumber ?? "—",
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
                _grid.Columns.Add("Branch", "Branch");
                _grid.Columns.Add("Supplier", "Supplier");
                _grid.Columns.Add("Delivery", "Delivery #");
                _grid.Columns.Add("Expected", "Expected Arrival");
                _grid.Columns.Add("PriceChg", "Cost Variance");
                _grid.Columns.Add("Delay", "Delay / Discount");
                _grid.Columns.Add("Payment", "Payment");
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
                _grid.Columns.Add("Branch", "Branch");
                _grid.Columns.Add("By", "Requested By");
                _grid.Columns.Add("Needed", "Needed By");
                _grid.Columns.Add("Items", "Items");
                _grid.Columns.Add("Status", "Status");
                UiKit.ColorStatusColumn(_grid, "Status");
                _grid.Columns.Add(UiKit.GridButton("Action", "", 95));
                _grid.Columns.Add(UiKit.GridButton("Secondary", "", 95));
            }
            else
            {
                _grid.Columns.Add("Id", "ID"); _grid.Columns["Id"]!.Visible = false;
                _grid.Columns.Add("GrNumber", "Receipt #");
                _grid.Columns.Add("Date", "Received Date");
                _grid.Columns.Add("PoNumber", "PO #");
                _grid.Columns.Add("Branch", "Branch");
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
            if (e.RowIndex < 0) return;
            string col = _grid.Columns[e.ColumnIndex].Name;
            var tag = _grid.Rows[e.RowIndex].Tag;

            if (tag is PurchaseOrder po && col == "Action")
            {
                using var dlg = new PoDetailDialog(po.PurchaseOrderId);
                dlg.ShowDialog(this);
                if (dlg.Changed) await LoadAsync();
            }
            else if (tag is PurchaseRequest pr)
            {
                string itemsPreview = pr.Items.Count == 0
                    ? "No items"
                    : string.Join("\n", pr.Items.Select(i => $"• {i.Quantity:0.##}x {i.ProductName} (Est. {Theme.Money(i.EstimatedUnitCost)})"));

                if (col == "Secondary")
                {
                    if (Session.IsManagerOrAbove && pr.Status == PurchaseRequestStatus.Pending)
                    {
                        var reason = Dialogs.Prompt(this, $"Reject {pr.RequestNumber}",
                            $"Items:\n{itemsPreview}\n\nEnter required rejection reason:");
                        if (reason == null) return;
                        if (string.IsNullOrWhiteSpace(reason))
                        {
                            Dialogs.Warn(this, "Rejection reason is required.");
                            return;
                        }
                        try
                        {
                            await _api.RejectRequestAsync(pr.PurchaseRequestId, reason);
                            await LoadAsync();
                        }
                        catch (Exception ex) { Dialogs.Error(this, "Unable to reject purchase request.", ex); }
                    }
                    else if (Session.IsManagerOrAbove &&
                             Session.IsModuleEnabled(ErpModules.Branches) &&
                             pr.Status == PurchaseRequestStatus.Approved &&
                             pr.BranchId.HasValue &&
                             pr.BranchId != _branches.FirstOrDefault(b => b.IsHeadOffice)?.BranchId)
                    {
                        string branchTxt = BranchLabel(pr.BranchId);
                        if (Dialogs.Confirm(this,
                            $"Dispatch Main Branch stock to fulfill {pr.RequestNumber} ({branchTxt}) via Delivery Order?\n\n{itemsPreview}\n\n(Stock deducts from Main Branch when the branch receives the delivery.)",
                            "Fulfill from Main Branch"))
                        {
                            try
                            {
                                var res = await _api.FulfillRequestFromMainBranchAsync(pr.PurchaseRequestId, pr.BranchId);
                                Dialogs.Info(this, res.Message);
                                await LoadAsync();
                            }
                            catch (Exception ex) { Dialogs.Error(this, "Unable to fulfill request from Main Branch.", ex); }
                        }
                    }
                    else
                    {
                        using var tDlg = new TransactionTimelineDialog("PurchaseRequest", pr.PurchaseRequestId.ToString(), pr.RequestNumber);
                        tDlg.ShowDialog(this);
                    }
                    return;
                }

                if (col != "Action") return;

                if (Session.IsManagerOrAbove && pr.Status == PurchaseRequestStatus.Pending)
                {
                    if (Dialogs.Confirm(this, $"Approve purchase request {pr.RequestNumber}?\n\nRequested by: {pr.RequestedBy}\n{itemsPreview}", "Approve PR"))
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
                else if (Session.IsManagerOrAbove && pr.Status == PurchaseRequestStatus.Approved)
                {
                    using var dlg = new CreatePoDialog(pr);
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                        _cboView.SelectedIndex = 0;
                }
                else
                {
                    Dialogs.Info(this,
                        $"{pr.RequestNumber} ({pr.Status})\nRequested by: {pr.RequestedBy}\nRemarks: {pr.RejectionReason ?? pr.Remarks ?? pr.Notes ?? "—"}\n\n{itemsPreview}",
                        "Purchase Request Details");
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

