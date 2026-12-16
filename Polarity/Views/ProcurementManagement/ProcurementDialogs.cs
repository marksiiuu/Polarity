using System.Drawing;
using System.Windows.Forms;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    [System.ComponentModel.DesignerCategory("Code")]
    public class CreatePoDialog : DialogBase
    {
        private readonly ProcurementApiService _procApi = new();
        private readonly SalesApiService _salesApi = new();
        private readonly InventoryApiService _invApi = new();
        private readonly OperationsApiService _opsApi = new();

        private readonly ComboBox _cboSupplier = UiKit.Combo(190);
        private readonly ComboBox _cboBranch = UiKit.Combo(185);
        private readonly ComboBox _cboPaymentMethod = UiKit.Combo(120);
        private readonly ComboBox _cboTaxClass = UiKit.Combo(105);
        private readonly CheckBox _chkVatIncl = new() { Text = "VAT Incl.", Checked = false, AutoSize = true, ForeColor = Theme.Gold, Margin = new Padding(0, 28, 10, 0) };
        private readonly DateTimePicker _dtExpected = UiKit.DatePicker(120);
        private readonly TextBox _txtNotes = UiKit.TextBox("Optional notes / terms", 210);

        private readonly ComboBox _cboProduct = UiKit.Combo(215);
        private readonly NumericUpDown _numQty = UiKit.Number(1, 100000m, 2, 85);
        private readonly NumericUpDown _numCost = UiKit.Number(0, 100000000m, 2, 105);
        private readonly NumericUpDown _numExtraCost = UiKit.Number(0, 100000000m, 2, 105);
        private readonly DataGridView _grid;
        private readonly Label _lblSupplierCredit;
        private readonly Label _lblTotal;
        private readonly Button _btnSave;

        private readonly int? _fromPrId;
        private readonly int? _initialBranchId;
        private readonly List<PurchaseLineInput> _lines = new();
        private List<Product> _products = new();
        private decimal _vatRate = 12m;
        private decimal _currentGrandTotal;
        private bool _companyVatRegistered = true;

        private record SupOpt(Supplier Supplier) { public override string ToString() => $"{Supplier.SupplierName} ({(Supplier.IsVatRegistered ? "VAT" : "Non-VAT")})"; }
        private record BrOpt(int? Id, string Label) { public override string ToString() => Label; }
        private record ProdOpt(Product Product) { public override string ToString() => $"{Product.ProductCode} — {Product.ProductName}"; }

        public CreatePoDialog(PurchaseRequest? fromPr = null)
            : base(fromPr == null ? "Create Purchase Order" : $"Convert {fromPr.RequestNumber} to PO", 960, 660)
        {
            _fromPrId = fromPr?.PurchaseRequestId;
            _initialBranchId = fromPr?.BranchId ?? Session.ActiveBranchId;
            _dtExpected.Value = DateTime.Today.AddDays(7);

            _cboPaymentMethod.Items.AddRange(PaymentMethods.All);
            _cboPaymentMethod.SelectedIndex = 0;
            _cboTaxClass.Items.AddRange(TaxClassifications.All);
            _cboTaxClass.SelectedIndex = 0;
            _cboSupplier.SelectedIndexChanged += (_, _) => RefreshGrid();
            _cboPaymentMethod.SelectedIndexChanged += (_, _) => RefreshGrid();
            _cboTaxClass.SelectedIndexChanged += (_, _) => RefreshGrid();
            _chkVatIncl.CheckedChanged += (_, _) => RefreshGrid();

            var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 70, WrapContents = false };
            top.Controls.Add(UiKit.Field("Supplier *", _cboSupplier, 190));
            if (Session.IsModuleEnabled(ErpModules.Branches))
                top.Controls.Add(UiKit.Field("Deliver to Branch", _cboBranch, 185));
            top.Controls.Add(UiKit.Field("Payment *", _cboPaymentMethod, 120));
            top.Controls.Add(UiKit.Field("Tax Class", _cboTaxClass, 105));
            top.Controls.Add(_chkVatIncl);
            top.Controls.Add(UiKit.Field("Expected", _dtExpected, 120));

            _lblSupplierCredit = UiKit.Label("Select a supplier to view credit line terms and available limit.", 9.5f, Theme.Muted, true);
            _lblSupplierCredit.UseMnemonic = false;
            _lblSupplierCredit.AutoEllipsis = true;
            _lblSupplierCredit.Dock = DockStyle.Top;
            _lblSupplierCredit.Height = 24;

            Panel? notesStrip = null;
            if (Session.IsModuleEnabled(ErpModules.Branches))
            {
                notesStrip = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 64, WrapContents = false };
                _txtNotes.Width = 855;
                notesStrip.Controls.Add(UiKit.Field("PO Notes / Terms", _txtNotes, 860));
            }
            else
            {
                top.Controls.Add(UiKit.Field("Notes", _txtNotes, 210));
            }

            var addBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 68, WrapContents = false };
            _numQty.Value = 1;
            _cboProduct.SelectedIndexChanged += (_, _) =>
            {
                if (_cboProduct.SelectedItem is ProdOpt po)
                {
                    decimal cost = Math.Max(0m, po.Product.CostPrice > 0 ? po.Product.CostPrice : po.Product.UnitPrice);
                    _numCost.Value = Math.Clamp(cost, _numCost.Minimum, _numCost.Maximum);
                }
            };
            var btnAddLine = UiKit.Button("+ Add Item", ButtonKind.Secondary, 115, OnAddLine);
            btnAddLine.Margin = new Padding(6, 22, 0, 0);

            addBar.Controls.Add(UiKit.Field("Product", _cboProduct, 215));
            addBar.Controls.Add(UiKit.Field("Qty", _numQty, 85));
            addBar.Controls.Add(UiKit.Field("Unit Cost (₱)", _numCost, 105));
            addBar.Controls.Add(UiKit.Field("Addtl Cost (₱)", _numExtraCost, 105));
            addBar.Controls.Add(btnAddLine);

            _grid = UiKit.Grid();
            _grid.Columns.Add("Code", "SKU");
            _grid.Columns.Add("Name", "Product");
            _grid.Columns.Add("Qty", "Qty");
            _grid.Columns.Add("Cost", "Unit Cost");
            _grid.Columns.Add("Extra", "Addtl Cost");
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
            if (notesStrip != null) Body.Controls.Add(notesStrip);
            Body.Controls.Add(_lblSupplierCredit);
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
                var tTask = _salesApi.GetPosTaxConfigAsync();
                Task<List<Branch>>? bTask = Session.IsModuleEnabled(ErpModules.Branches) ? _opsApi.GetBranchesAsync() : null;
                await Task.WhenAll(sTask, pTask);
                if (bTask != null)
                {
                    try
                    {
                        var branches = (await bTask).Where(b => b.IsActive).OrderByDescending(b => b.IsHeadOffice).ThenBy(b => b.BranchId).ToList();
                        _cboBranch.Items.Clear();
                        int selIdx = 0;
                        foreach (var b in branches)
                        {
                            string lbl = b.IsHeadOffice ? $"{b.BranchCode} — {b.BranchName} (Main Branch)" : $"{b.BranchCode} — {b.BranchName}";
                            int idx = _cboBranch.Items.Add(new BrOpt(b.BranchId, lbl));
                            if (_initialBranchId.HasValue && _initialBranchId.Value == b.BranchId) selIdx = idx;
                        }
                        if (_cboBranch.Items.Count > 0) _cboBranch.SelectedIndex = selIdx;
                    }
                    catch { }
                }
                try
                {
                    var cfg = await tTask;
                    _companyVatRegistered = cfg.VatRegistrationStatus == VatRegistrationStatuses.VatRegistered;
                    _vatRate = cfg.VatRatePercent;
                    _chkVatIncl.Checked = _companyVatRegistered && cfg.DefaultIsTaxInclusive;
                    _chkVatIncl.Enabled = _companyVatRegistered;
                    if (!string.IsNullOrWhiteSpace(cfg.DefaultTaxClassification) &&
                        TaxClassifications.All.Contains(cfg.DefaultTaxClassification))
                    {
                        _cboTaxClass.SelectedItem = cfg.DefaultTaxClassification;
                    }
                }
                catch { }

                _cboSupplier.Items.Clear();
                foreach (var s in sTask.Result.Where(x => x.IsActive))
                    _cboSupplier.Items.Add(new SupOpt(s));
                if (_cboSupplier.Items.Count > 0) _cboSupplier.SelectedIndex = 0;

                _products = pTask.Result.Where(x => x.IsActive).OrderBy(x => x.ProductName).ToList();
                _cboProduct.Items.Clear();
                foreach (var p in _products)
                    _cboProduct.Items.Add(new ProdOpt(p));
                if (_cboProduct.Items.Count > 0) _cboProduct.SelectedIndex = 0;

                RefreshGrid();
                if (_cboSupplier.Items.Count == 0)
                    _lblTotal.Text = "No active suppliers found — add a supplier in Supplier Management first.";
                else if (_products.Count == 0)
                    _lblTotal.Text = "No active products found — add a product in Inventory Management first.";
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
                existing.AdditionalAcquisitionCost += _numExtraCost.Value;
            }
            else
            {
                _lines.Add(new PurchaseLineInput
                {
                    ProductId = opt.Product.ProductId,
                    Quantity = _numQty.Value,
                    UnitCost = _numCost.Value,
                    AdditionalAcquisitionCost = _numExtraCost.Value
                });
            }
            _numExtraCost.Value = 0m;
            RefreshGrid();
        }

        private void RefreshGrid()
        {
            _grid.Rows.Clear();
            decimal total = 0;
            decimal baselineTotal = 0;
            foreach (var l in _lines)
            {
                var p = _products.FirstOrDefault(x => x.ProductId == l.ProductId);
                decimal lineTotal = Math.Round(l.Quantity * l.UnitCost + l.AdditionalAcquisitionCost, 2);
                decimal baseCost = p == null ? l.UnitCost : (p.AverageCost > 0 ? p.AverageCost : (p.CostPrice > 0 ? p.CostPrice : p.UnitPrice));
                total += lineTotal;
                baselineTotal += Math.Round(l.Quantity * baseCost, 2);
                _grid.Rows.Add(
                    p?.ProductCode ?? $"#{l.ProductId}",
                    p?.ProductName ?? $"Product #{l.ProductId}",
                    l.Quantity.ToString("0.##"),
                    Theme.Money(l.UnitCost),
                    Theme.Money(l.AdditionalAcquisitionCost),
                    Theme.Money(lineTotal),
                    "✕");
            }
            decimal rawTotal = total;
            decimal priceVar = rawTotal - baselineTotal;
            string varTag = priceVar == 0m
                ? ""
                : (priceVar > 0m ? $"   |   Price Change: +{Theme.Money(priceVar)}" : $"   |   Price Change: -{Theme.Money(Math.Abs(priceVar))}");
            bool supVat = (_cboSupplier.SelectedItem as SupOpt)?.Supplier.IsVatRegistered ?? false;
            string cls = _cboTaxClass.SelectedItem?.ToString() ?? TaxClassifications.Vatable;
            decimal rate = _companyVatRegistered && supVat && cls == TaxClassifications.Vatable ? _vatRate : 0m;
            decimal inputVat = 0m;
            decimal grandTotal = rawTotal;
            if (rate > 0m)
            {
                if (_chkVatIncl.Checked)
                {
                    inputVat = rawTotal - Math.Round(rawTotal / (1m + rate / 100m), 2, MidpointRounding.AwayFromZero);
                    grandTotal = rawTotal;
                }
                else
                {
                    inputVat = Math.Round(rawTotal * rate / 100m, 2, MidpointRounding.AwayFromZero);
                    grandTotal = rawTotal + inputVat;
                }
            }
            _currentGrandTotal = grandTotal;
            _lblTotal.Text = rate > 0
                ? $"Net Cost: {Theme.Money(grandTotal - inputVat)}   |   Input VAT ({rate:0.##}%): {Theme.Money(inputVat)}   |   Total PO: {Theme.Money(grandTotal)}{varTag}"
                : $"Total PO Amount: {Theme.Money(grandTotal)}   ({(supVat ? cls : "Non-VAT Supplier")}){varTag}";
            UpdateSupplierCreditBanner();
        }

        private void UpdateSupplierCreditBanner()
        {
            if (_cboSupplier.SelectedItem is not SupOpt opt)
            {
                _lblSupplierCredit.ForeColor = Theme.Muted;
                _lblSupplierCredit.Text = "Select a supplier to view credit line terms and available limit.";
                return;
            }
            var s = opt.Supplier;
            bool isCredit = string.Equals(_cboPaymentMethod.SelectedItem?.ToString(), PaymentMethods.Credit, StringComparison.OrdinalIgnoreCase);
            string terms = $"Net {(s.PaymentTermsDays > 0 ? s.PaymentTermsDays : 30)}d";
            string overdueTag = s.OverdueApCount > 0 ? $"  |  {s.OverdueApCount} Overdue AP ({Theme.Money(s.OverdueApBalance)})" : string.Empty;

            if (s.CreditHold)
            {
                _lblSupplierCredit.ForeColor = isCredit ? Theme.Danger : Theme.Warning;
                _lblSupplierCredit.Text = $"CREDIT HOLD (Credit POs blocked)  |  Open AP: {Theme.Money(s.OpenApBalance)}  |  Limit: {(s.CreditLimit > 0m ? Theme.Money(s.CreditLimit) : "No Limit")}  |  Terms: {terms}{overdueTag}";
                return;
            }

            if (s.CreditLimit > 0m)
            {
                if (isCredit && _currentGrandTotal > s.AvailableCredit)
                {
                    _lblSupplierCredit.ForeColor = Theme.Danger;
                    _lblSupplierCredit.Text = $"CREDIT EXCEEDED — Available: {Theme.Money(s.AvailableCredit)}  |  Open AP: {Theme.Money(s.OpenApBalance)}  |  Limit: {Theme.Money(s.CreditLimit)}  |  Terms: {terms}{overdueTag}";
                }
                else
                {
                    _lblSupplierCredit.ForeColor = isCredit ? Theme.Gold : Theme.Muted;
                    _lblSupplierCredit.Text = $"Credit Line: Limit {Theme.Money(s.CreditLimit)}  |  Open AP: {Theme.Money(s.OpenApBalance)}  |  Available: {Theme.Money(s.AvailableCredit)}  |  Terms: {terms}{overdueTag}" +
                        (isCredit ? "  |  Auto-creates Account Payable on Goods Receipt" : string.Empty);
                }
                return;
            }

            _lblSupplierCredit.ForeColor = isCredit ? Theme.Gold : Theme.Muted;
            _lblSupplierCredit.Text = $"Credit Line: No Limit  |  Open AP: {Theme.Money(s.OpenApBalance)}  |  Terms: {terms}{overdueTag}" +
                (isCredit ? "  |  Auto-creates Account Payable on Goods Receipt" : string.Empty);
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
                if (_cboProduct.SelectedItem is ProdOpt opt && _numQty.Value > 0m &&
                    Dialogs.Confirm(this,
                        $"No items were added to the order table yet.\n\nAdd '{opt.Product.ProductName}' (Qty: {_numQty.Value:0.##} @ {Theme.Money(_numCost.Value)}) and create this Purchase Order?",
                        "Include Selected Product"))
                {
                    OnAddLine(null, EventArgs.Empty);
                }
                else
                {
                    Dialogs.Warn(this, "Click '+ Add Item' to add at least one item to the purchase order.");
                    return;
                }
            }

            string payMethod = _cboPaymentMethod.SelectedItem?.ToString() ?? PaymentMethods.Cash;
            if (payMethod == PaymentMethods.Credit)
            {
                if (sup.Supplier.CreditHold)
                {
                    Dialogs.Warn(this, $"Supplier '{sup.Supplier.SupplierName}' is on Credit Hold and cannot accept credit purchase orders.");
                    return;
                }
                if (sup.Supplier.CreditLimit > 0m && _currentGrandTotal > sup.Supplier.AvailableCredit)
                {
                    Dialogs.Warn(this,
                        $"Credit limit exceeded for '{sup.Supplier.SupplierName}'. Available credit: {Theme.Money(sup.Supplier.AvailableCredit)}, PO Total: {Theme.Money(_currentGrandTotal)}.");
                    return;
                }
            }

            _btnSave.Enabled = false;
            try
            {
                string cls = _cboTaxClass.SelectedItem?.ToString() ?? TaxClassifications.Vatable;
                int? branchId = (_cboBranch.SelectedItem as BrOpt)?.Id ?? _initialBranchId ?? Session.ActiveBranchId;
                await _procApi.CreateOrderAsync(new CreatePurchaseOrderDto
                {
                    SupplierId = sup.Supplier.SupplierId,
                    PurchaseRequestId = _fromPrId,
                    BranchId = branchId,
                    ExpectedDeliveryDate = _dtExpected.Value.Date.AddHours(12),
                    TaxClassification = cls,
                    IsTaxInclusive = _chkVatIncl.Checked,
                    VatRate = _companyVatRegistered && sup.Supplier.IsVatRegistered && cls == TaxClassifications.Vatable ? _vatRate : 0m,
                    PaymentMethod = payMethod,
                    Notes = _txtNotes.Text.Trim(),
                    Items = _lines
                });
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to create purchase order.", ex); }
            finally { _btnSave.Enabled = true; }
        }
    }

    [System.ComponentModel.DesignerCategory("Code")]
    public class CreatePrDialog : DialogBase
    {
        private readonly ProcurementApiService _procApi = new();
        private readonly InventoryApiService _invApi = new();
        private readonly OperationsApiService _opsApi = new();

        private readonly DateTimePicker _dtNeeded = UiKit.DatePicker(140);
        private readonly ComboBox _cboBranch = UiKit.Combo(220);
        private readonly TextBox _txtNotes = UiKit.TextBox("Reason / notes for request", 260);
        private readonly ComboBox _cboProduct = UiKit.Combo(215);
        private readonly NumericUpDown _numQty = UiKit.Number(1, 100000m, 2, 85);
        private readonly NumericUpDown _numCost = UiKit.Number(0, 100000000m, 2, 105);
        private readonly NumericUpDown _numExtraCost = UiKit.Number(0, 100000000m, 2, 105);
        private readonly DataGridView _grid;
        private readonly Button _btnSave;

        private readonly List<PurchaseLineInput> _lines = new();
        private List<Product> _products = new();

        private record BrOpt(int? Id, string Label) { public override string ToString() => Label; }
        private record ProdOpt(Product Product) { public override string ToString() => $"{Product.ProductCode} — {Product.ProductName}"; }

        public CreatePrDialog() : base("New Purchase Request", 740, 520)
        {
            _dtNeeded.Value = DateTime.Today.AddDays(7);

            var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 68, WrapContents = false };
            top.Controls.Add(UiKit.Field("Needed By", _dtNeeded, 140));
            if (Session.IsModuleEnabled(ErpModules.Branches))
                top.Controls.Add(UiKit.Field("Requesting Branch *", _cboBranch, 220));
            top.Controls.Add(UiKit.Field("Notes", _txtNotes, Session.IsModuleEnabled(ErpModules.Branches) ? 260 : 460));

            var addBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 68, WrapContents = false };
            _numQty.Value = 1;
            _cboProduct.SelectedIndexChanged += (_, _) =>
            {
                if (_cboProduct.SelectedItem is ProdOpt po)
                {
                    decimal cost = Math.Max(0m, po.Product.CostPrice > 0 ? po.Product.CostPrice : po.Product.UnitPrice);
                    _numCost.Value = Math.Clamp(cost, _numCost.Minimum, _numCost.Maximum);
                }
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

                    if (Session.IsModuleEnabled(ErpModules.Branches))
                    {
                        var branches = (await _opsApi.GetBranchesAsync()).Where(b => b.IsActive).OrderByDescending(b => b.IsHeadOffice).ThenBy(b => b.BranchId).ToList();
                        _cboBranch.Items.Clear();
                        int selIdx = 0;
                        foreach (var b in branches)
                        {
                            string lbl = b.IsHeadOffice ? $"{b.BranchCode} — {b.BranchName} (Main Branch)" : $"{b.BranchCode} — {b.BranchName}";
                            int idx = _cboBranch.Items.Add(new BrOpt(b.BranchId, lbl));
                            if (Session.ActiveBranchId.HasValue && Session.ActiveBranchId.Value == b.BranchId) selIdx = idx;
                        }
                        if (_cboBranch.Items.Count > 0) _cboBranch.SelectedIndex = selIdx;
                    }
                }
                catch (Exception ex) { Dialogs.Error(this, "Unable to load products.", ex); }
            };
        }

        private void OnAdd(object? sender, EventArgs e)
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
                _lines.Add(new PurchaseLineInput { ProductId = opt.Product.ProductId, Quantity = _numQty.Value, UnitCost = _numCost.Value });
            }
            RefreshGrid();
        }

        private void RefreshGrid()
        {
            _grid.Rows.Clear();
            foreach (var l in _lines)
            {
                var p = _products.FirstOrDefault(x => x.ProductId == l.ProductId);
                _grid.Rows.Add(
                    p?.ProductCode ?? $"#{l.ProductId}",
                    p?.ProductName ?? $"Product #{l.ProductId}",
                    l.Quantity.ToString("0.##"),
                    Theme.Money(l.UnitCost),
                    "✕");
            }
        }

        private async void OnSave(object? sender, EventArgs e)
        {
            if (_lines.Count == 0)
            {
                if (_cboProduct.SelectedItem is ProdOpt opt && _numQty.Value > 0m &&
                    Dialogs.Confirm(this,
                        $"No items were added to the list yet.\n\nInclude '{opt.Product.ProductName}' (Qty: {_numQty.Value:0.##}) and submit this Purchase Request?",
                        "Include Selected Product"))
                {
                    OnAdd(null, EventArgs.Empty);
                }
                else
                {
                    Dialogs.Warn(this, "Click '+ Add' to add at least one item.");
                    return;
                }
            }
            _btnSave.Enabled = false;
            try
            {
                await _procApi.CreateRequestAsync(new CreatePurchaseRequestDto
                {
                    NeededByDate = _dtNeeded.Value.Date.AddHours(12),
                    BranchId = (_cboBranch.SelectedItem as BrOpt)?.Id ?? Session.ActiveBranchId,
                    Notes = _txtNotes.Text.Trim(),
                    Items = _lines
                });
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to submit purchase request.", ex); }
            finally { _btnSave.Enabled = true; }
        }
    }

    [System.ComponentModel.DesignerCategory("Code")]
    public class PoDetailDialog : DialogBase
    {
        private readonly ProcurementApiService _api = new();
        private readonly int _poId;
        private PurchaseOrderDetailDto? _detail;

        private readonly Label _lblMeta;
        private readonly Label _lblDeliveryBanner;
        private readonly DataGridView _dgvItems;
        private readonly Button _btnApprove;
        private readonly Button _btnDispatch;
        private readonly Button _btnCancelPo;

        public bool Changed { get; private set; }

        public PoDetailDialog(int poId) : base("Purchase Order Details", 1020, 640)
        {
            _poId = poId;
            _lblMeta = UiKit.Label("Loading…", 9.5f, Theme.Muted);
            _lblMeta.UseMnemonic = false;
            _lblMeta.Margin = new Padding(0, 0, 0, 12);

            _lblDeliveryBanner = UiKit.Label("", 9.5f, Theme.Gold, true);
            _lblDeliveryBanner.UseMnemonic = false;
            _lblDeliveryBanner.Margin = new Padding(0, 12, 0, 2);

            _dgvItems = UiKit.Grid();
            _dgvItems.Margin = Padding.Empty;
            _dgvItems.Columns.Add("Code", "SKU");
            _dgvItems.Columns.Add("Name", "Product");
            _dgvItems.Columns.Add("Ordered", "Ordered");
            _dgvItems.Columns.Add("Received", "Received");
            _dgvItems.Columns.Add("Remaining", "Remaining");
            _dgvItems.Columns.Add("Baseline", "Baseline Cost");
            _dgvItems.Columns.Add("Cost", "PO Unit Cost");
            _dgvItems.Columns.Add("Variance", "Price Change");
            _dgvItems.Columns.Add("Total", "Line Total");
            UiKit.ConfigureAuditGrid(_dgvItems,
                ("Code", 85f, 82, false),
                ("Name", 175f, 145, true),
                ("Ordered", 68f, 62, false),
                ("Received", 72f, 66, false),
                ("Remaining", 82f, 74, false),
                ("Baseline", 112f, 95, false),
                ("Cost", 108f, 92, false),
                ("Variance", 108f, 92, true),
                ("Total", 118f, 100, false));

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
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(_lblMeta, 0, 0);
            layout.Controls.Add(_dgvItems, 0, 1);
            layout.Controls.Add(_lblDeliveryBanner, 0, 2);
            layout.SizeChanged += (_, _) =>
            {
                int wrapW = Math.Max(400, layout.ClientSize.Width - 6);
                _lblMeta.MaximumSize = new Size(wrapW, 0);
                _lblDeliveryBanner.MaximumSize = new Size(wrapW, 0);
            };
            Body.Controls.Add(layout);

            _btnApprove = AddFooterButton("Review & Approve PO", ButtonKind.Primary, OnApprove, 190);
            _btnDispatch = AddFooterButton("Dispatch to Delivery", ButtonKind.Primary, OnDispatch, 190);
            _btnCancelPo = AddFooterButton("Cancel PO", ButtonKind.Danger, OnCancelPo, 130);
            AddFooterButton("Close", ButtonKind.Secondary, (_, _) => Close());

            _btnApprove.Visible = _btnDispatch.Visible = _btnCancelPo.Visible = false;
            Load += async (_, _) => await ReloadAsync();
        }

        private async Task ReloadAsync()
        {
            try
            {
                _detail = await _api.GetOrderAsync(_poId);
                var po = _detail.Order;
                Text = $"PO {po.PoNumber} — {po.Status}";

                string varStr = po.PriceVarianceAmount == 0m
                    ? "No Change"
                    : (po.PriceVarianceAmount > 0m ? $"+{Theme.Money(po.PriceVarianceAmount)} Increase" : $"-{Theme.Money(Math.Abs(po.PriceVarianceAmount))} Savings");
                string delayStr = po.IsDelayed
                    ? $"Delayed ({po.DelayDiscountPercent:0.##}% disc: -{Theme.Money(po.DelayDiscountAmount)})"
                    : "On Schedule (No Delay)";
                string expDate = po.ExpectedDeliveryDate?.ToLocalTime().ToString("yyyy-MM-dd") ?? "TBD";

                string payTxt = string.IsNullOrWhiteSpace(po.PaymentMethod) ? PaymentMethods.Cash : po.PaymentMethod;
                _lblMeta.Text =
                    $"PO #: {po.PoNumber}  |  Supplier: {po.SupplierName}  |  Payment: {payTxt}  |  Status: {po.Status}  |  Expected Arrival: {expDate}\n" +
                    $"Tax: {po.TaxClassification} ({po.VatRate:0.##}% {(po.IsTaxInclusive ? "Incl." : "Excl.")})  |  Input VAT: {Theme.Money(po.InputVatAmount)}  |  Total: {Theme.Money(po.TotalAmount)}\n" +
                    $"Price Change: {varStr}  |  Schedule: {delayStr}  |  Approved By: {po.ApprovedBy ?? "—"}  |  Receipts: {_detail.Receipts.Count}";

                if (_detail.Delivery != null)
                {
                    var d = _detail.Delivery;
                    _lblDeliveryBanner.ForeColor = Theme.Success;
                    _lblDeliveryBanner.Text =
                        $"→ Dispatched to Deliveries ({d.DeliveryNumber})  |  Status: {d.Status}  |  Expected Arrival: {d.ScheduledDate.ToLocalTime():MMM dd, yyyy}" +
                        (string.IsNullOrWhiteSpace(d.ReceivedBy) ? "  (Receive goods in Delivery Management)" : $"  |  Received By: {d.ReceivedBy}");
                }
                else
                {
                    _lblDeliveryBanner.ForeColor = Theme.Gold;
                    _lblDeliveryBanner.Text = po.Status == PurchaseOrderStatus.PendingApproval
                        ? "→ Approve this PO (check price changes & delay discounts) to move it automatically to Delivery Management for receiving."
                        : "→ Goods receiving is processed in Delivery Management.";
                }

                _dgvItems.Rows.Clear();
                foreach (var it in po.Items)
                {
                    decimal unitDiff = it.UnitCost - it.BaselineUnitCost;
                    string diffTxt = it.BaselineUnitCost <= 0m || unitDiff == 0m
                        ? "No Change"
                        : (unitDiff > 0m ? $"+{Theme.Money(unitDiff)}" : $"-{Theme.Money(Math.Abs(unitDiff))}");
                    _dgvItems.Rows.Add(
                        it.ProductCode, it.ProductName,
                        it.OrderedQuantity.ToString("0.##"),
                        it.ReceivedQuantity.ToString("0.##"),
                        (it.OrderedQuantity - it.ReceivedQuantity).ToString("0.##"),
                        it.BaselineUnitCost > 0m ? Theme.Money(it.BaselineUnitCost) : "—",
                        Theme.Money(it.UnitCost),
                        diffTxt,
                        Theme.Money(it.LineTotal));
                }

                _btnApprove.Visible = po.Status == PurchaseOrderStatus.PendingApproval;
                _btnDispatch.Visible = (po.Status == PurchaseOrderStatus.Approved || po.Status == PurchaseOrderStatus.PartiallyReceived) && _detail.Delivery == null;
                _btnCancelPo.Visible = po.Status == PurchaseOrderStatus.PendingApproval || po.Status == PurchaseOrderStatus.Approved;
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to load PO details.", ex); }
        }

        private async void OnApprove(object? sender, EventArgs e)
        {
            if (_detail == null) return;
            using var dlg = new ApprovePoDialog(_detail.Order);
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                Changed = true;
                await ReloadAsync();
            }
        }

        private async void OnDispatch(object? sender, EventArgs e)
        {
            if (_detail == null) return;
            using var dlg = new ApprovePoDialog(_detail.Order, dispatchOnly: true);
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

    [System.ComponentModel.DesignerCategory("Code")]
    public class ApprovePoDialog : DialogBase
    {
        private readonly ProcurementApiService _api = new();
        private readonly HrApiService _hrApi = new();
        private readonly PurchaseOrder _po;
        private readonly bool _dispatchOnly;
        private readonly DateTime _origExpectedLocal;

        private readonly Label _lblPriceCheck;
        private readonly Label _lblPreview;
        private readonly DateTimePicker _dtArrival = UiKit.DatePicker(190);
        private readonly ComboBox _cboPersonnel = UiKit.Combo(215);
        private readonly CheckBox _chkDelayed = new() { Text = "Shipment Delayed? Apply Delay Discount", AutoSize = true, ForeColor = Theme.Warning, Font = Theme.BodyBold, Margin = new Padding(0, 6, 0, 8) };
        private readonly NumericUpDown _numDiscountPct = UiKit.Number(0m, 100m, 2, 130, 5m);
        private readonly TextBox _txtDelayReason = UiKit.TextBox("Delay reason / supplier notice (optional)", 420);
        private readonly Button _btnConfirm;

        public ApprovePoDialog(PurchaseOrder po, bool dispatchOnly = false)
            : base(dispatchOnly ? $"Dispatch {po.PoNumber} to Delivery" : $"Approve {po.PoNumber} & Dispatch to Delivery", 580, 545)
        {
            _po = po;
            _dispatchOnly = dispatchOnly;
            _origExpectedLocal = (po.ExpectedDeliveryDate ?? DateTime.UtcNow.AddDays(7)).ToLocalTime().Date;
            _dtArrival.Value = _origExpectedLocal;

            decimal rawSum = po.Items.Sum(i => i.LineTotal);
            string priceNote = po.PriceVarianceAmount == 0m
                ? "Purchase Price Check: No unit price change compared to baseline cost."
                : (po.PriceVarianceAmount > 0m
                    ? $"Purchase Price Check: +{Theme.Money(po.PriceVarianceAmount)} HIGHER than baseline product cost."
                    : $"Purchase Price Check: -{Theme.Money(Math.Abs(po.PriceVarianceAmount))} LOWER than baseline product cost (savings).");

            _lblPriceCheck = UiKit.Label(
                $"PO Total (Before Delay Discount): {Theme.Money(po.TotalAmount)}  (Base items: {Theme.Money(rawSum)})\n{priceNote}",
                9.5f, po.PriceVarianceAmount > 0m ? Theme.Warning : Theme.Success);
            _lblPriceCheck.MaximumSize = new Size(495, 0);
            _lblPriceCheck.AutoSize = true;
            _lblPriceCheck.Margin = Padding.Empty;

            var infoBox = new Panel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size(520, 68),
                BackColor = Theme.CardAlt,
                Padding = new Padding(12, 10, 12, 10),
                Margin = new Padding(0, 0, 0, 12)
            };
            _lblPriceCheck.Location = new Point(12, 10);
            infoBox.Controls.Add(_lblPriceCheck);

            _cboPersonnel.Items.Add("Unassigned");
            _cboPersonnel.SelectedIndex = 0;

            _dtArrival.ValueChanged += (_, _) =>
            {
                if (_dtArrival.Value.Date > _origExpectedLocal && !_chkDelayed.Checked)
                    _chkDelayed.Checked = true;
                UpdatePreview();
            };

            _chkDelayed.CheckedChanged += (_, _) =>
            {
                _numDiscountPct.Enabled = _chkDelayed.Checked;
                _txtDelayReason.Enabled = _chkDelayed.Checked;
                if (_chkDelayed.Checked && _numDiscountPct.Value == 0m) _numDiscountPct.Value = 5m;
                UpdatePreview();
            };
            _numDiscountPct.ValueChanged += (_, _) => UpdatePreview();
            _numDiscountPct.Enabled = false;
            _txtDelayReason.Enabled = false;

            _lblPreview = UiKit.Label("", 9.5f, Theme.Gold, true);
            _lblPreview.MaximumSize = new Size(495, 0);
            _lblPreview.AutoSize = true;
            _lblPreview.Margin = new Padding(0, 8, 0, 0);

            var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            stack.Controls.Add(infoBox);

            var rowSched = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(520, 66), Margin = Padding.Empty, WrapContents = false };
            rowSched.Controls.Add(UiKit.Field("Expected Arrival / Receiving Date *", _dtArrival, 250));
            rowSched.Controls.Add(UiKit.Field("Delivery Personnel", _cboPersonnel, 235));
            stack.Controls.Add(rowSched);

            stack.Controls.Add(_chkDelayed);

            var rowDisc = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(520, 66), Margin = Padding.Empty, WrapContents = false };
            rowDisc.Controls.Add(UiKit.Field("Delay Discount (%)", _numDiscountPct, 145));
            rowDisc.Controls.Add(UiKit.Field("Delay Reason", _txtDelayReason, 340));
            stack.Controls.Add(rowDisc);
            stack.Controls.Add(_lblPreview);

            Body.Controls.Add(stack);

            _btnConfirm = AddFooterButton(_dispatchOnly ? "Move to Delivery Management" : "Approve & Move to Delivery", ButtonKind.Primary, OnConfirm, 215);
            AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);
            if (_dispatchOnly) _chkDelayed.Enabled = false;

            UpdatePreview();
            Load += async (_, _) =>
            {
                try
                {
                    var emps = await _hrApi.GetEmployeesAsync(activeOnly: true);
                    foreach (var emp in emps) _cboPersonnel.Items.Add(emp.FullName);
                }
                catch { }
            };
        }

        private void UpdatePreview()
        {
            if (_chkDelayed.Checked)
            {
                decimal discPct = _numDiscountPct.Value;
                decimal estDiscAmt = Math.Round(_po.TotalAmount * discPct / 100m, 2);
                _lblPreview.ForeColor = Theme.Warning;
                _lblPreview.Text =
                    $"DELAYED: {discPct:0.##}% discount (~-{Theme.Money(estDiscAmt)}) will be deducted.\nEstimated Revised PO Total: {Theme.Money(Math.Max(0m, _po.TotalAmount - estDiscAmt))}  •  Moves to Delivery ({_dtArrival.Value:MMM dd, yyyy}).";
            }
            else
            {
                _lblPreview.ForeColor = Theme.Success;
                _lblPreview.Text =
                    $"ON SCHEDULE (No Delay): Goods expected to be received on {_dtArrival.Value:MMMM dd, yyyy}.\nPO Total: {Theme.Money(_po.TotalAmount)}  •  Will move automatically to Delivery Management.";
            }
        }

        private async void OnConfirm(object? sender, EventArgs e)
        {
            _btnConfirm.Enabled = false;
            try
            {
                var req = new ApprovePurchaseOrderDto
                {
                    RevisedExpectedDeliveryDate = _dtArrival.Value.Date.AddHours(12),
                    IsDelayed = _chkDelayed.Checked,
                    DelayDiscountPercent = _chkDelayed.Checked ? _numDiscountPct.Value : 0m,
                    DelayReason = _chkDelayed.Checked ? _txtDelayReason.Text.Trim() : null,
                    AssignedPersonnel = _cboPersonnel.SelectedIndex <= 0 ? null : _cboPersonnel.SelectedItem?.ToString()
                };
                var res = _dispatchOnly
                    ? await _api.DispatchOrderDeliveryAsync(_po.PurchaseOrderId, req)
                    : await _api.ApproveOrderAsync(_po.PurchaseOrderId, req);
                Dialogs.Info(this, res.Message);
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { Dialogs.Error(this, _dispatchOnly ? "Unable to dispatch purchase order." : "Unable to approve purchase order.", ex); }
            finally { _btnConfirm.Enabled = true; }
        }
    }
}

