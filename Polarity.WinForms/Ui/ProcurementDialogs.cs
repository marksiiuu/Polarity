using System.Drawing;
using System.Windows.Forms;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.WinForms.Services;

namespace Polarity.WinForms.Ui
{
    public class CreatePoDialog : DialogBase
    {
        private readonly ProcurementApiService _procApi = new();
        private readonly SalesApiService _salesApi = new();
        private readonly InventoryApiService _invApi = new();

        private readonly ComboBox _cboSupplier = UiKit.Combo(280);
        private readonly DateTimePicker _dtExpected = UiKit.DatePicker(150);
        private readonly TextBox _txtNotes = UiKit.TextBox("Optional notes / terms", 280);

        private readonly ComboBox _cboProduct = UiKit.Combo(240);
        private readonly NumericUpDown _numQty = UiKit.Number(1, 100000m, 2, 95);
        private readonly NumericUpDown _numCost = UiKit.Number(0, 100000000m, 2, 110);
        private readonly DataGridView _grid;
        private readonly Label _lblTotal;
        private readonly Button _btnSave;

        private readonly int? _fromPrId;
        private readonly List<PurchaseLineInput> _lines = new();
        private List<Product> _products = new();

        private record SupOpt(int Id, string Name) { public override string ToString() => Name; }
        private record ProdOpt(Product Product) { public override string ToString() => $"{Product.ProductCode} — {Product.ProductName}"; }

        public CreatePoDialog(PurchaseRequest? fromPr = null)
            : base(fromPr == null ? "Create Purchase Order" : $"Convert {fromPr.RequestNumber} to PO", 780, 580)
        {
            _fromPrId = fromPr?.PurchaseRequestId;
            _dtExpected.Value = DateTime.Today.AddDays(7);

            var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 70, WrapContents = false };
            top.Controls.Add(UiKit.Field("Supplier *", _cboSupplier, 280));
            top.Controls.Add(UiKit.Field("Expected Delivery", _dtExpected, 150));
            top.Controls.Add(UiKit.Field("Notes", _txtNotes, 250));

            var addBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 68, WrapContents = false };
            _numQty.Value = 1;
            _cboProduct.SelectedIndexChanged += (_, _) =>
            {
                if (_cboProduct.SelectedItem is ProdOpt po)
                    _numCost.Value = Math.Max(0, po.Product.CostPrice > 0 ? po.Product.CostPrice : po.Product.UnitPrice);
            };
            var btnAddLine = UiKit.Button("+ Add Item", ButtonKind.Secondary, 115, OnAddLine);
            btnAddLine.Margin = new Padding(6, 22, 0, 0);

            addBar.Controls.Add(UiKit.Field("Product", _cboProduct, 240));
            addBar.Controls.Add(UiKit.Field("Quantity", _numQty, 95));
            addBar.Controls.Add(UiKit.Field("Unit Cost (₱)", _numCost, 115));
            addBar.Controls.Add(btnAddLine);

            _grid = UiKit.Grid();
            _grid.Columns.Add("Code", "SKU");
            _grid.Columns.Add("Name", "Product");
            _grid.Columns.Add("Qty", "Qty");
            _grid.Columns.Add("Cost", "Unit Cost");
            _grid.Columns.Add("Total", "Line Total");
            _grid.Columns.Add(UiKit.GridButton("Remove", "✕", 44));
            _grid.CellContentClick += (_, e) =>
            {
                if (e.RowIndex >= 0 && _grid.Columns[e.ColumnIndex].Name == "Remove")
                {
                    _lines.RemoveAt(e.RowIndex);
                    RefreshGrid();
                }
            };

            _lblTotal = UiKit.Label("Total: ₱0.00", 12, Theme.Gold, true);
            _lblTotal.Dock = DockStyle.Bottom;
            _lblTotal.Height = 30;

            Body.Controls.Add(_grid);
            Body.Controls.Add(_lblTotal);
            Body.Controls.Add(addBar);
            Body.Controls.Add(top);

            _btnSave = AddFooterButton("Create Purchase Order", ButtonKind.Primary, OnSave, 180);
            AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);

            if (fromPr != null)
            {
                foreach (var it in fromPr.Items)
                    _lines.Add(new PurchaseLineInput { ProductId = it.ProductId, Quantity = it.Quantity, UnitCost = it.EstimatedUnitCost });
            }

            Load += async (_, _) => await LoadLookupsAsync();
        }

        private async Task LoadLookupsAsync()
        {
            try
            {
                var sTask = _salesApi.GetSuppliersAsync();
                var pTask = _invApi.GetProductsAsync();
                await Task.WhenAll(sTask, pTask);

                _cboSupplier.Items.Clear();
                foreach (var s in sTask.Result.Where(x => x.IsActive))
                    _cboSupplier.Items.Add(new SupOpt(s.SupplierId, $"{s.SupplierName} ({s.SupplierCode})"));
                if (_cboSupplier.Items.Count > 0) _cboSupplier.SelectedIndex = 0;

                _products = pTask.Result.Where(x => x.IsActive).OrderBy(x => x.ProductName).ToList();
                _cboProduct.Items.Clear();
                foreach (var p in _products)
                    _cboProduct.Items.Add(new ProdOpt(p));
                if (_cboProduct.Items.Count > 0) _cboProduct.SelectedIndex = 0;

                RefreshGrid();
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Unable to load suppliers or products.", ex);
            }
        }

        private void OnAddLine(object? sender, EventArgs e)
        {
            if (_cboProduct.SelectedItem is not ProdOpt opt) return;
            var existing = _lines.FirstOrDefault(l => l.ProductId == opt.Product.ProductId);
            if (existing != null)
            {
                existing.Quantity += _numQty.Value;
                existing.UnitCost = _numCost.Value;
            }
            else
            {
                _lines.Add(new PurchaseLineInput
                {
                    ProductId = opt.Product.ProductId,
                    Quantity = _numQty.Value,
                    UnitCost = _numCost.Value
                });
            }
            RefreshGrid();
        }

        private void RefreshGrid()
        {
            _grid.Rows.Clear();
            decimal total = 0;
            foreach (var l in _lines)
            {
                var p = _products.FirstOrDefault(x => x.ProductId == l.ProductId);
                decimal lineTotal = Math.Round(l.Quantity * l.UnitCost, 2);
                total += lineTotal;
                _grid.Rows.Add(
                    p?.ProductCode ?? $"#{l.ProductId}",
                    p?.ProductName ?? $"Product #{l.ProductId}",
                    l.Quantity.ToString("0.##"),
                    Theme.Money(l.UnitCost),
                    Theme.Money(lineTotal),
                    "✕");
            }
            _lblTotal.Text = $"Total PO Amount: {Theme.Money(total)}";
        }

        private async void OnSave(object? sender, EventArgs e)
        {
            if (_cboSupplier.SelectedItem is not SupOpt sup)
            {
                Dialogs.Warn(this, "Please select a supplier (add one in Supplier Management first if none exist).");
                return;
            }
            if (_lines.Count == 0)
            {
                Dialogs.Warn(this, "Add at least one item to the purchase order.");
                return;
            }

            _btnSave.Enabled = false;
            try
            {
                await _procApi.CreateOrderAsync(new CreatePurchaseOrderDto
                {
                    SupplierId = sup.Id,
                    PurchaseRequestId = _fromPrId,
                    ExpectedDeliveryDate = _dtExpected.Value.Date,
                    Notes = _txtNotes.Text.Trim(),
                    Items = _lines
                });
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to create purchase order.", ex); }
            finally { _btnSave.Enabled = true; }
        }
    }

    public class CreatePrDialog : DialogBase
    {
        private readonly ProcurementApiService _procApi = new();
        private readonly InventoryApiService _invApi = new();

        private readonly DateTimePicker _dtNeeded = UiKit.DatePicker(150);
        private readonly TextBox _txtNotes = UiKit.TextBox("Reason / notes for request", 420);
        private readonly ComboBox _cboProduct = UiKit.Combo(240);
        private readonly NumericUpDown _numQty = UiKit.Number(1, 100000m, 2, 95);
        private readonly NumericUpDown _numCost = UiKit.Number(0, 100000000m, 2, 110);
        private readonly DataGridView _grid;
        private readonly Button _btnSave;

        private readonly List<PurchaseLineInput> _lines = new();
        private List<Product> _products = new();

        private record ProdOpt(Product Product) { public override string ToString() => $"{Product.ProductCode} — {Product.ProductName}"; }

        public CreatePrDialog() : base("New Purchase Request", 720, 520)
        {
            _dtNeeded.Value = DateTime.Today.AddDays(7);

            var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 68, WrapContents = false };
            top.Controls.Add(UiKit.Field("Needed By", _dtNeeded, 150));
            top.Controls.Add(UiKit.Field("Notes", _txtNotes, 450));

            var addBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 68, WrapContents = false };
            _numQty.Value = 1;
            _cboProduct.SelectedIndexChanged += (_, _) =>
            {
                if (_cboProduct.SelectedItem is ProdOpt po)
                    _numCost.Value = Math.Max(0, po.Product.CostPrice > 0 ? po.Product.CostPrice : po.Product.UnitPrice);
            };
            var btnAdd = UiKit.Button("+ Add", ButtonKind.Secondary, 95, OnAdd);
            btnAdd.Margin = new Padding(6, 22, 0, 0);

            addBar.Controls.Add(UiKit.Field("Product", _cboProduct, 240));
            addBar.Controls.Add(UiKit.Field("Qty", _numQty, 95));
            addBar.Controls.Add(UiKit.Field("Est. Cost (₱)", _numCost, 115));
            addBar.Controls.Add(btnAdd);

            _grid = UiKit.Grid();
            _grid.Columns.Add("Code", "SKU");
            _grid.Columns.Add("Name", "Product");
            _grid.Columns.Add("Qty", "Qty");
            _grid.Columns.Add("Cost", "Est. Cost");
            _grid.Columns.Add(UiKit.GridButton("Remove", "✕", 44));
            _grid.CellContentClick += (_, e) =>
            {
                if (e.RowIndex >= 0 && _grid.Columns[e.ColumnIndex].Name == "Remove")
                {
                    _lines.RemoveAt(e.RowIndex);
                    RefreshGrid();
                }
            };

            Body.Controls.Add(_grid);
            Body.Controls.Add(addBar);
            Body.Controls.Add(top);

            _btnSave = AddFooterButton("Submit Request", ButtonKind.Primary, OnSave, 150);
            AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);

            Load += async (_, _) =>
            {
                try
                {
                    _products = (await _invApi.GetProductsAsync()).Where(p => p.IsActive).OrderBy(p => p.ProductName).ToList();
                    foreach (var p in _products) _cboProduct.Items.Add(new ProdOpt(p));
                    if (_cboProduct.Items.Count > 0) _cboProduct.SelectedIndex = 0;
                }
                catch (Exception ex) { Dialogs.Error(this, "Unable to load products.", ex); }
            };
        }

        private void OnAdd(object? sender, EventArgs e)
        {
            if (_cboProduct.SelectedItem is not ProdOpt opt) return;
            _lines.Add(new PurchaseLineInput { ProductId = opt.Product.ProductId, Quantity = _numQty.Value, UnitCost = _numCost.Value });
            RefreshGrid();
        }

        private void RefreshGrid()
        {
            _grid.Rows.Clear();
            foreach (var l in _lines)
            {
                var p = _products.First(x => x.ProductId == l.ProductId);
                _grid.Rows.Add(p.ProductCode, p.ProductName, l.Quantity.ToString("0.##"), Theme.Money(l.UnitCost), "✕");
            }
        }

        private async void OnSave(object? sender, EventArgs e)
        {
            if (_lines.Count == 0) { Dialogs.Warn(this, "Add at least one item."); return; }
            _btnSave.Enabled = false;
            try
            {
                await _procApi.CreateRequestAsync(new CreatePurchaseRequestDto
                {
                    NeededByDate = _dtNeeded.Value.Date,
                    Notes = _txtNotes.Text.Trim(),
                    Items = _lines
                });
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to submit purchase request.", ex); }
            finally { _btnSave.Enabled = true; }
        }
    }

    public class PoDetailDialog : DialogBase
    {
        private readonly ProcurementApiService _api = new();
        private readonly int _poId;
        private PurchaseOrderDetailDto? _detail;

        private readonly Label _lblMeta;
        private readonly DataGridView _dgvItems;
        private readonly Button _btnApprove;
        private readonly Button _btnReceive;
        private readonly Button _btnCancelPo;

        public bool Changed { get; private set; }

        public PoDetailDialog(int poId) : base("Purchase Order Details", 780, 560)
        {
            _poId = poId;
            _lblMeta = UiKit.Label("Loading…", 9.5f, Theme.Muted);
            _lblMeta.Dock = DockStyle.Top;
            _lblMeta.Height = 68;

            _dgvItems = UiKit.Grid();
            _dgvItems.Columns.Add("Code", "SKU");
            _dgvItems.Columns.Add("Name", "Product");
            _dgvItems.Columns.Add("Ordered", "Ordered");
            _dgvItems.Columns.Add("Received", "Received");
            _dgvItems.Columns.Add("Remaining", "Remaining");
            _dgvItems.Columns.Add("Cost", "Unit Cost");
            _dgvItems.Columns.Add("Total", "Line Total");

            Body.Controls.Add(_dgvItems);
            Body.Controls.Add(_lblMeta);

            _btnApprove = AddFooterButton("Approve PO", ButtonKind.Primary, OnApprove, 130);
            _btnReceive = AddFooterButton("Receive Goods", ButtonKind.Primary, OnReceive, 145);
            _btnCancelPo = AddFooterButton("Cancel PO", ButtonKind.Danger, OnCancelPo, 115);
            AddFooterButton("Close", ButtonKind.Secondary, (_, _) => Close());

            _btnApprove.Visible = _btnReceive.Visible = _btnCancelPo.Visible = false;
            Load += async (_, _) => await ReloadAsync();
        }

        private async Task ReloadAsync()
        {
            try
            {
                _detail = await _api.GetOrderAsync(_poId);
                var po = _detail.Order;
                Text = $"PO {po.PoNumber} — {po.Status}";

                _lblMeta.Text =
                    $"PO #: {po.PoNumber}   |   Supplier: {po.SupplierName}   |   Status: {po.Status}\n" +
                    $"Order Date: {po.OrderDate.ToLocalTime():yyyy-MM-dd}   |   Expected: {po.ExpectedDeliveryDate?.ToLocalTime().ToString("yyyy-MM-dd") ?? "—"}   |   Total: {Theme.Money(po.TotalAmount)}\n" +
                    $"Created By: {po.CreatedBy}   |   Approved By: {po.ApprovedBy ?? "—"}   |   Receipts Logged: {_detail.Receipts.Count}";

                _dgvItems.Rows.Clear();
                foreach (var it in po.Items)
                {
                    _dgvItems.Rows.Add(
                        it.ProductCode, it.ProductName,
                        it.OrderedQuantity.ToString("0.##"),
                        it.ReceivedQuantity.ToString("0.##"),
                        (it.OrderedQuantity - it.ReceivedQuantity).ToString("0.##"),
                        Theme.Money(it.UnitCost), Theme.Money(it.LineTotal));
                }

                _btnApprove.Visible = po.Status == PurchaseOrderStatus.PendingApproval;
                _btnReceive.Visible = po.Status == PurchaseOrderStatus.Approved || po.Status == PurchaseOrderStatus.PartiallyReceived;
                _btnCancelPo.Visible = po.Status == PurchaseOrderStatus.PendingApproval || po.Status == PurchaseOrderStatus.Approved;
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to load PO details.", ex); }
        }

        private async void OnApprove(object? sender, EventArgs e)
        {
            try
            {
                await _api.ApproveOrderAsync(_poId);
                Changed = true;
                Dialogs.Info(this, "Purchase order approved.");
                await ReloadAsync();
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to approve PO.", ex); }
        }

        private async void OnReceive(object? sender, EventArgs e)
        {
            if (_detail == null) return;
            using var dlg = new ReceiveGoodsDialog(_detail.Order);
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                Changed = true;
                await ReloadAsync();
            }
        }

        private async void OnCancelPo(object? sender, EventArgs e)
        {
            var reason = Dialogs.Prompt(this, "Cancel Purchase Order", "Reason for cancelling:");
            if (reason == null) return;
            try
            {
                await _api.CancelOrderAsync(_poId, reason);
                Changed = true;
                await ReloadAsync();
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to cancel PO.", ex); }
        }
    }

    public class ReceiveGoodsDialog : DialogBase
    {
        private readonly ProcurementApiService _api = new();
        private readonly PurchaseOrder _po;
        private readonly string _clientRef = Guid.NewGuid().ToString("N");
        private readonly DataGridView _grid;
        private readonly TextBox _txtDeliveryNote = UiKit.TextBox("Supplier delivery note / DR #", 280);
        private readonly TextBox _txtNotes = UiKit.TextBox("Receiving remarks", 320);
        private readonly Button _btnSubmit;

        public ReceiveGoodsDialog(PurchaseOrder po) : base($"Receive Goods — {po.PoNumber}", 720, 500)
        {
            _po = po;

            var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 68, WrapContents = false };
            top.Controls.Add(UiKit.Field("Delivery Note / DR #", _txtDeliveryNote, 280));
            top.Controls.Add(UiKit.Field("Notes", _txtNotes, 320));

            _grid = UiKit.Grid();
            _grid.ReadOnly = false;
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "PoItemId", Visible = false });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Product", HeaderText = "Product", ReadOnly = true, FillWeight = 150 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Remaining", HeaderText = "Remaining", ReadOnly = true, FillWeight = 70 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ReceiveNow", HeaderText = "Receive Now", FillWeight = 80 });

            foreach (var it in po.Items.Where(i => i.OrderedQuantity > i.ReceivedQuantity))
            {
                decimal rem = it.OrderedQuantity - it.ReceivedQuantity;
                _grid.Rows.Add(it.PurchaseOrderItemId, it.ProductName, rem.ToString("0.##"), rem.ToString("0.##"));
            }

            Body.Controls.Add(_grid);
            Body.Controls.Add(top);

            _btnSubmit = AddFooterButton("Confirm Receipt & Update Stock", ButtonKind.Primary, OnSubmit, 220);
            AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);
        }

        private async void OnSubmit(object? sender, EventArgs e)
        {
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

            _btnSubmit.Enabled = false;
            try
            {
                var gr = await _api.ReceiveGoodsAsync(_po.PurchaseOrderId, new ReceiveGoodsDto
                {
                    ClientReference = _clientRef,
                    DeliveryNoteNumber = _txtDeliveryNote.Text.Trim(),
                    Notes = _txtNotes.Text.Trim(),
                    Items = lines
                });
                Dialogs.Info(this, $"Goods Receipt {gr.ReceiptNumber} recorded and inventory updated!");
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to receive goods.", ex); }
            finally { _btnSubmit.Enabled = true; }
        }
    }
}

