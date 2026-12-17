using System.Drawing;
using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    /// <summary>
    /// Standardized Inventory Management page: full-width table, category &amp; status filters,
    /// valuation card, stock adjustments, movement history, and CRUD integration.
    /// </summary>
    [System.ComponentModel.DesignerCategory("Code")]
    public class InventoryPage : PageBase
    {
        private readonly InventoryApiService _inventoryApi;
        private readonly CatalogApiService _catalogApi = new();
        private readonly Action _onAddProduct;
        private readonly Action<Product> _onEditProduct;

        private Label _lblTotalProducts = null!;
        private Label _lblTotalCap = null!;
        private Label _lblLowStock = null!;
        private Label _lblLowCap = null!;
        private Label _lblValuation = null!;
        private Label _lblValCap = null!;
        private Label _lblOutOfStock = null!;
        private Label _lblOutCap = null!;

        private TextBox _txtSearch = null!;
        private ComboBox _cboCategory = null!;
        private ComboBox _cboStatus = null!;
        private DataGridView _grid = null!;
        private GridPager _pager = null!;

        private List<Product> _products = new();
        private List<Inventory> _inventories = new();
        private List<ProductCategory> _categories = new();

        private record CategoryOption(int? Id, string Name)
        {
            public override string ToString() => Name;
        }

        public InventoryPage(InventoryApiService inventoryApi, Action onAddProduct, Action<Product> onEditProduct)
            : base("Inventory Management", "Manage IT equipment products, categories, stock levels, and valuation.")
        {
            _inventoryApi = inventoryApi;
            _onAddProduct = onAddProduct;
            _onEditProduct = onEditProduct;

            var actions = new List<Control>();
            if (Session.IsManagerOrAbove)
            {
                actions.Add(UiKit.Button("+ Add Product", ButtonKind.Primary, 140, (_, _) => _onAddProduct()));
                actions.Add(UiKit.Button("Categories", ButtonKind.Secondary, 115, OnManageCategories));
                actions.Add(UiKit.Button("Low Stock Threshold", ButtonKind.Secondary, 175, OnManageThresholds));
            }
            actions.Add(UiKit.Button("Stock History", ButtonKind.Secondary, 125, (_, _) => { using var d = new StockHistoryDialog(); d.ShowDialog(this); }));
            actions.Add(UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync()));
            AddActions(actions.ToArray());

            SetCards(
                UiKit.SummaryCard("Total Products", out _lblTotalProducts, out _lblTotalCap, Theme.Info),
                UiKit.SummaryCard("Low Stock Alerts", out _lblLowStock, out _lblLowCap, Theme.Warning),
                UiKit.SummaryCard("Out of Stock", out _lblOutOfStock, out _lblOutCap, Theme.Danger),
                UiKit.SummaryCard("Inventory Valuation", out _lblValuation, out _lblValCap, Theme.Gold)
            );

            _txtSearch = UiKit.SearchBox("Search SKU, product name, or barcode…", 320);
            _txtSearch.TextChanged += (_, _) => ApplyFilter();

            _cboCategory = UiKit.Combo(180);
            _cboCategory.SelectedIndexChanged += (_, _) => ApplyFilter();

            _cboStatus = UiKit.Combo(160);
            _cboStatus.Items.AddRange(new object[] { "All Status", "Active", "Inactive", "Low Stock", "Out of Stock" });
            _cboStatus.SelectedIndex = 0;
            _cboStatus.SelectedIndexChanged += (_, _) => ApplyFilter();

            AddFilters(_txtSearch, _cboCategory, _cboStatus);

            _grid = UiKit.Grid();
            _grid.Columns.Add("ProductId", "ID");
            _grid.Columns.Add("ProductCode", "SKU");
            _grid.Columns.Add("ProductName", "Product Name");
            _grid.Columns.Add("Category", "Category");
            _grid.Columns.Add("Quantity", "On Hand");
            _grid.Columns.Add("ReorderLevel", "Low Stock Threshold");
            _grid.Columns.Add("UnitPrice", "Selling Price");
            _grid.Columns.Add("Valuation", "Stock Value");
            _grid.Columns.Add("Status", "Status");

            _grid.Columns["ProductId"]!.Visible = false;
            _grid.Columns["ProductCode"]!.FillWeight = 65;
            _grid.Columns["ProductName"]!.FillWeight = 135;
            _grid.Columns["Category"]!.FillWeight = 75;
            _grid.Columns["Quantity"]!.FillWeight = 55;
            _grid.Columns["ReorderLevel"]!.FillWeight = 55;
            _grid.Columns["UnitPrice"]!.FillWeight = 70;
            _grid.Columns["Valuation"]!.FillWeight = 75;
            _grid.Columns["Status"]!.FillWeight = 60;

            UiKit.ColorStatusColumn(_grid, "Status");

            if (Session.IsManagerOrAbove)
            {
                _grid.Columns.Add(UiKit.GridButton("Adjust", "Adjust", 84));
                _grid.Columns.Add(UiKit.GridButton("Edit", "Edit", 74));
                _grid.Columns.Add(UiKit.GridButton("StatusAction", "", 115));
            }

            _grid.CellContentClick += OnGridClick;

            SetContent(_grid);
            _pager = new GridPager(_grid);
            SetFooter(_pager);
        }

        public override async Task LoadAsync()
        {
            ShowLoading("Loading inventory…");
            try
            {
                var pTask = _inventoryApi.GetProductsAsync();
                var iTask = _inventoryApi.GetInventoryAsync(Session.ActiveBranchId);
                var cTask = _catalogApi.GetCategoriesAsync();
                await Task.WhenAll(pTask, iTask, cTask);

                _products = pTask.Result;
                _inventories = iTask.Result;
                _categories = cTask.Result;

                var prevCat = (_cboCategory.SelectedItem as CategoryOption)?.Id;
                _cboCategory.SelectedIndexChanged -= OnCatChanged;
                _cboCategory.Items.Clear();
                _cboCategory.Items.Add(new CategoryOption(null, "All Categories"));
                foreach (var c in _categories)
                    _cboCategory.Items.Add(new CategoryOption(c.CategoryId, c.CategoryName));
                _cboCategory.SelectedIndex = 0;
                if (prevCat.HasValue)
                {
                    for (int i = 0; i < _cboCategory.Items.Count; i++)
                        if (((CategoryOption)_cboCategory.Items[i]!).Id == prevCat)
                            _cboCategory.SelectedIndex = i;
                }
                _cboCategory.SelectedIndexChanged += OnCatChanged;

                UpdateSummaryCards();
                ApplyFilter();
            }
            catch (Exception ex)
            {
                ShowError("Unable to load inventory: " + ex.Message, LoadAsync);
            }
        }

        private void OnCatChanged(object? sender, EventArgs e) => ApplyFilter();

        private void UpdateSummaryCards()
        {
            var invByProduct = _inventories.GroupBy(i => i.ProductId).ToDictionary(g => g.Key, g => g.First());
            int low = 0, outOfStock = 0, active = 0;
            decimal totalCostVal = 0, totalRetailVal = 0;

            foreach (var p in _products)
            {
                if (p.IsActive) active++;
                invByProduct.TryGetValue(p.ProductId, out var inv);
                decimal qty = inv?.QuantityOnHand ?? 0;
                decimal reorder = inv?.ReorderLevel ?? 0;

                if (p.IsActive && qty <= 0) outOfStock++;
                else if (p.IsActive && inv != null && qty <= reorder) low++;

                decimal cost = p.CostPrice > 0 ? p.CostPrice : p.UnitPrice;
                totalCostVal += qty * cost;
                totalRetailVal += qty * p.UnitPrice;
            }

            _lblTotalProducts.Text = _products.Count.ToString("#,##0");
            _lblTotalCap.Text = $"{active} active products";

            _lblLowStock.Text = low.ToString("#,##0");
            _lblLowCap.Text = low > 0 ? "At or below reorder level" : "No low stock alerts";
            _lblLowStock.ForeColor = low > 0 ? Theme.Warning : Theme.Success;

            _lblOutOfStock.Text = outOfStock.ToString("#,##0");
            _lblOutCap.Text = outOfStock > 0 ? "Needs restocking" : "All stocked";
            _lblOutOfStock.ForeColor = outOfStock > 0 ? Theme.Danger : Theme.Success;

            _lblValuation.Text = Theme.Money(totalCostVal);
            _lblValCap.Text = string.IsNullOrWhiteSpace(Session.ActiveBranchName)
                ? $"Retail value: {Theme.Money(totalRetailVal)}"
                : $"Retail: {Theme.Money(totalRetailVal)} • {Session.ActiveBranchName}";
        }

        private void ApplyFilter()
        {
            var term = _txtSearch.Text.Trim();
            var catId = (_cboCategory.SelectedItem as CategoryOption)?.Id;
            var statusFilter = _cboStatus.SelectedItem?.ToString() ?? "All Status";

            var invByProduct = _inventories.GroupBy(i => i.ProductId).ToDictionary(g => g.Key, g => g.First());
            var catById = _categories.ToDictionary(c => c.CategoryId, c => c.CategoryName);

            var rows = new List<object[]>();
            var tags = new List<object?>();

            foreach (var p in _products)
            {
                invByProduct.TryGetValue(p.ProductId, out var inv);
                decimal qty = inv?.QuantityOnHand ?? 0;
                decimal reorder = inv?.ReorderLevel ?? 0;
                string catName = p.CategoryId.HasValue && catById.TryGetValue(p.CategoryId.Value, out var cn) ? cn : "—";

                if (catId.HasValue && p.CategoryId != catId) continue;

                bool isLow = p.IsActive && inv != null && qty > 0 && qty <= reorder;
                bool isOut = p.IsActive && qty <= 0;

                if (statusFilter == "Active" && !p.IsActive) continue;
                if (statusFilter == "Inactive" && p.IsActive) continue;
                if (statusFilter == "Low Stock" && !isLow) continue;
                if (statusFilter == "Out of Stock" && !isOut) continue;

                if (!string.IsNullOrEmpty(term))
                {
                    bool hit = p.ProductName.Contains(term, StringComparison.OrdinalIgnoreCase)
                            || p.ProductCode.Contains(term, StringComparison.OrdinalIgnoreCase)
                            || (p.Barcode?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false)
                            || catName.Contains(term, StringComparison.OrdinalIgnoreCase);
                    if (!hit) continue;
                }

                string statusText = !p.IsActive ? "Inactive" : isOut ? "Out of Stock" : isLow ? "Low Stock" : "Active";
                decimal unitVal = p.CostPrice > 0 ? p.CostPrice : p.UnitPrice;

                var row = Session.IsManagerOrAbove
                    ? new object[]
                    {
                        p.ProductId, p.ProductCode, p.ProductName, catName,
                        qty.ToString("0.##"), reorder.ToString("0.##"),
                        Theme.Money(p.UnitPrice), Theme.Money(qty * unitVal),
                        statusText, "Adjust", "Edit", p.IsActive ? "Deactivate" : "Reactivate"
                    }
                    : new object[]
                    {
                        p.ProductId, p.ProductCode, p.ProductName, catName,
                        qty.ToString("0.##"), reorder.ToString("0.##"),
                        Theme.Money(p.UnitPrice), Theme.Money(qty * unitVal),
                        statusText
                    };

                rows.Add(row);
                tags.Add((p, qty, reorder));
            }

            _pager.SetRows(rows, tags);
            if (rows.Count == 0 && _products.Count == 0)
                ShowEmpty("No products found. Click '+ Add Product' to add your first IT product.");
            else
                HideState();
        }

        private async void OnGridClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0) return;
            var col = _grid.Columns[e.ColumnIndex].Name;
            if (_grid.Rows[e.RowIndex].Tag is not ValueTuple<Product, decimal, decimal> item) return;
            var (product, qty, reorder) = item;

            if (col == "Edit")
            {
                _onEditProduct(product);
            }
            else if (col == "Adjust")
            {
                using var dlg = new StockAdjustDialog(product, qty, reorder);
                if (dlg.ShowDialog(this) == DialogResult.OK)
                    await LoadAsync();
            }
            else if (col == "StatusAction")
            {
                string verb = product.IsActive ? "deactivate" : "reactivate";
                if (!Dialogs.Confirm(this, $"Are you sure you want to {verb} '{product.ProductName}'?",
                    "Confirm Product Status", destructive: product.IsActive))
                    return;

                try
                {
                    if (product.IsActive)
                        await _inventoryApi.DeactivateProductAsync(product.ProductId);
                    else
                        await _inventoryApi.ReactivateProductAsync(product.ProductId);

                    await LoadAsync();
                }
                catch (Exception ex)
                {
                    Dialogs.Error(this, "Unable to update product status.", ex);
                }
            }
        }

        private async void OnManageCategories(object? sender, EventArgs e)
        {
            using var dlg = new CategoryManagerDialog();
            dlg.ShowDialog(this);
            await LoadAsync();
        }

        private async void OnManageThresholds(object? sender, EventArgs e)
        {
            using var dlg = new LowStockThresholdDialog();
            if (dlg.ShowDialog(this) == DialogResult.OK || dlg.HasSavedChanges)
                await LoadAsync();
        }
    }
}

