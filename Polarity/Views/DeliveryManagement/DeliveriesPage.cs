using System.Drawing;
using System.Windows.Forms;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    [System.ComponentModel.DesignerCategory("Code")]
    public class DeliveriesPage : PageBase
    {
        private readonly OperationsApiService _api = new();
        private readonly HrApiService _hrApi = new();
        private readonly SalesApiService _salesApi = new();
        private Label _lblTotal = null!, _lblPending = null!, _lblInTransit = null!, _lblDelivered = null!;
        private ComboBox _cboType = null!;
        private ComboBox _cboStatus = null!;
        private TextBox _txtSearch = null!;
        private DataGridView _grid = null!;
        private GridPager _pager = null!;
        private List<Employee> _employees = new();
        private List<Customer> _customers = new();

        public DeliveriesPage()
            : base("Deliveries Management", "Track outbound shipments and receive arrived procurement deliveries directly into inventory.")
        {
            AddActions(
                UiKit.Button("+ New Delivery Order", ButtonKind.Primary, 175, OnNewDelivery),
                UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync())
            );

            SetCards(
                UiKit.SummaryCard("Total Deliveries", out _lblTotal, out _, Theme.Info),
                UiKit.SummaryCard("Pending", out _lblPending, out _, Theme.Warning),
                UiKit.SummaryCard("In Transit", out _lblInTransit, out _, Theme.Gold),
                UiKit.SummaryCard("Delivered / Received", out _lblDelivered, out _, Theme.Success)
            );

            _cboType = UiKit.Combo(175);
            _cboType.Items.AddRange(new object[] { "All Types", DeliveryTypes.InboundProcurement, DeliveryTypes.BranchTransfer, DeliveryTypes.OutboundCustomer });
            _cboType.SelectedIndex = 0;
            _cboType.SelectedIndexChanged += async (_, _) => await LoadAsync();

            _cboStatus = UiKit.Combo(145);
            _cboStatus.Items.Add("All Status");
            _cboStatus.Items.AddRange(DeliveryStatus.All);
            _cboStatus.SelectedIndex = 0;

            _txtSearch = UiKit.SearchBox("Delivery #, PO #, party, receiver…", 240);
            var btnApply = UiKit.Button("Apply", ButtonKind.Secondary, 85, async (_, _) => await LoadAsync());
            AddFilters(_cboType, _cboStatus, _txtSearch, btnApply);

            _grid = UiKit.Grid();
            _grid.Columns.Add("Num", "Delivery #");
            _grid.Columns.Add("Type", "Type");
            _grid.Columns.Add("Ref", "PO / Invoice #");
            _grid.Columns.Add("Party", "Supplier / Customer");
            _grid.Columns.Add("Driver", "Assigned To");
            _grid.Columns.Add("Sched", "Expected Arrival");
            _grid.Columns.Add("Delay", "Delay / Discount");
            _grid.Columns.Add("ReceivedBy", "Received By / Proof");
            _grid.Columns.Add("Status", "Status");
            UiKit.ColorStatusColumn(_grid, "Status");
            _grid.Columns.Add(UiKit.GridButton("Action", "", 95));
            _grid.CellContentClick += OnGridClick;

            SetContent(_grid);
            _pager = new GridPager(_grid);
            SetFooter(_pager);
        }

        public override async Task LoadAsync()
        {
            ShowLoading("Loading delivery orders…");
            try
            {
                string? status = _cboStatus.SelectedIndex <= 0 ? null : _cboStatus.SelectedItem?.ToString();
                string? deliveryType = _cboType.SelectedIndex <= 0 ? null : _cboType.SelectedItem?.ToString();
                var delivTask = _api.GetDeliveriesAsync(status, _txtSearch.Text.Trim(), deliveryType, Session.ActiveBranchId);
                var empTask = LoadEmployeesSafeAsync();
                var custTask = LoadCustomersSafeAsync();
                await Task.WhenAll(delivTask, empTask, custTask);

                var list = delivTask.Result;
                _employees = empTask.Result;
                _customers = custTask.Result;

                _lblTotal.Text = list.Count.ToString("#,##0");
                _lblPending.Text = list.Count(d => d.Status == DeliveryStatus.Pending).ToString("#,##0");
                _lblInTransit.Text = list.Count(d => d.Status == DeliveryStatus.InTransit).ToString("#,##0");
                _lblDelivered.Text = list.Count(d => d.Status == DeliveryStatus.Delivered).ToString("#,##0");

                _pager.SetRows(list.Select(d =>
                {
                    bool isInbound = d.DeliveryType == DeliveryTypes.InboundProcurement;
                    bool isTransfer = d.DeliveryType == DeliveryTypes.BranchTransfer;
                    string typeLabel = isInbound ? "Inbound PO" : (isTransfer ? "Branch Transfer" : "Outbound");
                    string refNum = isInbound
                        ? (d.PoNumber ?? "—")
                        : (isTransfer ? $"{d.TransferProductName} x{d.TransferQuantity:0.##}" : (d.SaleNumber ?? "—"));
                    string party = isTransfer
                        ? $"{d.SupplierName ?? "Main"} -> {d.CustomerName}"
                        : (isInbound ? (d.SupplierName ?? d.CustomerName) : d.CustomerName);
                    string delayTxt = d.IsDelayed
                        ? (d.DelayDiscountAmount > 0m ? $"Delayed (-{Theme.Money(d.DelayDiscountAmount)})" : "Delayed")
                        : "On Schedule";
                    string recBy = d.ReceivedBy ?? d.ProofOfDelivery ?? "—";
                    string act = (isInbound || isTransfer)
                        ? (d.Status is DeliveryStatus.Pending or DeliveryStatus.InTransit ? "Receive" : "View")
                        : "Update";
                    return new object[]
                    {
                        d.DeliveryNumber, typeLabel, refNum, party,
                        d.AssignedPersonnel ?? "Unassigned",
                        d.ScheduledDate.ToLocalTime().ToString("yyyy-MM-dd"),
                        delayTxt, recBy, d.Status, act
                    };
                }).ToList(), list.Select(d => (object?)d).ToList());

                if (list.Count == 0) ShowEmpty("No delivery orders found."); else HideState();
            }
            catch (Exception ex) { ShowError("Unable to load deliveries: " + ex.Message, LoadAsync); }
        }

        private async Task<List<Employee>> LoadEmployeesSafeAsync()
        {
            try { return await _hrApi.GetEmployeesAsync(activeOnly: true); }
            catch { return new List<Employee>(); }
        }

        private async Task<List<Customer>> LoadCustomersSafeAsync()
        {
            try { return await _salesApi.GetCustomersAsync(); }
            catch { return new List<Customer>(); }
        }

        private async void OnNewDelivery(object? sender, EventArgs e)
        {
            using var dlg = new NewDeliveryDialog(_employees, _customers);
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }

        private async void OnGridClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Columns[e.ColumnIndex].Name != "Action") return;
            if (_grid.Rows[e.RowIndex].Tag is not DeliveryOrder d) return;

            if (d.DeliveryType == DeliveryTypes.InboundProcurement)
            {
                using var dlg = new ReceivePoDeliveryDialog(d, _employees);
                if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
                return;
            }
            if (d.DeliveryType == DeliveryTypes.BranchTransfer)
            {
                using var dlg = new ReceiveBranchTransferDialog(d, _employees);
                if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
                return;
            }

            using var uDlg = new UpdateDeliveryDialog(d, _employees);
            if (uDlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }

        [System.ComponentModel.DesignerCategory("Code")]
        private sealed class NewDeliveryDialog : DialogBase
        {
            private readonly OperationsApiService _api = new();
            private readonly List<Customer> _customers;
            private readonly TextBox _cust = UiKit.TextBox("Customer name *", 400);
            private readonly TextBox _phone = UiKit.ContactBox("09XXXXXXXXX (11 digits)", 190);
            private readonly DateTimePicker _sched = UiKit.DatePicker(190);
            private readonly TextBox _addr = UiKit.TextBox("Full delivery address *", 400);
            private readonly TextBox _details = UiKit.TextBox("Order / items summary", 400);
            private readonly ComboBox _cboDriver = UiKit.Combo(190);
            private readonly TextBox _saleNo = UiKit.TextBox("Invoice # (optional)", 190);
            private readonly Button _save;

            public NewDeliveryDialog(List<Employee> employees, List<Customer> customers) : base("New Delivery Order", 470, 500)
            {
                _customers = customers;
                _sched.Value = DateTime.Today.AddDays(1);

                var ac = new AutoCompleteStringCollection();
                foreach (var c in _customers)
                    ac.Add(c.CustomerName);
                _cust.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
                _cust.AutoCompleteSource = AutoCompleteSource.CustomSource;
                _cust.AutoCompleteCustomSource = ac;
                _cust.TextChanged += OnCustomerNameChanged;

                _cboDriver.Items.Add("Unassigned");
                foreach (var emp in employees)
                    _cboDriver.Items.Add(emp.FullName);
                _cboDriver.SelectedIndex = 0;

                var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
                stack.Controls.Add(UiKit.Field("Customer Name *", _cust, 400));
                var r1 = new FlowLayoutPanel { Width = 420, Height = 66, Margin = Padding.Empty, WrapContents = false };
                r1.Controls.Add(UiKit.Field("Contact Number", _phone, 190));
                r1.Controls.Add(UiKit.Field("Scheduled Date", _sched, 190));
                stack.Controls.Add(r1);
                stack.Controls.Add(UiKit.Field("Delivery Address *", _addr, 400));
                stack.Controls.Add(UiKit.Field("Order Details", _details, 400));
                var r2 = new FlowLayoutPanel { Width = 420, Height = 66, Margin = Padding.Empty, WrapContents = false };
                r2.Controls.Add(UiKit.Field("Assigned Personnel", _cboDriver, 190));
                r2.Controls.Add(UiKit.Field("Invoice #", _saleNo, 190));
                stack.Controls.Add(r2);
                Body.Controls.Add(stack);

                _save = AddFooterButton("Create Delivery", ButtonKind.Primary, OnSave, 145);
                AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);
            }

            private void OnCustomerNameChanged(object? sender, EventArgs e)
            {
                string name = _cust.Text.Trim();
                if (string.IsNullOrEmpty(name)) return;
                var match = _customers.FirstOrDefault(c =>
                    string.Equals(c.CustomerName, name, StringComparison.OrdinalIgnoreCase));
                if (match != null)
                {
                    if (!string.IsNullOrWhiteSpace(match.ContactNumber))
                        _phone.Text = match.ContactNumber;
                    if (!string.IsNullOrWhiteSpace(match.Address))
                        _addr.Text = match.Address;
                }
            }

            private async void OnSave(object? sender, EventArgs e)
            {
                if (string.IsNullOrWhiteSpace(_cust.Text) || string.IsNullOrWhiteSpace(_addr.Text))
                {
                    Dialogs.Warn(this, "Customer name and delivery address are required.");
                    return;
                }
                if (!UiKit.IsValidContact(_phone.Text))
                {
                    Dialogs.Warn(this, "Contact number must be exactly 11 digits (numbers only).");
                    return;
                }
                _save.Enabled = false;
                try
                {
                    string? driver = _cboDriver.SelectedIndex <= 0 ? null : _cboDriver.SelectedItem?.ToString();
                    await _api.CreateDeliveryAsync(new DeliveryOrder
                    {
                        CustomerName = _cust.Text.Trim(),
                        ContactNumber = _phone.Text.Trim(),
                        DeliveryAddress = _addr.Text.Trim(),
                        OrderDetails = _details.Text.Trim(),
                        AssignedPersonnel = driver,
                        SaleNumber = _saleNo.Text.Trim(),
                        ScheduledDate = _sched.Value
                    });
                    DialogResult = DialogResult.OK;
                }
                catch (Exception ex) { Dialogs.Error(this, "Unable to create delivery order.", ex); }
                finally { _save.Enabled = true; }
            }
        }

        [System.ComponentModel.DesignerCategory("Code")]
        private sealed class UpdateDeliveryDialog : DialogBase
        {
            private readonly OperationsApiService _api = new();
            private readonly DeliveryOrder _d;
            private readonly ComboBox _cboStatus = UiKit.Combo(400);
            private readonly ComboBox _cboDriver = UiKit.Combo(400);
            private readonly TextBox _proof = UiKit.TextBox("Recipient name / signature / photo ref", 400);
            private readonly Button _save;

            public UpdateDeliveryDialog(DeliveryOrder d, List<Employee> employees) : base($"Update Delivery — {d.DeliveryNumber}", 470, 360)
            {
                _d = d;
                _cboStatus.Items.AddRange(DeliveryStatus.All);
                _cboStatus.SelectedItem = d.Status;

                _cboDriver.Items.Add("Unassigned");
                foreach (var emp in employees)
                    _cboDriver.Items.Add(emp.FullName);
                if (!string.IsNullOrWhiteSpace(d.AssignedPersonnel))
                {
                    int idx = _cboDriver.Items.IndexOf(d.AssignedPersonnel);
                    if (idx < 0)
                    {
                        _cboDriver.Items.Add(d.AssignedPersonnel);
                        idx = _cboDriver.Items.Count - 1;
                    }
                    _cboDriver.SelectedIndex = idx;
                }
                else
                {
                    _cboDriver.SelectedIndex = 0;
                }

                _proof.Text = d.ProofOfDelivery ?? "";

                var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
                stack.Controls.Add(UiKit.Field("Status", _cboStatus, 400));
                stack.Controls.Add(UiKit.Field("Assigned Personnel", _cboDriver, 400));
                stack.Controls.Add(UiKit.Field("Proof of Delivery", _proof, 400));
                Body.Controls.Add(stack);

                _save = AddFooterButton("Save Update", ButtonKind.Primary, OnSave, 130);
                AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);
            }

            private async void OnSave(object? sender, EventArgs e)
            {
                _save.Enabled = false;
                try
                {
                    string? driver = _cboDriver.SelectedIndex <= 0 ? null : _cboDriver.SelectedItem?.ToString();
                    await _api.UpdateDeliveryStatusAsync(_d.DeliveryOrderId,
                        _cboStatus.SelectedItem?.ToString() ?? DeliveryStatus.Pending,
                        _proof.Text.Trim(), driver);
                    DialogResult = DialogResult.OK;
                }
                catch (Exception ex) { Dialogs.Error(this, "Unable to update delivery.", ex); }
                finally { _save.Enabled = true; }
            }
        }

        [System.ComponentModel.DesignerCategory("Code")]
        private sealed class ReceivePoDeliveryDialog : DialogBase
        {
            private readonly OperationsApiService _api = new();
            private readonly DeliveryOrder _delivery;
            private readonly string _clientRef = Guid.NewGuid().ToString("N");
            private DeliveryDetailDto? _detail;

            private readonly Label _lblHeaderInfo;
            private readonly Label _lblDelaySummary;
            private readonly ComboBox _cboReceiver = UiKit.Combo(245);
            private readonly TextBox _txtDrNo = UiKit.TextBox("Supplier DR / Note #", 250);
            private readonly CheckBox _chkDelayArrival = new() { Text = "Arrival Delayed — Apply Discount (%)", AutoSize = true, ForeColor = Theme.Warning, Font = Theme.BodyBold, Margin = new Padding(0, 6, 10, 0) };
            private readonly NumericUpDown _numDelayPct = UiKit.Number(0m, 100m, 2, 105, 5m);
            private readonly TextBox _txtNotes = UiKit.TextBox("Receiving remarks / condition", 345);
            private readonly DataGridView _grid;
            private readonly Button _btnReceive;

            public ReceivePoDeliveryDialog(DeliveryOrder delivery, List<Employee> employees)
                : base($"Delivery Receiving — {delivery.DeliveryNumber} ({delivery.PoNumber})", 960, 670)
            {
                _delivery = delivery;

                _lblHeaderInfo = UiKit.Label("Loading delivery & PO details…", 9.5f, Theme.Text);
                _lblHeaderInfo.UseMnemonic = false;
                _lblHeaderInfo.MaximumSize = new Size(880, 0);
                _lblHeaderInfo.AutoSize = true;
                _lblHeaderInfo.Margin = Padding.Empty;

                var infoBox = new Panel
                {
                    AutoSize = true,
                    AutoSizeMode = AutoSizeMode.GrowAndShrink,
                    Dock = DockStyle.Fill,
                    MinimumSize = new Size(890, 82),
                    BackColor = Theme.CardAlt,
                    Padding = new Padding(14, 12, 14, 12),
                    Margin = new Padding(0, 0, 0, 14)
                };
                _lblHeaderInfo.Location = new Point(14, 12);
                infoBox.Controls.Add(_lblHeaderInfo);

                string me = Session.Current?.FullName ?? "";
                if (!string.IsNullOrWhiteSpace(me)) _cboReceiver.Items.Add(me);
                foreach (var emp in employees)
                {
                    if (!string.IsNullOrWhiteSpace(emp.FullName) && !_cboReceiver.Items.Contains(emp.FullName))
                        _cboReceiver.Items.Add(emp.FullName);
                }
                if (_cboReceiver.Items.Count == 0) _cboReceiver.Items.Add("Warehouse Staff");
                if (!string.IsNullOrWhiteSpace(delivery.ReceivedBy))
                {
                    int rIdx = _cboReceiver.Items.IndexOf(delivery.ReceivedBy);
                    if (rIdx < 0)
                    {
                        _cboReceiver.Items.Add(delivery.ReceivedBy);
                        rIdx = _cboReceiver.Items.Count - 1;
                    }
                    _cboReceiver.SelectedIndex = rIdx;
                }
                else
                {
                    _cboReceiver.SelectedIndex = 0;
                }

                var topFields = new FlowLayoutPanel
                {
                    Dock = DockStyle.Fill,
                    AutoSize = true,
                    AutoSizeMode = AutoSizeMode.GrowAndShrink,
                    FlowDirection = FlowDirection.TopDown,
                    WrapContents = false,
                    Margin = new Padding(0, 0, 0, 12)
                };

                var row1 = new FlowLayoutPanel
                {
                    AutoSize = true,
                    AutoSizeMode = AutoSizeMode.GrowAndShrink,
                    Margin = new Padding(0, 0, 0, 6),
                    WrapContents = false
                };
                row1.Controls.Add(UiKit.Field("Received By (Who Receives It) *", _cboReceiver, 250));
                row1.Controls.Add(UiKit.Field("Delivery Note / DR #", _txtDrNo, 255));
                row1.Controls.Add(UiKit.Field("Receiving Notes", _txtNotes, 350));

                _chkDelayArrival.CheckedChanged += (_, _) =>
                {
                    _numDelayPct.Enabled = _chkDelayArrival.Checked;
                    if (_chkDelayArrival.Checked && _numDelayPct.Value == 0m) _numDelayPct.Value = 5m;
                    RefreshDelayLabel();
                };
                _numDelayPct.ValueChanged += (_, _) => RefreshDelayLabel();
                _numDelayPct.Enabled = false;

                _lblDelaySummary = UiKit.Label("", 9f, Theme.Gold, true);
                _lblDelaySummary.Padding = new Padding(4, 6, 0, 0);
                _lblDelaySummary.AutoSize = true;

                var row2 = new FlowLayoutPanel
                {
                    AutoSize = true,
                    AutoSizeMode = AutoSizeMode.GrowAndShrink,
                    Margin = Padding.Empty,
                    WrapContents = false,
                    Padding = new Padding(0, 4, 0, 2)
                };
                row2.Controls.Add(_chkDelayArrival);
                row2.Controls.Add(_numDelayPct);
                row2.Controls.Add(_lblDelaySummary);

                topFields.Controls.Add(row1);
                topFields.Controls.Add(row2);

                _grid = UiKit.Grid();
                _grid.ReadOnly = false;
                _grid.Margin = Padding.Empty;
                _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "PoItemId", Visible = false });
                _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Product", HeaderText = "Product", ReadOnly = true });
                _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "BaselineCost", HeaderText = "Baseline Cost", ReadOnly = true });
                _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "PoCost", HeaderText = "PO Cost", ReadOnly = true });
                _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "PriceDiff", HeaderText = "Price Change", ReadOnly = true });
                _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Remaining", HeaderText = "Remaining", ReadOnly = true });
                _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ReceiveNow", HeaderText = "Receive Now" });
                UiKit.ConfigureAuditGrid(_grid,
                    ("Product", 205f, 195, true),
                    ("BaselineCost", 105f, 95, false),
                    ("PoCost", 95f, 88, false),
                    ("PriceDiff", 105f, 92, true),
                    ("Remaining", 82f, 75, false),
                    ("ReceiveNow", 92f, 85, false));

                var layout = new TableLayoutPanel
                {
                    Dock = DockStyle.Fill,
                    ColumnCount = 1,
                    RowCount = 3,
                    BackColor = Theme.Navy,
                    Margin = Padding.Empty,
                    Padding = Padding.Empty
                };
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                layout.Controls.Add(infoBox, 0, 0);
                layout.Controls.Add(topFields, 0, 1);
                layout.Controls.Add(_grid, 0, 2);
                layout.SizeChanged += (_, _) =>
                {
                    _lblHeaderInfo.MaximumSize = new Size(Math.Max(500, layout.ClientSize.Width - 34), 0);
                };
                Body.Controls.Add(layout);

                _btnReceive = AddFooterButton("Confirm", ButtonKind.Primary, OnConfirmReceive, 130);
                AddFooterButton("Close", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);

                Load += async (_, _) => await LoadDetailAsync();
            }

            private async Task LoadDetailAsync()
            {
                try
                {
                    _detail = await _api.GetDeliveryDetailAsync(_delivery.DeliveryOrderId);
                    var d = _detail.Delivery;
                    var po = _detail.PurchaseOrderDetail?.Order;

                    DateTime schedLocal = d.ScheduledDate.ToLocalTime().Date;
                    bool lateNow = DateTime.Today > schedLocal && d.Status != DeliveryStatus.Delivered && d.Status != DeliveryStatus.Cancelled;
                    string arrivalTxt = d.DeliveredDate.HasValue
                        ? $"Arrived / Received: {d.DeliveredDate.Value.ToLocalTime():MMM dd, yyyy HH:mm} by {d.ReceivedBy ?? "—"}"
                        : (lateNow
                            ? $"Expected Arrival: {schedLocal:MMM dd, yyyy}  (DELAYED by {(DateTime.Today - schedLocal).Days} day(s))"
                            : $"Expected Arrival: {schedLocal:MMM dd, yyyy}  (On Schedule)");

                    string priceTxt = po == null || po.PriceVarianceAmount == 0m
                        ? "Price Variance: No Change"
                        : (po.PriceVarianceAmount > 0m
                            ? $"Price Variance: +{Theme.Money(po.PriceVarianceAmount)} Increase"
                            : $"Price Variance: -{Theme.Money(Math.Abs(po.PriceVarianceAmount))} Savings");

                    _lblHeaderInfo.Text =
                        $"Delivery: {d.DeliveryNumber}  |  PO: {d.PoNumber ?? "—"}  |  Supplier: {d.SupplierName ?? d.CustomerName}  |  Assigned: {d.AssignedPersonnel ?? "Unassigned"}\n" +
                        $"{arrivalTxt}\n" +
                        $"{priceTxt}  |  PO Total: {Theme.Money(po?.TotalAmount ?? d.ExpectedTotalAmount ?? 0m)}  |  Status: {d.Status}";

                    _grid.Rows.Clear();
                    if (po != null)
                    {
                        bool hasRemaining = po.Items.Any(i => i.OrderedQuantity > i.ReceivedQuantity);
                        foreach (var it in po.Items)
                        {
                            decimal rem = Math.Max(0m, it.OrderedQuantity - it.ReceivedQuantity);
                            decimal diff = it.UnitCost - it.BaselineUnitCost;
                            string diffStr = it.BaselineUnitCost <= 0m || diff == 0m
                                ? "No Change"
                                : (diff > 0m ? $"+{Theme.Money(diff)}" : $"-{Theme.Money(Math.Abs(diff))}");
                            _grid.Rows.Add(
                                it.PurchaseOrderItemId,
                                it.ProductName,
                                it.BaselineUnitCost > 0m ? Theme.Money(it.BaselineUnitCost) : "—",
                                Theme.Money(it.UnitCost),
                                diffStr,
                                rem.ToString("0.##"),
                                hasRemaining ? rem.ToString("0.##") : it.ReceivedQuantity.ToString("0.##"));
                        }

                        bool alreadyDisc = po.DelayDiscountPercent > 0m;
                        if (alreadyDisc)
                        {
                            _chkDelayArrival.Visible = false;
                            _numDelayPct.Visible = false;
                            _lblDelaySummary.ForeColor = Theme.Success;
                            _lblDelaySummary.Text = $"PO Delay Discount Already Applied: {po.DelayDiscountPercent:0.##}% (-{Theme.Money(po.DelayDiscountAmount)})";
                        }
                        else if (hasRemaining && lateNow)
                        {
                            _chkDelayArrival.Checked = true;
                        }

                        bool canReceive = hasRemaining && d.Status != DeliveryStatus.Delivered && d.Status != DeliveryStatus.Cancelled;
                        _btnReceive.Visible = canReceive;
                        _cboReceiver.Enabled = canReceive;
                        _txtDrNo.Enabled = canReceive;
                        _txtNotes.Enabled = canReceive;
                        _grid.Columns["ReceiveNow"]!.ReadOnly = !canReceive;
                        if (!canReceive && !alreadyDisc)
                        {
                            // Hide disabled CheckBox so WinForms doesn't render dark-on-dark disabled text
                            _chkDelayArrival.Visible = false;
                            _numDelayPct.Visible = false;
                        }
                    }
                    else
                    {
                        _btnReceive.Visible = false;
                    }
                    RefreshDelayLabel();
                }
                catch (Exception ex) { Dialogs.Error(this, "Unable to load delivery receiving details.", ex); }
            }

            private void RefreshDelayLabel()
            {
                var po = _detail?.PurchaseOrderDetail?.Order;
                if (po == null || po.DelayDiscountPercent > 0m) return;
                if (_chkDelayArrival.Checked)
                {
                    _lblDelaySummary.ForeColor = Theme.Warning;
                    _lblDelaySummary.Text = $"Late arrival discount ({_numDelayPct.Value:0.##}%) will be deducted upon receiving.";
                }
                else
                {
                    _lblDelaySummary.ForeColor = Theme.Muted;
                    _lblDelaySummary.Text = "No delay discount applied.";
                }
            }

            private async void OnConfirmReceive(object? sender, EventArgs e)
            {
                if (_detail?.PurchaseOrderDetail == null) return;
                string receiver = _cboReceiver.Text.Trim();
                if (string.IsNullOrWhiteSpace(receiver))
                {
                    Dialogs.Warn(this, "Please select who receives the delivery.");
                    return;
                }

                var lines = new List<ReceiveLineInput>();
                foreach (DataGridViewRow row in _grid.Rows)
                {
                    if (!decimal.TryParse(row.Cells["ReceiveNow"].Value?.ToString(), out decimal qty) || qty < 0)
                    {
                        Dialogs.Warn(this, "Received quantities must be valid non-negative numbers.");
                        return;
                    }
                    if (qty == 0) continue;

                    decimal rem = decimal.Parse(row.Cells["Remaining"].Value!.ToString()!);
                    if (qty > rem)
                    {
                        Dialogs.Warn(this, $"Cannot receive {qty:0.##} of '{row.Cells["Product"].Value}'. Remaining: {rem:0.##}.");
                        return;
                    }
                    lines.Add(new ReceiveLineInput
                    {
                        PurchaseOrderItemId = Convert.ToInt32(row.Cells["PoItemId"].Value),
                        QuantityReceived = qty
                    });
                }

                if (lines.Count == 0)
                {
                    Dialogs.Warn(this, "Enter a quantity greater than 0 for at least one item.");
                    return;
                }

                _btnReceive.Enabled = false;
                try
                {
                    var po = _detail.PurchaseOrderDetail.Order;
                    bool applyLateDisc = po.DelayDiscountPercent == 0m && _chkDelayArrival.Checked;
                    var res = await _api.ReceivePoDeliveryAsync(_delivery.DeliveryOrderId, new ReceiveGoodsDto
                    {
                        ClientReference = _clientRef,
                        ReceivedBy = receiver,
                        DeliveryNoteNumber = _txtDrNo.Text.Trim(),
                        Notes = _txtNotes.Text.Trim(),
                        MarkDelayedOnArrival = applyLateDisc ? true : null,
                        DelayDiscountPercent = applyLateDisc ? _numDelayPct.Value : null,
                        Items = lines
                    });
                    Dialogs.Info(this, res.Message);
                    DialogResult = DialogResult.OK;
                }
                catch (Exception ex) { Dialogs.Error(this, "Unable to receive delivery into inventory.", ex); }
                finally { _btnReceive.Enabled = true; }
            }
        }

        [System.ComponentModel.DesignerCategory("Code")]
        private sealed class ReceiveBranchTransferDialog : DialogBase
        {
            private readonly OperationsApiService _api = new();
            private readonly DeliveryOrder _delivery;
            private readonly ComboBox _cboReceiver = UiKit.Combo(400);
            private readonly TextBox _txtProof = UiKit.TextBox("Proof / receiving note", 400);
            private readonly Button _btnReceive;

            public ReceiveBranchTransferDialog(DeliveryOrder delivery, List<Employee> employees)
                : base($"Branch Transfer — {delivery.DeliveryNumber}", 515, 430)
            {
                _delivery = delivery;
                bool canReceive = delivery.Status is DeliveryStatus.Pending or DeliveryStatus.InTransit;

                var info = UiKit.Label(
                    $"Item: {delivery.TransferProductName ?? delivery.OrderDetails}  (Qty: {delivery.TransferQuantity?.ToString("0.##") ?? "—"})\r\n" +
                    $"From: {delivery.SupplierName ?? "Main Branch"}\r\n" +
                    $"To Branch: {delivery.CustomerName}\r\n" +
                    $"Driver: {delivery.AssignedPersonnel ?? "Unassigned"}   |   Status: {delivery.Status}",
                    9.5f, Theme.Text, false);
                info.UseMnemonic = false;
                info.MaximumSize = new Size(455, 0);
                info.AutoSize = true;
                info.Margin = new Padding(0, 0, 0, 14);

                _cboReceiver.Items.Add(Session.Current.FullName);
                foreach (var emp in employees)
                {
                    if (!string.Equals(emp.FullName, Session.Current.FullName, StringComparison.OrdinalIgnoreCase))
                        _cboReceiver.Items.Add(emp.FullName);
                }
                _cboReceiver.SelectedIndex = 0;
                _cboReceiver.Enabled = canReceive;

                _txtProof.Text = delivery.ProofOfDelivery ?? "";
                _txtProof.Enabled = canReceive;

                var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
                stack.Controls.Add(info);
                stack.Controls.Add(UiKit.Field("Received By *", _cboReceiver, 400));
                stack.Controls.Add(UiKit.Field("Proof / Receiving Notes", _txtProof, 400));
                Body.Controls.Add(stack);

                _btnReceive = AddFooterButton("Confirm Branch Receipt", ButtonKind.Primary, OnConfirm, 195);
                _btnReceive.Visible = canReceive;
                AddFooterButton("Close", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);
            }

            private async void OnConfirm(object? sender, EventArgs e)
            {
                string receiver = (_cboReceiver.Text ?? "").Trim();
                if (string.IsNullOrWhiteSpace(receiver))
                {
                    Dialogs.Warn(this, "Please select who receives the branch transfer.");
                    return;
                }

                _btnReceive.Enabled = false;
                try
                {
                    var res = await _api.ReceiveBranchTransferAsync(_delivery.DeliveryOrderId, new ReceiveBranchTransferDto
                    {
                        ReceivedBy = receiver,
                        ProofOfDelivery = _txtProof.Text.Trim(),
                        Notes = _txtProof.Text.Trim()
                    });
                    Dialogs.Info(this, $"Received {res.TransferProductName} x{res.TransferQuantity:0.##} into {res.CustomerName}.");
                    DialogResult = DialogResult.OK;
                }
                catch (Exception ex) { Dialogs.Error(this, "Unable to receive branch transfer.", ex); }
                finally { _btnReceive.Enabled = true; }
            }
        }
    }
}
