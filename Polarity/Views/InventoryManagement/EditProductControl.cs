using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.Services;
using Polarity.Ui;

namespace Polarity
{
    public partial class EditProductControl : UserControl
    {
        private readonly InventoryApiService _inventoryApi;
        private readonly CatalogApiService _catalogApi = new();
        private readonly Product _product;
        private readonly Action _onSaved;
        private readonly Action _onCancel;

        private Inventory? _inventory;
        private bool _inventoryLoaded = false;

        private readonly Color navy = Theme.Navy;
        private readonly Color cardColor = Theme.Input;
        private readonly Color gold = Theme.Gold;
        private readonly Color white = Theme.Text;
        private readonly Color muted = Theme.Muted;

        private TextBox txtProductCode = new();
        private TextBox txtProductName = new();
        private TextBox txtBarcode = new();
        private ComboBox cboCategory = new();

        private NumericUpDown numCostPrice = new();
        private NumericUpDown numUnitPrice = new();
        private NumericUpDown numQuantity = new();
        private NumericUpDown numReorderLevel = new();

        private PictureBox picPreview = new();
        private byte[]? _newImageBytes;
        private string? _newImageContentType;
        private bool _removeImage;

        private Button btnSave = new();

        private record CatItem(int? Id, string Name) { public override string ToString() => Name; }

        public EditProductControl(
            InventoryApiService inventoryApi,
            Product product,
            Action onSaved,
            Action onCancel)
        {
            InitializeComponent();

            _inventoryApi = inventoryApi;
            _product = product;
            _onSaved = onSaved;
            _onCancel = onCancel;

            BuildForm();
            _ = LoadDetailsAsync();
        }

        private void BuildForm()
        {
            Dock = DockStyle.Fill;
            BackColor = navy;
            AutoScroll = true;

            Label title = new Label
            {
                Text = "Edit Product",
                Font = Theme.PageTitle,
                ForeColor = gold,
                Location = new Point(30, 22),
                AutoSize = true
            };

            Label subtitle = new Label
            {
                Text = "Update product information, pricing, category, image, and stock levels.",
                Font = Theme.Body,
                ForeColor = muted,
                Location = new Point(32, 62),
                AutoSize = true
            };

            Controls.Add(title);
            Controls.Add(subtitle);

            AddField("Product Code / SKU (Auto)", txtProductCode, 32, 110);
            txtProductCode.ReadOnly = true;
            txtProductCode.TabStop = false;
            AddField("Product Name *", txtProductName, 32, 185);
            AddField("Barcode (optional)", txtBarcode, 32, 260);

            cboCategory.DropDownStyle = ComboBoxStyle.DropDownList;
            cboCategory.Items.Add(new CatItem(null, "— None —"));
            cboCategory.SelectedIndex = 0;
            AddField("Category", cboCategory, 32, 335);

            ConfigureNumber(numCostPrice, 0m);
            ConfigureNumber(numUnitPrice, 0.01m);
            ConfigureNumber(numQuantity, 0m);
            ConfigureNumber(numReorderLevel, 0m);

            AddField("Cost Price (₱)", numCostPrice, 500, 110);
            AddField("Selling Unit Price (₱) *", numUnitPrice, 500, 185);
            AddField("Quantity on Hand", numQuantity, 500, 260);
            AddField("Reorder Level", numReorderLevel, 500, 335);

            txtProductCode.Text = _product.ProductCode;
            txtProductName.Text = _product.ProductName;
            txtBarcode.Text = _product.Barcode ?? "";
            numCostPrice.Value = Math.Max(numCostPrice.Minimum, Math.Min(numCostPrice.Maximum, _product.CostPrice));
            numUnitPrice.Value = Math.Max(numUnitPrice.Minimum, Math.Min(numUnitPrice.Maximum, _product.UnitPrice));

            var lblImg = new Label
            {
                Text = "Product Image",
                Location = new Point(32, 415),
                AutoSize = true,
                ForeColor = muted,
                Font = Theme.Small
            };
            picPreview = new PictureBox
            {
                Location = new Point(32, 438),
                Size = new Size(130, 130),
                BackColor = cardColor,
                BorderStyle = BorderStyle.FixedSingle,
                SizeMode = PictureBoxSizeMode.Zoom
            };
            var btnPickImg = UiKit.Button("Change Image…", ButtonKind.Secondary, 140, (_, _) => PickImage());
            btnPickImg.Location = new Point(176, 445);
            var btnClearImg = UiKit.Button("Remove", ButtonKind.Ghost, 90, (_, _) =>
            {
                _newImageBytes = null;
                _newImageContentType = null;
                _removeImage = true;
                picPreview.Image = null;
            });
            btnClearImg.Location = new Point(176, 492);

            Controls.Add(lblImg);
            Controls.Add(picPreview);
            Controls.Add(btnPickImg);
            Controls.Add(btnClearImg);

            btnSave = new Button
            {
                Text = "Loading Stock...",
                Location = new Point(500, 445),
                Size = new Size(200, 44),
                BackColor = gold,
                ForeColor = navy,
                FlatStyle = FlatStyle.Flat,
                Font = Theme.BodyBold,
                Cursor = Cursors.Hand,
                Enabled = false
            };
            btnSave.FlatAppearance.BorderSize = 0;
            btnSave.Click += BtnSave_Click;

            Button btnCancel = new Button
            {
                Text = "Cancel",
                Location = new Point(718, 445),
                Size = new Size(160, 44),
                BackColor = cardColor,
                ForeColor = white,
                FlatStyle = FlatStyle.Flat,
                Font = Theme.Body,
                Cursor = Cursors.Hand
            };
            btnCancel.FlatAppearance.BorderColor = Theme.Border;
            btnCancel.Click += (_, _) => _onCancel();

            Controls.Add(btnSave);
            Controls.Add(btnCancel);
        }

        private void AddField(string labelText, Control input, int left, int top)
        {
            Label label = new Label
            {
                Text = labelText,
                Location = new Point(left, top),
                AutoSize = true,
                ForeColor = muted,
                Font = Theme.Small
            };

            input.Location = new Point(left, top + 22);
            input.Size = new Size(420, 30);
            input.Font = Theme.Body;

            if (input is TextBox textBox)
            {
                textBox.BackColor = cardColor;
                textBox.ForeColor = white;
                textBox.BorderStyle = BorderStyle.FixedSingle;
            }
            else if (input is NumericUpDown number)
            {
                number.BackColor = cardColor;
                number.ForeColor = white;
                number.BorderStyle = BorderStyle.FixedSingle;
                number.Width = 420;
            }
            else if (input is ComboBox combo)
            {
                combo.BackColor = cardColor;
                combo.ForeColor = white;
                combo.FlatStyle = FlatStyle.Flat;
                combo.Width = 420;
            }

            Controls.Add(label);
            Controls.Add(input);
        }

        private void ConfigureNumber(NumericUpDown control, decimal minimum)
        {
            control.Minimum = minimum;
            control.Maximum = 100000000m;
            control.DecimalPlaces = 2;
            control.Increment = 1m;
            control.ThousandsSeparator = true;
            UiKit.EnableEasyEdit(control);
        }

        private void PickImage()
        {
            using var ofd = new OpenFileDialog
            {
                Title = "Select Product Image",
                Filter = "Image Files (*.jpg;*.jpeg;*.png;*.gif;*.bmp)|*.jpg;*.jpeg;*.png;*.gif;*.bmp"
            };
            if (ofd.ShowDialog(this) != DialogResult.OK) return;

            var bytes = File.ReadAllBytes(ofd.FileName);
            if (bytes.Length > 2 * 1024 * 1024)
            {
                Dialogs.Warn(this, "Image must be 2 MB or smaller.");
                return;
            }

            string ext = Path.GetExtension(ofd.FileName).ToLowerInvariant();
            _newImageContentType = ext switch
            {
                ".png" => "image/png",
                ".gif" => "image/gif",
                ".bmp" => "image/bmp",
                _ => "image/jpeg"
            };
            _newImageBytes = bytes;
            _removeImage = false;
            using var ms = new MemoryStream(bytes);
            picPreview.Image = Image.FromStream(ms);
        }

        private async Task LoadDetailsAsync()
        {
            try
            {
                var invTask = _inventoryApi.GetInventoryAsync(Session.ActiveBranchId);
                var catTask = _catalogApi.GetCategoriesAsync();
                await Task.WhenAll(invTask, catTask);

                cboCategory.Items.Clear();
                cboCategory.Items.Add(new CatItem(null, "— None —"));
                int selectedIdx = 0;
                foreach (var c in catTask.Result)
                {
                    cboCategory.Items.Add(new CatItem(c.CategoryId, c.CategoryName));
                    if (_product.CategoryId == c.CategoryId)
                        selectedIdx = cboCategory.Items.Count - 1;
                }
                cboCategory.SelectedIndex = selectedIdx;

                _inventory = invTask.Result.FirstOrDefault(x => x.ProductId == _product.ProductId);

                if (_inventory != null)
                {
                    numQuantity.Value = Math.Max(numQuantity.Minimum, Math.Min(numQuantity.Maximum, _inventory.QuantityOnHand));
                    numReorderLevel.Value = Math.Max(numReorderLevel.Minimum, Math.Min(numReorderLevel.Maximum, _inventory.ReorderLevel));
                }
                else
                {
                    numQuantity.Value = 0;
                    numReorderLevel.Value = 0;
                }

                if (_product.HasImage)
                {
                    var imgBytes = await _catalogApi.GetProductImageAsync(_product.ProductId);
                    if (imgBytes != null && imgBytes.Length > 0)
                    {
                        using var ms = new MemoryStream(imgBytes);
                        picPreview.Image = Image.FromStream(ms);
                    }
                }

                _inventoryLoaded = true;
                btnSave.Enabled = true;
                btnSave.Text = "Save Changes";
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Unable to load inventory information.", ex, "Inventory Loading Error");
                btnSave.Enabled = false;
                btnSave.Text = "Stock Not Loaded";
            }
        }

        private async void BtnSave_Click(object? sender, EventArgs e)
        {
            if (!_inventoryLoaded)
            {
                Dialogs.Warn(this, "Please wait for stock information to load.");
                return;
            }

            string code = txtProductCode.Text.Trim();
            string name = txtProductName.Text.Trim();

            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
            {
                Dialogs.Warn(this, "Please complete the product code and name.", "Missing Information");
                return;
            }

            btnSave.Enabled = false;
            btnSave.Text = "Updating...";

            try
            {
                _product.ProductCode = code;
                _product.ProductName = name;
                _product.Barcode = string.IsNullOrWhiteSpace(txtBarcode.Text) ? null : txtBarcode.Text.Trim();
                _product.CategoryId = (cboCategory.SelectedItem as CatItem)?.Id;
                _product.CostPrice = numCostPrice.Value;
                _product.UnitPrice = numUnitPrice.Value;

                await _inventoryApi.UpdateProductAsync(_product.ProductId, _product);

                if (_inventory != null)
                {
                    _inventory.QuantityOnHand = numQuantity.Value;
                    _inventory.ReorderLevel = numReorderLevel.Value;
                    await _inventoryApi.UpdateInventoryAsync(_product.ProductId, _inventory, Session.ActiveBranchId);
                }
                else
                {
                    Inventory newInventory = new Inventory
                    {
                        ProductId = _product.ProductId,
                        QuantityOnHand = numQuantity.Value,
                        ReorderLevel = numReorderLevel.Value,
                        LastUpdatedAt = DateTime.UtcNow
                    };
                    await _inventoryApi.AddInventoryAsync(newInventory, Session.ActiveBranchId);
                }

                if (_newImageBytes != null && _newImageContentType != null)
                    await _catalogApi.UploadProductImageAsync(_product.ProductId, _newImageBytes, _newImageContentType);
                else if (_removeImage)
                    await _catalogApi.RemoveProductImageAsync(_product.ProductId);

                Dialogs.Info(this, "Product and inventory successfully updated!", "Polarity Inventory");
                _onSaved();
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Unable to update product or inventory.", ex, "Update Error");
            }
            finally
            {
                btnSave.Enabled = true;
                btnSave.Text = "Save Changes";
            }
        }
    }
}
