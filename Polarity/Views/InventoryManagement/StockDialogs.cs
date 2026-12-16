using System.Drawing;
using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    [System.ComponentModel.DesignerCategory("Code")]
    public class StockAdjustDialog : DialogBase
    {
        private readonly CatalogApiService _catalog = new();
        private readonly Product _product;
        private readonly decimal _currentQty;
        private readonly decimal _currentReorder;
        private readonly RadioButton _rbAdd;
        private readonly RadioButton _rbRemove;
        private readonly RadioButton _rbThresholdOnly;
        private readonly NumericUpDown _numQty;
        private readonly NumericUpDown _numReorder;
        private readonly TextBox _txtReason;
        private readonly Button _btnSave;

        public StockAdjustDialog(Product product, decimal currentQty, decimal currentReorder = 0m)
            : base($"Adjust Stock & Threshold — {product.ProductName}", 500, 420)
        {
            _product = product;
            _currentQty = currentQty;
            _currentReorder = currentReorder;

            var lblCurrent = UiKit.Label($"On Hand: {currentQty:0.##}   •   Current Threshold: {currentReorder:0.##}   •   SKU: {product.ProductCode}", 9.5f, Theme.Muted);
            lblCurrent.Location = new Point(22, 6);

            _rbAdd = new RadioButton { Text = "Stock In (+)", Checked = true, ForeColor = Theme.Success, Font = Theme.BodyBold, AutoSize = true, Location = new Point(22, 38) };
            _rbRemove = new RadioButton { Text = "Stock Out (-)", ForeColor = Theme.Danger, Font = Theme.BodyBold, AutoSize = true, Location = new Point(145, 38) };
            _rbThresholdOnly = new RadioButton { Text = "Threshold Only", ForeColor = Theme.Gold, Font = Theme.BodyBold, AutoSize = true, Location = new Point(275, 38) };

            _numQty = UiKit.Number(0m, 1_000_000m, 2, 200);
            _numQty.Value = 1;
            var fQty = UiKit.Field("Quantity Change", _numQty, 200);
            fQty.Location = new Point(22, 72);

            _numReorder = UiKit.Number(0m, 1_000_000m, 2, 200);
            _numReorder.Value = Math.Clamp(currentReorder, 0m, 1_000_000m);
            var fReorder = UiKit.Field("Low Stock Threshold (Reorder Level)", _numReorder, 220);
            fReorder.Location = new Point(236, 72);

            void SyncQtyMode()
            {
                bool threshOnly = _rbThresholdOnly.Checked;
                _numQty.Enabled = !threshOnly;
                if (threshOnly) _numQty.Value = 0m;
                else if (_numQty.Value == 0m) _numQty.Value = 1m;
            }
            _rbAdd.CheckedChanged += (_, _) => SyncQtyMode();
            _rbRemove.CheckedChanged += (_, _) => SyncQtyMode();
            _rbThresholdOnly.CheckedChanged += (_, _) => SyncQtyMode();

            _txtReason = UiKit.TextBox("e.g. Physical count correction, low stock threshold update", 435);
            var fReason = UiKit.Field("Reason (required)", _txtReason, 435);
            fReason.Location = new Point(22, 148);

            Body.Controls.Add(lblCurrent);
            Body.Controls.Add(_rbAdd);
            Body.Controls.Add(_rbRemove);
            Body.Controls.Add(_rbThresholdOnly);
            Body.Controls.Add(fQty);
            Body.Controls.Add(fReorder);
            Body.Controls.Add(fReason);

            _btnSave = AddFooterButton("Apply Adjustment", ButtonKind.Primary, OnSave, 160);
            AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);
        }

        private async void OnSave(object? sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_txtReason.Text))
            {
                Dialogs.Warn(this, "Please enter a reason for this stock / threshold adjustment.");
                return;
            }

            if (!UiKit.TryCommitNumber(_numReorder, "Low Stock Threshold", out decimal reorder, this))
                return;

            decimal delta = 0m;
            if (!_rbThresholdOnly.Checked)
            {
                if (!UiKit.TryCommitNumber(_numQty, "Quantity", out decimal qty, this))
                    return;
                if (qty <= 0m)
                {
                    Dialogs.Warn(this, "Quantity must be greater than 0, or choose 'Threshold Only'.");
                    return;
                }
                if (_rbRemove.Checked && _currentQty <= 0m)
                {
                    Dialogs.Warn(this, $"Cannot remove stock for '{_product.ProductName}' because current stock on hand is 0.");
                    return;
                }
                delta = _rbAdd.Checked ? qty : -qty;
                if (_currentQty + delta < 0m)
                {
                    Dialogs.Warn(this, $"Cannot remove {qty:0.##} unit(s) of '{_product.ProductName}'; only {_currentQty:0.##} on hand.");
                    return;
                }
            }
            else if (reorder == _currentReorder)
            {
                Dialogs.Warn(this, "Change the Low Stock Threshold value or choose Stock In / Stock Out.");
                return;
            }

            _btnSave.Enabled = false;
            try
            {
                decimal? updatedReorder = reorder != _currentReorder || _rbThresholdOnly.Checked ? reorder : null;
                await _catalog.AdjustStockAsync(_product.ProductId, delta, _txtReason.Text.Trim(), Session.ActiveBranchId, updatedReorder);
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Unable to adjust stock or threshold.", ex);
            }
            finally
            {
                _btnSave.Enabled = true;
            }
        }
    }

    [System.ComponentModel.DesignerCategory("Code")]
    public class CategoryManagerDialog : DialogBase
    {
        private readonly CatalogApiService _catalog = new();
        private readonly DataGridView _grid;
        private readonly TextBox _txtName;
        private readonly TextBox _txtDesc;

        public CategoryManagerDialog() : base("Product Categories", 600, 460)
        {
            var top = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 72, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
            _txtName = UiKit.TextBox("Category name", 190);
            _txtDesc = UiKit.TextBox("Description (optional)", 220);
            var btnAdd = UiKit.Button("+ Add", ButtonKind.Primary, 95, OnAdd);
            btnAdd.Margin = new Padding(4, 22, 0, 0);

            top.Controls.Add(UiKit.Field("Name", _txtName, 190));
            top.Controls.Add(UiKit.Field("Description", _txtDesc, 220));
            top.Controls.Add(btnAdd);

            _grid = UiKit.Grid();
            _grid.Columns.Add("Id", "ID");
            _grid.Columns.Add("Name", "Category");
            _grid.Columns.Add("Desc", "Description");
            _grid.Columns["Id"]!.Visible = false;

            Body.Controls.Add(_grid);
            Body.Controls.Add(top);

            AddFooterButton("Close", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.OK);
            Load += async (_, _) => await ReloadAsync();
        }

        private async Task ReloadAsync()
        {
            try
            {
                var cats = await _catalog.GetCategoriesAsync();
                _grid.Rows.Clear();
                foreach (var c in cats)
                    _grid.Rows.Add(c.CategoryId, c.CategoryName, c.Description ?? "");
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Unable to load categories.", ex);
            }
        }

        private async void OnAdd(object? sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_txtName.Text))
            {
                Dialogs.Warn(this, "Category name is required.");
                return;
            }
            try
            {
                await _catalog.AddCategoryAsync(_txtName.Text.Trim(), _txtDesc.Text.Trim());
                _txtName.Clear();
                _txtDesc.Clear();
                await ReloadAsync();
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Unable to add category.", ex);
            }
        }
    }

    [System.ComponentModel.DesignerCategory("Code")]
    public class StockHistoryDialog : DialogBase
    {
        private readonly CatalogApiService _catalog = new();
        private readonly DataGridView _grid;

        public StockHistoryDialog(int? productId = null, string? productName = null)
            : base(productName == null ? "Stock Movement History" : $"Stock History — {productName}", 860, 520)
        {
            _grid = UiKit.Grid();
            _grid.Columns.Add("Date", "Date");
            _grid.Columns.Add("Code", "SKU");
            _grid.Columns.Add("Product", "Product");
            _grid.Columns.Add("Type", "Type");
            _grid.Columns.Add("Qty", "Change");
            _grid.Columns.Add("After", "After");
            _grid.Columns.Add("Ref", "Reference");
            _grid.Columns.Add("Notes", "Notes");
            _grid.Columns.Add("By", "By");
            Body.Controls.Add(_grid);

            AddFooterButton("Close", ButtonKind.Secondary, (_, _) => Close());
            Load += async (_, _) =>
            {
                try
                {
                    var rows = await _catalog.GetMovementsAsync(productId, branchId: Session.ActiveBranchId);
                    _grid.Rows.Clear();
                    foreach (var r in rows)
                    {
                        _grid.Rows.Add(
                            r.MovementDate.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                            r.ProductCode,
                            r.ProductName,
                            r.MovementType,
                            r.Quantity.ToString("+0.##;-0.##;0"),
                            r.QuantityAfter.ToString("0.##"),
                            r.ReferenceNumber ?? "—",
                            r.Notes ?? "",
                            r.PerformedBy ?? "");
                    }
                }
                catch (Exception ex)
                {
                    Dialogs.Error(this, "Unable to load stock movements.", ex);
                }
            };
        }
    }
}

