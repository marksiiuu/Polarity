using System.Drawing;
using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    [System.ComponentModel.DesignerCategory("Code")]
    public class BranchManagementPage : PageBase
    {
        private readonly OperationsApiService _api = new();
        private readonly InventoryApiService _invApi = new();
        private enum BranchViewMode { Directory, Summary, BranchStock }

        private BranchViewMode _mode = BranchViewMode.Summary;
        private ComboBox _cboView = null!;
        private ComboBox _cboFilterBranch = null!;
        private readonly DataGridView _grid;
        private readonly GridPager _pager;

        private Label _lblCount = null!, _lblSales = null!, _lblStaff = null!, _lblStockUnits = null!;
        private List<Branch> _branches = new();
        private List<BranchSummaryRowDto> _summaries = new();

        private sealed record BranchOpt(int? Id, string Label) { public override string ToString() => Label; }

        public BranchManagementPage()
            : base("Branch Management", "Manage branches, operational KPIs, stock allocation, and inter-branch transfers.")
        {
            var btnAdd = UiKit.Button("+ Add Branch", ButtonKind.Primary, 130, OnAdd);
            var btnTransfer = UiKit.Button("⇄ Transfer / Restock", ButtonKind.Secondary, 165, OnTransferStock);
            var btnSupply = UiKit.Button("+ Supplier to Branch", ButtonKind.Secondary, 175, OnSupplyFromSupplier);
            btnAdd.Visible = Session.IsAdminOrAbove;
            btnTransfer.Visible = Session.IsManagerOrAbove;
            btnSupply.Visible = Session.IsManagerOrAbove && Session.IsModuleEnabled(ErpModules.Procurement);

            AddActions(
                btnAdd,
                btnTransfer,
                btnSupply,
                UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync())
            );

            SetCards(
                UiKit.SummaryCard("Active Branches", out _lblCount, out _, Theme.Info),
                UiKit.SummaryCard("Branch Net Sales", out _lblSales, out _, Theme.Success),
                UiKit.SummaryCard("Assigned Employees", out _lblStaff, out _, Theme.Gold),
                UiKit.SummaryCard("Branch Stock Units", out _lblStockUnits, out _, Theme.Warning)
            );

            _cboView = UiKit.Combo(215);
            _cboView.Items.AddRange(new object[] { "Branch Directory", "Branch Performance", "Branch Stock Levels" });
            _cboView.SelectedIndex = 1;
            _cboView.SelectedIndexChanged += async (_, _) =>
            {
                _mode = (BranchViewMode)_cboView.SelectedIndex;
                _cboFilterBranch.Visible = _mode == BranchViewMode.BranchStock;
                await LoadAsync();
            };

            _cboFilterBranch = UiKit.Combo(210);
            _cboFilterBranch.Visible = false;
            _cboFilterBranch.SelectedIndexChanged += async (_, _) =>
            {
                if (_mode == BranchViewMode.BranchStock) await LoadAsync();
            };

            AddFilters(_cboView, _cboFilterBranch);

            _grid = UiKit.Grid();
            _grid.CellContentClick += OnGridClick;
            SetContent(_grid);
            _pager = new GridPager(_grid);
            SetFooter(_pager);
        }

        public override async Task LoadAsync()
        {
            ShowLoading("Loading branch operations…");
            try
            {
                _branches = await _api.GetBranchesAsync();
                _summaries = Session.IsManagerOrAbove
                    ? await _api.GetBranchSummaryAsync()
                    : new List<BranchSummaryRowDto>();

                _lblCount.Text = $"{_branches.Count(b => b.IsActive)} / {_branches.Count}";
                _lblSales.Text = Theme.Money(_summaries.Sum(s => s.SalesTotal));
                _lblStaff.Text = _summaries.Sum(s => s.EmployeeCount).ToString("#,##0");
                _lblStockUnits.Text = _summaries.Sum(s => s.StockUnits).ToString("#,##0.##");

                int? prevBranchFilter = (_cboFilterBranch.SelectedItem as BranchOpt)?.Id;
                _cboFilterBranch.Items.Clear();
                _cboFilterBranch.Items.Add(new BranchOpt(null, "All Branches"));
                foreach (var b in _branches)
                    _cboFilterBranch.Items.Add(new BranchOpt(b.BranchId, b.IsHeadOffice ? $"{b.BranchCode} — {b.BranchName} (Main Branch)" : $"{b.BranchCode} — {b.BranchName}"));
                int selIdx = 0;
                if (prevBranchFilter.HasValue)
                {
                    for (int i = 0; i < _cboFilterBranch.Items.Count; i++)
                        if (((BranchOpt)_cboFilterBranch.Items[i]!).Id == prevBranchFilter.Value) selIdx = i;
                }
                _cboFilterBranch.SelectedIndex = selIdx;

                ConfigureColumns();

                if (_mode == BranchViewMode.Directory)
                {
                    _pager.SetRows(_branches.Select(b => new object[]
                    {
                        b.BranchCode,
                        b.BranchName + (b.IsHeadOffice ? " (Main Branch)" : ""),
                        b.ManagerName ?? "—",
                        b.Address ?? "—",
                        b.ContactNumber ?? "—",
                        b.IsActive ? "Active" : "Inactive",
                        "Edit"
                    }).ToList(), _branches.Select(b => (object?)b).ToList());
                    if (_branches.Count == 0) ShowEmpty("No branches configured yet. Click '+ Add Branch' to add one."); else HideState();
                }
                else if (_mode == BranchViewMode.Summary)
                {
                    _pager.SetRows(_summaries.Select(s => new object[]
                    {
                        s.BranchCode,
                        s.BranchName + (s.IsHeadOffice ? " (Main Branch)" : ""),
                        s.ManagerName ?? "—",
                        s.SalesCount.ToString("#,##0"),
                        Theme.Money(s.SalesTotal),
                        s.EmployeeCount.ToString("#,##0"),
                        s.StockUnits.ToString("#,##0.##"),
                        s.DeliveryCount.ToString("#,##0"),
                        s.IsActive ? "Active" : "Inactive"
                    }).ToList());
                    if (_summaries.Count == 0) ShowEmpty("No branch performance data available."); else HideState();
                }
                else
                {
                    int? branchId = (_cboFilterBranch.SelectedItem as BranchOpt)?.Id;
                    var stock = await _api.GetBranchStockAsync(branchId);
                    _pager.SetRows(stock.Select(s => new object[]
                    {
                        $"{s.BranchCode} — {s.BranchName}",
                        s.ProductCode,
                        s.ProductName,
                        s.QuantityOnHand.ToString("#,##0.##"),
                        Theme.Money(s.AverageCost),
                        Theme.Money(s.UnitPrice),
                        Theme.Money(s.QuantityOnHand * s.AverageCost),
                        s.LastUpdatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm")
                    }).ToList());
                    if (stock.Count == 0) ShowEmpty("No branch stock movements recorded yet. Receive POs or transfer stock into a branch."); else HideState();
                }
            }
            catch (Exception ex) { ShowError("Unable to load branches: " + ex.Message, LoadAsync); }
        }

        private void ConfigureColumns()
        {
            _grid.Columns.Clear();
            if (_mode == BranchViewMode.Directory)
            {
                _grid.Columns.Add("Code", "Branch Code");
                _grid.Columns.Add("Name", "Branch Name");
                _grid.Columns.Add("Mgr", "Manager");
                _grid.Columns.Add("Addr", "Address");
                _grid.Columns.Add("Phone", "Contact");
                _grid.Columns.Add("Status", "Status");
                UiKit.ColorStatusColumn(_grid, "Status");
                _grid.Columns.Add(UiKit.GridButton("Edit", "Edit", 70));
            }
            else if (_mode == BranchViewMode.Summary)
            {
                _grid.Columns.Add("Code", "Code");
                _grid.Columns.Add("Name", "Branch");
                _grid.Columns.Add("Mgr", "Manager");
                _grid.Columns.Add("Orders", "Sales #");
                _grid.Columns.Add("Rev", "Sales Revenue");
                _grid.Columns.Add("Emp", "Employees");
                _grid.Columns.Add("Stock", "Stock Units");
                _grid.Columns.Add("Del", "Deliveries");
                _grid.Columns.Add("Status", "Status");
                UiKit.ColorStatusColumn(_grid, "Status");
            }
            else
            {
                _grid.Columns.Add("Branch", "Branch");
                _grid.Columns.Add("Code", "SKU");
                _grid.Columns.Add("Product", "Product");
                _grid.Columns.Add("Qty", "Qty On Hand");
                _grid.Columns.Add("Cost", "Avg Cost");
                _grid.Columns.Add("Price", "Selling Price");
                _grid.Columns.Add("Val", "Inventory Value");
                _grid.Columns.Add("Updated", "Updated");
            }
        }

        private async void OnAdd(object? sender, EventArgs e)
        {
            using var dlg = new BranchDialog();
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }

        private async void OnTransferStock(object? sender, EventArgs e)
        {
            int? preferredDest = (_cboFilterBranch.SelectedItem as BranchOpt)?.Id ?? Session.ActiveBranchId;
            using var dlg = new TransferBranchStockDialog(_api, _invApi, _branches, preferredDest);
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }

        private async void OnSupplyFromSupplier(object? sender, EventArgs e)
        {
            int? preferredDest = (_cboFilterBranch.SelectedItem as BranchOpt)?.Id ?? Session.ActiveBranchId;
            using var dlg = new SupplyBranchFromSupplierDialog(_api, _invApi, _branches, preferredDest);
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }

        private async void OnGridClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || _mode != BranchViewMode.Directory || _grid.Columns[e.ColumnIndex].Name != "Edit") return;
            if (_grid.Rows[e.RowIndex].Tag is not Branch b) return;
            using var dlg = new BranchDialog(b);
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }
    }

    [System.ComponentModel.DesignerCategory("Code")]
    internal sealed class TransferBranchStockDialog : DialogBase
    {
        private readonly OperationsApiService _api;
        private readonly InventoryApiService _invApi;
        private readonly HrApiService _hrApi = new();
        private readonly ComboBox _cboFrom = UiKit.Combo(210);
        private readonly ComboBox _cboTo = UiKit.Combo(210);
        private readonly ComboBox _cboProduct = UiKit.Combo(430);
        private readonly Label _lblAvail = UiKit.Label("Available at source: checking…", 8.5f, Theme.Gold, false);
        private readonly NumericUpDown _numQty = UiKit.Number(0.01m, 1000000m, 2, 180, 1m);
        private readonly CheckBox _chkViaDelivery = new()
        {
            Text = "Dispatch via Delivery Order (track driver & branch receipt)",
            Checked = true,
            ForeColor = Theme.Gold,
            AutoSize = true,
            Margin = new Padding(0, 4, 0, 4)
        };
        private readonly ComboBox _cboDriver = UiKit.Combo(210);
        private readonly DateTimePicker _dtSched = UiKit.DatePicker(210);
        private readonly TextBox _txtNotes = UiKit.TextBox("Transfer reason / dispatch note", 430);
        private readonly Button _save;
        private bool _ready;

        private sealed record BranchOpt(int Id, string Name) { public override string ToString() => Name; }
        private sealed record ProdOpt(int Id, string Name) { public override string ToString() => Name; }

        public TransferBranchStockDialog(OperationsApiService api, InventoryApiService invApi, List<Branch> branches, int? preferredDestBranchId = null)
            : base("Transfer / Restock Branch Stock", 500, 585)
        {
            _api = api;
            _invApi = invApi;
            _dtSched.Value = DateTime.Today.AddDays(1);

            var activeBranches = branches.Where(x => x.IsActive)
                .OrderByDescending(x => x.IsHeadOffice)
                .ThenBy(x => x.BranchId)
                .ToList();

            _cboFrom.Items.Add(new BranchOpt(0, "Unallocated / Main Warehouse"));
            foreach (var b in activeBranches)
            {
                string label = b.IsHeadOffice ? $"{b.BranchCode} — {b.BranchName} (Main Branch)" : $"{b.BranchCode} — {b.BranchName}";
                _cboFrom.Items.Add(new BranchOpt(b.BranchId, label));
                _cboTo.Items.Add(new BranchOpt(b.BranchId, label));
            }
            if (_cboFrom.Items.Count > 1) _cboFrom.SelectedIndex = 1;
            else if (_cboFrom.Items.Count > 0) _cboFrom.SelectedIndex = 0;

            int destIdx = activeBranches.Count > 1 ? 1 : 0;
            if (preferredDestBranchId.HasValue)
            {
                int found = activeBranches.FindIndex(b => b.BranchId == preferredDestBranchId.Value);
                if (found >= 0) destIdx = found;
            }
            if (_cboTo.Items.Count > 0) _cboTo.SelectedIndex = destIdx;

            _cboDriver.Items.Add("Unassigned");
            _cboDriver.SelectedIndex = 0;

            _chkViaDelivery.CheckedChanged += (_, _) =>
            {
                _cboDriver.Enabled = _chkViaDelivery.Checked;
                _dtSched.Enabled = _chkViaDelivery.Checked;
                if (_save != null) _save.Text = _chkViaDelivery.Checked ? "Dispatch Delivery" : "Confirm Transfer";
            };
            _cboFrom.SelectedIndexChanged += async (_, _) => await RefreshAvailabilityAsync();
            _cboProduct.SelectedIndexChanged += async (_, _) => await RefreshAvailabilityAsync();

            var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            var rowBranches = new FlowLayoutPanel { Width = 445, Height = 66, Margin = Padding.Empty, WrapContents = false };
            rowBranches.Controls.Add(UiKit.Field("Source Branch / Pool *", _cboFrom, 210));
            rowBranches.Controls.Add(UiKit.Field("Destination Branch *", _cboTo, 210));

            var rowDeliv = new FlowLayoutPanel { Width = 445, Height = 66, Margin = Padding.Empty, WrapContents = false };
            rowDeliv.Controls.Add(UiKit.Field("Assigned Driver", _cboDriver, 210));
            rowDeliv.Controls.Add(UiKit.Field("Expected Arrival", _dtSched, 210));

            stack.Controls.Add(rowBranches);
            stack.Controls.Add(UiKit.Field("Product *", _cboProduct, 430));
            stack.Controls.Add(_lblAvail);
            stack.Controls.Add(UiKit.Field("Transfer Quantity *", _numQty, 180));
            stack.Controls.Add(_chkViaDelivery);
            stack.Controls.Add(rowDeliv);
            stack.Controls.Add(UiKit.Field("Notes", _txtNotes, 430));
            Body.Controls.Add(stack);

            _save = AddFooterButton("Dispatch Delivery", ButtonKind.Primary, OnSave, 165);
            AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);

            Load += async (_, _) =>
            {
                try
                {
                    var pTask = _invApi.GetProductsAsync();
                    var eTask = _hrApi.GetEmployeesAsync(activeOnly: true);
                    await Task.WhenAll(pTask);
                    foreach (var p in pTask.Result.Where(x => x.IsActive).OrderBy(x => x.ProductName))
                        _cboProduct.Items.Add(new ProdOpt(p.ProductId, $"{p.ProductCode} — {p.ProductName}"));
                    try
                    {
                        foreach (var emp in await eTask)
                            _cboDriver.Items.Add(emp.FullName);
                    }
                    catch { }
                    _ready = true;
                    if (_cboProduct.Items.Count > 0) _cboProduct.SelectedIndex = 0;
                    await RefreshAvailabilityAsync();
                }
                catch { }
            };
        }

        private async Task RefreshAvailabilityAsync()
        {
            if (!_ready || _cboFrom.SelectedItem is not BranchOpt from || _cboProduct.SelectedItem is not ProdOpt prod)
                return;
            try
            {
                decimal avail = await _api.GetAvailableSourceStockAsync(from.Id, prod.Id);
                _lblAvail.Text = $"Available at source ({from.Name}): {avail:0.##} units";
                _lblAvail.ForeColor = avail > 0 ? Theme.Success : Theme.Danger;
            }
            catch
            {
                _lblAvail.Text = "Available at source: unable to check";
                _lblAvail.ForeColor = Theme.Muted;
            }
        }

        private async void OnSave(object? sender, EventArgs e)
        {
            if (_cboFrom.SelectedItem is not BranchOpt from || _cboTo.SelectedItem is not BranchOpt to)
            {
                Dialogs.Warn(this, "Select valid source and destination branches.");
                return;
            }
            if (from.Id > 0 && from.Id == to.Id)
            {
                Dialogs.Warn(this, "Source and destination branches must be different.");
                return;
            }
            if (_cboProduct.SelectedItem is not ProdOpt prod)
            {
                Dialogs.Warn(this, "Select a product to transfer.");
                return;
            }
            _save.Enabled = false;
            try
            {
                string? driver = _cboDriver.SelectedIndex <= 0 ? null : _cboDriver.SelectedItem?.ToString();
                var res = await _api.TransferBranchStockAsync(
                    from.Id, to.Id, prod.Id, _numQty.Value, _txtNotes.Text.Trim(),
                    viaDelivery: _chkViaDelivery.Checked,
                    assignedPersonnel: driver,
                    scheduledDate: _dtSched.Value.Date.AddHours(12));
                Dialogs.Info(this, !string.IsNullOrWhiteSpace(res.Message)
                    ? res.Message
                    : $"Transferred {_numQty.Value:0.##} units from {from.Name} to {to.Name}.");
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to transfer stock.", ex); }
            finally { _save.Enabled = true; }
        }
    }

    [System.ComponentModel.DesignerCategory("Code")]
    internal sealed class SupplyBranchFromSupplierDialog : DialogBase
    {
        private readonly OperationsApiService _api;
        private readonly InventoryApiService _invApi;
        private readonly SalesApiService _salesApi = new();
        private readonly HrApiService _hrApi = new();

        private readonly ComboBox _cboSupplier = UiKit.Combo(210);
        private readonly ComboBox _cboBranch = UiKit.Combo(210);
        private readonly ComboBox _cboProduct = UiKit.Combo(430);
        private readonly NumericUpDown _numQty = UiKit.Number(0.01m, 1000000m, 2, 135, 1m);
        private readonly NumericUpDown _numCost = UiKit.Number(0m, 100000000m, 2, 140, 0m);
        private readonly NumericUpDown _numExtra = UiKit.Number(0m, 100000000m, 2, 135, 0m);
        private readonly ComboBox _cboTaxClass = UiKit.Combo(135);
        private readonly CheckBox _chkVatIncl = new() { Text = "VAT Incl.", Checked = false, ForeColor = Theme.Gold, AutoSize = true, Margin = new Padding(6, 26, 0, 0) };
        private readonly CheckBox _chkReceiveNow = new() { Text = "Receive immediately into target branch stock", Checked = true, ForeColor = Theme.Success, AutoSize = true, Margin = new Padding(0, 4, 0, 2) };
        private readonly CheckBox _chkCreateAp = new() { Text = "Also create Accounts Payable (AP Net 30)", Checked = false, ForeColor = Theme.Text, AutoSize = true, Margin = new Padding(0, 2, 0, 4) };
        private readonly ComboBox _cboDriver = UiKit.Combo(210);
        private readonly DateTimePicker _dtExpected = UiKit.DatePicker(210);
        private readonly TextBox _txtNotes = UiKit.TextBox("PO / delivery instructions", 430);
        private readonly Button _save;

        private sealed record SupOpt(int Id, string Name) { public override string ToString() => Name; }
        private sealed record BrOpt(int Id, string Name) { public override string ToString() => Name; }
        private sealed record ProdOpt(Product Product) { public override string ToString() => $"{Product.ProductCode} — {Product.ProductName}"; }

        public SupplyBranchFromSupplierDialog(OperationsApiService api, InventoryApiService invApi, List<Branch> branches, int? preferredDestBranchId = null)
            : base("Supply Product from Supplier to Branch", 500, 625)
        {
            _api = api;
            _invApi = invApi;
            _dtExpected.Value = DateTime.Today.AddDays(3);

            var activeBranches = branches.Where(x => x.IsActive)
                .OrderByDescending(x => x.IsHeadOffice)
                .ThenBy(x => x.BranchId)
                .ToList();
            int selIdx = 0;
            for (int i = 0; i < activeBranches.Count; i++)
            {
                var b = activeBranches[i];
                string lbl = b.IsHeadOffice ? $"{b.BranchCode} — {b.BranchName} (Main Branch)" : $"{b.BranchCode} — {b.BranchName}";
                _cboBranch.Items.Add(new BrOpt(b.BranchId, lbl));
                if (preferredDestBranchId.HasValue && b.BranchId == preferredDestBranchId.Value) selIdx = i;
            }
            if (_cboBranch.Items.Count > 0) _cboBranch.SelectedIndex = selIdx;

            _cboTaxClass.Items.AddRange(TaxClassifications.All);
            _cboTaxClass.SelectedIndex = 0;
            _cboDriver.Items.Add("Unassigned");
            _cboDriver.SelectedIndex = 0;
            _chkCreateAp.Visible = Session.IsModuleEnabled(ErpModules.Finance);

            _cboProduct.SelectedIndexChanged += (_, _) =>
            {
                if (_cboProduct.SelectedItem is ProdOpt opt)
                {
                    decimal cost = opt.Product.AverageCost > 0 ? opt.Product.AverageCost : opt.Product.CostPrice;
                    _numCost.Value = Math.Clamp(cost, _numCost.Minimum, _numCost.Maximum);
                }
            };

            _chkReceiveNow.CheckedChanged += (_, _) =>
            {
                _cboDriver.Enabled = !_chkReceiveNow.Checked;
                _dtExpected.Enabled = !_chkReceiveNow.Checked;
                if (_save != null) _save.Text = _chkReceiveNow.Checked ? "Approve & Receive" : "Approve & Dispatch PO";
            };
            _cboDriver.Enabled = false;
            _dtExpected.Enabled = false;

            var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            var rowTop = new FlowLayoutPanel { Width = 445, Height = 66, Margin = Padding.Empty, WrapContents = false };
            rowTop.Controls.Add(UiKit.Field("Supplier *", _cboSupplier, 210));
            rowTop.Controls.Add(UiKit.Field("Target Branch *", _cboBranch, 210));

            var rowQty = new FlowLayoutPanel { Width = 445, Height = 66, Margin = Padding.Empty, WrapContents = false };
            rowQty.Controls.Add(UiKit.Field("Quantity *", _numQty, 135));
            rowQty.Controls.Add(UiKit.Field("Unit Cost (₱) *", _numCost, 140));
            rowQty.Controls.Add(UiKit.Field("Addtl Cost (₱)", _numExtra, 135));

            var rowTax = new FlowLayoutPanel { Width = 445, Height = 66, Margin = Padding.Empty, WrapContents = false };
            rowTax.Controls.Add(UiKit.Field("Tax Class", _cboTaxClass, 135));
            rowTax.Controls.Add(_chkVatIncl);

            var rowDeliv = new FlowLayoutPanel { Width = 445, Height = 66, Margin = Padding.Empty, WrapContents = false };
            rowDeliv.Controls.Add(UiKit.Field("Delivery Personnel", _cboDriver, 210));
            rowDeliv.Controls.Add(UiKit.Field("Expected Arrival", _dtExpected, 210));

            stack.Controls.Add(rowTop);
            stack.Controls.Add(UiKit.Field("Product *", _cboProduct, 430));
            stack.Controls.Add(rowQty);
            stack.Controls.Add(rowTax);
            stack.Controls.Add(_chkReceiveNow);
            stack.Controls.Add(_chkCreateAp);
            stack.Controls.Add(rowDeliv);
            stack.Controls.Add(UiKit.Field("Notes", _txtNotes, 430));
            Body.Controls.Add(stack);

            _save = AddFooterButton("Approve & Receive", ButtonKind.Primary, OnSave, 175);
            AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);

            Load += async (_, _) =>
            {
                try
                {
                    var sTask = _salesApi.GetSuppliersAsync();
                    var pTask = _invApi.GetProductsAsync();
                    var tTask = _salesApi.GetPosTaxConfigAsync();
                    var eTask = _hrApi.GetEmployeesAsync(activeOnly: true);
                    await Task.WhenAll(sTask, pTask);

                    foreach (var s in sTask.Result.Where(x => x.IsActive))
                        _cboSupplier.Items.Add(new SupOpt(s.SupplierId, $"{s.SupplierName} ({(s.IsVatRegistered ? "VAT" : "Non-VAT")})"));
                    if (_cboSupplier.Items.Count > 0) _cboSupplier.SelectedIndex = 0;

                    foreach (var p in pTask.Result.Where(x => x.IsActive).OrderBy(x => x.ProductName))
                        _cboProduct.Items.Add(new ProdOpt(p));
                    if (_cboProduct.Items.Count > 0) _cboProduct.SelectedIndex = 0;

                    try
                    {
                        var cfg = await tTask;
                        _chkVatIncl.Checked = cfg.DefaultIsTaxInclusive;
                    }
                    catch { }
                    try
                    {
                        foreach (var emp in await eTask)
                            _cboDriver.Items.Add(emp.FullName);
                    }
                    catch { }
                }
                catch (Exception ex) { Dialogs.Error(this, "Unable to load supplier/product lookups.", ex); }
            };
        }

        private async void OnSave(object? sender, EventArgs e)
        {
            if (_cboSupplier.SelectedItem is not SupOpt sup)
            {
                Dialogs.Warn(this, "Select a supplier.");
                return;
            }
            if (_cboBranch.SelectedItem is not BrOpt br)
            {
                Dialogs.Warn(this, "Select a target branch.");
                return;
            }
            if (_cboProduct.SelectedItem is not ProdOpt prod)
            {
                Dialogs.Warn(this, "Select a product.");
                return;
            }

            _save.Enabled = false;
            try
            {
                string? driver = _cboDriver.SelectedIndex <= 0 ? null : _cboDriver.SelectedItem?.ToString();
                var res = await _api.SupplyBranchFromSupplierAsync(new Polarity.domain.contracts.SupplyBranchFromSupplierDto
                {
                    SupplierId = sup.Id,
                    ProductId = prod.Product.ProductId,
                    ToBranchId = br.Id,
                    Quantity = _numQty.Value,
                    UnitCost = _numCost.Value,
                    AdditionalAcquisitionCost = _numExtra.Value,
                    TaxClassification = _cboTaxClass.SelectedItem?.ToString() ?? TaxClassifications.Vatable,
                    IsTaxInclusive = _chkVatIncl.Checked,
                    ReceiveImmediately = _chkReceiveNow.Checked,
                    CreatePayable = _chkReceiveNow.Checked && _chkCreateAp.Checked,
                    AssignedPersonnel = driver,
                    ExpectedDeliveryDate = _dtExpected.Value.Date.AddHours(12),
                    Notes = _txtNotes.Text.Trim()
                });
                Dialogs.Info(this, res.Message);
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to supply branch from supplier.", ex); }
            finally { _save.Enabled = true; }
        }
    }
}
