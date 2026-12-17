using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    /// <summary>
    /// Dedicated dialog in Inventory Management for viewing and configuring per-product
    /// and bulk Low Stock Threshold (reorder level) rules per branch or globally.
    /// </summary>
    [System.ComponentModel.DesignerCategory("Code")]
    public sealed class LowStockThresholdDialog : DialogBase
    {
        private readonly InventoryApiService _invApi = new();
        private readonly Label _lblScope;
        private readonly TextBox _txtSearch;
        private readonly NumericUpDown _numDefaultThreshold;
        private readonly CheckBox _chkOnlyZero;
        private readonly Button _btnApplyDefault;
        private readonly Button _btnSave;
        private readonly DataGridView _grid;
        private readonly List<ThresholdRowState> _rows = new();
        private decimal _loadedDefaultThreshold = 10m;

        public bool HasSavedChanges { get; private set; }

        public LowStockThresholdDialog()
            : base("Low Stock Threshold Settings", 880, 600)
        {
            bool canEdit = Session.IsAdminOrAbove;

            _lblScope = new Label
            {
                Dock = DockStyle.Top,
                Height = 28,
                Font = Theme.Font(9.2f, FontStyle.Bold),
                ForeColor = Theme.Gold,
                BackColor = Theme.CardAlt,
                Padding = new Padding(10, 0, 10, 0),
                TextAlign = ContentAlignment.MiddleLeft,
                UseMnemonic = false,
                Text = GetScopeBannerText()
            };

            var toolbar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                WrapContents = true,
                BackColor = Theme.Navy,
                Padding = new Padding(0, 10, 0, 10),
                Margin = Padding.Empty
            };

            _txtSearch = UiKit.SearchBox("Search product code or name...", 230);
            _txtSearch.TextChanged += (_, _) => RenderRows();

            _numDefaultThreshold = UiKit.Number(0m, 1_000_000m, 2, 105, 10m);
            _numDefaultThreshold.Enabled = canEdit;

            _chkOnlyZero = new CheckBox
            {
                Text = "Only when 0",
                AutoSize = true,
                Checked = false,
                Enabled = canEdit,
                ForeColor = Theme.Muted,
                BackColor = Theme.Navy,
                Font = Theme.Font(9f),
                Margin = new Padding(0, 7, 12, 0)
            };

            _btnApplyDefault = UiKit.Button("Apply to All", ButtonKind.Secondary, 115, OnApplyDefaultAsync);
            _btnApplyDefault.Enabled = canEdit;

            toolbar.Controls.Add(_txtSearch);
            toolbar.Controls.Add(UiKit.FilterLabel("Default:", _numDefaultThreshold));
            toolbar.Controls.Add(_numDefaultThreshold);
            toolbar.Controls.Add(_chkOnlyZero);
            toolbar.Controls.Add(_btnApplyDefault);

            _grid = UiKit.Grid();
            _grid.ReadOnly = !canEdit;
            _grid.EditMode = canEdit ? DataGridViewEditMode.EditOnEnter : DataGridViewEditMode.EditProgrammatically;
            _grid.DataError += (_, ev) => ev.ThrowException = false;
            _grid.EditingControlShowing += OnGridEditingControlShowing;
            _grid.CellEndEdit += OnGridCellEndEdit;

            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "ProductId",
                Visible = false,
                ReadOnly = true
            });
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "ProductCode",
                HeaderText = "SKU",
                FillWeight = 16,
                ReadOnly = true
            });
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "ProductName",
                HeaderText = "Product",
                FillWeight = 34,
                ReadOnly = true
            });
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "QuantityOnHand",
                HeaderText = "On Hand",
                FillWeight = 14,
                ReadOnly = true,
                DefaultCellStyle = new DataGridViewCellStyle { Alignment = DataGridViewContentAlignment.MiddleRight }
            });
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "ReorderLevel",
                HeaderText = canEdit ? "Low Stock Threshold (Edit)" : "Low Stock Threshold",
                FillWeight = 20,
                ReadOnly = !canEdit,
                DefaultCellStyle = new DataGridViewCellStyle
                {
                    Alignment = DataGridViewContentAlignment.MiddleRight,
                    BackColor = canEdit ? Theme.Input : Theme.Card,
                    ForeColor = canEdit ? Theme.Gold : Theme.Text
                }
            });
            _grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = "Status",
                HeaderText = "Stock Status",
                FillWeight = 16,
                ReadOnly = true
            });
            UiKit.ColorStatusColumn(_grid, "Status");

            Body.Controls.Add(_grid);
            Body.Controls.Add(toolbar);
            Body.Controls.Add(_lblScope);

            _btnSave = AddFooterButton("Save Thresholds", ButtonKind.Primary, OnSaveAsync, 150);
            _btnSave.Enabled = canEdit;
            AddFooterButton("Close", ButtonKind.Secondary, (_, _) =>
            {
                DialogResult = HasSavedChanges ? DialogResult.OK : DialogResult.Cancel;
                Close();
            }, 105);

            Load += async (_, _) => await LoadDataAsync();
        }

        private static string GetScopeBannerText()
        {
            string scope = Session.ActiveBranchId.HasValue
                ? $"Branch Scope: {Session.ActiveBranchName ?? $"Branch #{Session.ActiveBranchId.Value}"}"
                : "Global Scope: All Branches (Consolidated)";
            string perm = Session.IsAdminOrAbove
                ? "Editable (Administrator)"
                : "Read-only (Administrator role required to edit bulk thresholds)";
            return $"{scope}   •   {perm}";
        }

        private async Task LoadDataAsync()
        {
            try
            {
                var productsTask = _invApi.GetProductsAsync();
                var inventoryTask = _invApi.GetInventoryAsync(Session.ActiveBranchId);
                var defaultThreshTask = _invApi.GetDefaultThresholdAsync(Session.ActiveBranchId);
                await Task.WhenAll(productsTask, inventoryTask, defaultThreshTask);

                _lblScope.Text = GetScopeBannerText();
                var invMap = inventoryTask.Result
                    .GroupBy(i => i.ProductId)
                    .ToDictionary(g => g.Key, g => g.First());

                _rows.Clear();
                foreach (var p in productsTask.Result.Where(p => p.IsActive).OrderBy(p => p.ProductCode))
                {
                    invMap.TryGetValue(p.ProductId, out var inv);
                    decimal level = inv?.ReorderLevel ?? 0m;
                    _rows.Add(new ThresholdRowState
                    {
                        ProductId = p.ProductId,
                        ProductCode = p.ProductCode,
                        ProductName = p.ProductName,
                        QuantityOnHand = inv?.QuantityOnHand ?? 0m,
                        OriginalReorderLevel = level,
                        CurrentReorderLevel = level
                    });
                }

                decimal clampedDefault = Math.Clamp(
                    decimal.Round(defaultThreshTask.Result, 2),
                    _numDefaultThreshold.Minimum,
                    _numDefaultThreshold.Maximum);
                _loadedDefaultThreshold = clampedDefault;
                _numDefaultThreshold.Value = clampedDefault;

                RenderRows();
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Unable to load low stock thresholds.", ex);
            }
        }

        private void RenderRows()
        {
            string q = (_txtSearch.Text ?? string.Empty).Trim();
            var filtered = string.IsNullOrWhiteSpace(q)
                ? _rows
                : _rows.Where(r =>
                    r.ProductCode.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    r.ProductName.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();

            _grid.Rows.Clear();
            foreach (var item in filtered)
            {
                _grid.Rows.Add(
                    item.ProductId,
                    item.ProductCode,
                    item.ProductName,
                    item.QuantityOnHand.ToString("N2"),
                    item.CurrentReorderLevel.ToString("0.##"),
                    ComputeStockStatus(item.QuantityOnHand, item.CurrentReorderLevel));
            }
        }

        private static string ComputeStockStatus(decimal qtyOnHand, decimal reorderLevel)
        {
            if (qtyOnHand <= 0m) return "Out of Stock";
            if (reorderLevel > 0m && qtyOnHand <= reorderLevel) return "Low Stock";
            return "In Stock";
        }

        private void OnGridEditingControlShowing(object? sender, DataGridViewEditingControlShowingEventArgs e)
        {
            if (_grid.CurrentCell?.OwningColumn?.Name != "ReorderLevel") return;
            if (e.Control is TextBox tb)
            {
                tb.KeyPress -= ThresholdNumericKeyPress;
                tb.KeyPress += ThresholdNumericKeyPress;
            }
        }

        private static void ThresholdNumericKeyPress(object? sender, KeyPressEventArgs e)
        {
            if (char.IsControl(e.KeyChar) || char.IsDigit(e.KeyChar)) return;
            if (e.KeyChar == '.' && sender is TextBox tb && !tb.Text.Contains('.')) return;
            e.Handled = true;
        }

        private void OnGridCellEndEdit(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            if (_grid.Columns[e.ColumnIndex].Name != "ReorderLevel") return;

            var row = _grid.Rows[e.RowIndex];
            if (row.Cells["ProductId"].Value == null) return;
            int productId = Convert.ToInt32(row.Cells["ProductId"].Value);
            var state = _rows.FirstOrDefault(r => r.ProductId == productId);
            if (state == null) return;

            string raw = (row.Cells["ReorderLevel"].Value?.ToString() ?? string.Empty).Replace(",", "").Trim();
            if (!decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal parsed)
                && !decimal.TryParse(raw, NumberStyles.Number, CultureInfo.CurrentCulture, out parsed))
            {
                Dialogs.Warn(this, "Low stock threshold must be a valid number (0 or greater).");
                row.Cells["ReorderLevel"].Value = state.CurrentReorderLevel.ToString("0.##");
                return;
            }

            if (parsed < 0m || parsed > 1_000_000m)
            {
                Dialogs.Warn(this, "Low stock threshold must be between 0 and 1,000,000.");
                row.Cells["ReorderLevel"].Value = state.CurrentReorderLevel.ToString("0.##");
                return;
            }

            state.CurrentReorderLevel = decimal.Round(parsed, 2);
            row.Cells["ReorderLevel"].Value = state.CurrentReorderLevel.ToString("0.##");
            row.Cells["Status"].Value = ComputeStockStatus(state.QuantityOnHand, state.CurrentReorderLevel);
        }

        private async void OnApplyDefaultAsync(object? sender, EventArgs e)
        {
            if (!Session.IsAdminOrAbove)
            {
                Dialogs.Warn(this, "Only administrators can modify low stock thresholds.");
                return;
            }
            if (!UiKit.TryCommitNumber(_numDefaultThreshold, "Default Threshold", out decimal defaultVal, this))
                return;

            string targetScope = Session.ActiveBranchId.HasValue
                ? (Session.ActiveBranchName ?? $"Branch #{Session.ActiveBranchId.Value}")
                : "All Branches (Global)";
            string modeNote = _chkOnlyZero.Checked
                ? "only to products whose threshold is currently 0"
                : "to ALL active products";

            if (!Dialogs.Confirm(
                this,
                $"Apply a low stock threshold of {defaultVal:0.##} {modeNote} for {targetScope}?",
                "Confirm Bulk Threshold Update"))
                return;

            _btnApplyDefault.Enabled = false;
            _btnSave.Enabled = false;
            try
            {
                await _invApi.SaveThresholdsAsync(new BulkThresholdUpdateRequest
                {
                    BranchId = Session.ActiveBranchId,
                    ApplyToAllValue = decimal.Round(defaultVal, 2),
                    OnlyWhenZero = _chkOnlyZero.Checked
                }, Session.ActiveBranchId);
                _loadedDefaultThreshold = decimal.Round(defaultVal, 2);
                HasSavedChanges = true;
                Dialogs.Info(this, $"Updated low stock thresholds to {defaultVal:0.##} ({modeNote}).", "Thresholds Updated");
                await LoadDataAsync();
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Could not update default thresholds.", ex);
            }
            finally
            {
                _btnApplyDefault.Enabled = Session.IsAdminOrAbove;
                _btnSave.Enabled = Session.IsAdminOrAbove;
            }
        }

        private async void OnSaveAsync(object? sender, EventArgs e)
        {
            if (!Session.IsAdminOrAbove)
            {
                Dialogs.Warn(this, "Only administrators can modify low stock thresholds.");
                return;
            }

            if (_grid.IsCurrentCellInEditMode)
                _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            _grid.EndEdit();

            var changed = _rows
                .Where(r => r.CurrentReorderLevel != r.OriginalReorderLevel)
                .Select(r => new ProductThresholdItemDto
                {
                    ProductId = r.ProductId,
                    ReorderLevel = r.CurrentReorderLevel
                })
                .ToList();

            if (changed.Count == 0)
            {
                if (!UiKit.TryCommitNumber(_numDefaultThreshold, "Default Threshold", out decimal editedDefault, this))
                    return;
                if (editedDefault != _loadedDefaultThreshold)
                {
                    OnApplyDefaultAsync(sender, e);
                    return;
                }
                Dialogs.Info(this, "No low stock threshold changes detected.", "Up to Date");
                return;
            }

            _btnApplyDefault.Enabled = false;
            _btnSave.Enabled = false;
            try
            {
                await _invApi.SaveThresholdsAsync(new BulkThresholdUpdateRequest
                {
                    BranchId = Session.ActiveBranchId,
                    Items = changed
                }, Session.ActiveBranchId);
                HasSavedChanges = true;
                Dialogs.Info(this, $"Saved low stock threshold changes for {changed.Count} product(s).", "Thresholds Saved");
                await LoadDataAsync();
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Could not save threshold changes.", ex);
            }
            finally
            {
                _btnApplyDefault.Enabled = Session.IsAdminOrAbove;
                _btnSave.Enabled = Session.IsAdminOrAbove;
            }
        }

        private sealed class ThresholdRowState
        {
            public int ProductId { get; init; }
            public string ProductCode { get; init; } = string.Empty;
            public string ProductName { get; init; } = string.Empty;
            public decimal QuantityOnHand { get; init; }
            public decimal OriginalReorderLevel { get; set; }
            public decimal CurrentReorderLevel { get; set; }
        }
    }
}

