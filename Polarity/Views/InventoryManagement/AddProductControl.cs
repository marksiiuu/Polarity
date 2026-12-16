using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.Services;
using Polarity.Ui;

namespace Polarity
{
    public partial class AddProductControl : UserControl
    {
        private readonly InventoryApiService _inventoryApi;
        private readonly CatalogApiService _catalogApi = new();
        private readonly Action _onSaved;
        private readonly Action _onCancel;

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
        private byte[]? _imageBytes;
        private string? _imageContentType;
        private Button btnSave = new();

        private record CatItem(int? Id, string Name) { public override string ToString() => Name; }

        public AddProductControl(
            InventoryApiService inventoryApi,
            Action onSaved,
            Action onCancel)
        {
            InitializeComponent();

            _inventoryApi = inventoryApi;
            _onSaved = onSaved;
            _onCancel = onCancel;

            BuildForm();
            _ = LoadCategoriesAsync();
        }

        private void BuildForm()
        {
            Dock = DockStyle.Fill;
            BackColor = navy;
            AutoScroll = true;

            Label title = new Label
            {
                Text = "Add New Product",
                Font = Theme.PageTitle,
                ForeColor = gold,
                Location = new Point(30, 22),
                AutoSize = true
            };

            Label subtitle = new Label
            {
                Text = "Enter product details, pricing, category, image, and initial stock.",
                Font = Theme.Body,
                ForeColor = muted,
                Location = new Point(32, 62),
                AutoSize = true
            };

            Controls.Add(title);
            Controls.Add(subtitle);

            // Left column: core fields
            AddField("Product Code / SKU (Auto)", txtProductCode, 32, 110);
            txtProductCode.ReadOnly = true;
            txtProductCode.TabStop = false;
            txtProductCode.Text = "Auto-generated (PRD-XXXX)";
            AddField("Product Name *", txtProductName, 32, 185);
            AddField("Barcode (optional)", txtBarcode, 32, 260);

            cboCategory.DropDownStyle = ComboBoxStyle.DropDownList;
            cboCategory.Items.Add(new CatItem(null, "— None —"));
            cboCategory.SelectedIndex = 0;
            AddField("Category", cboCategory, 32, 335);

            // Middle column: pricing & stock
            ConfigureNumber(numCostPrice, 0m, 100000000m, 2);
            ConfigureNumber(numUnitPrice, 0.01m, 100000000m, 2);
            numUnitPrice.Value = 1000m;
            ConfigureNumber(numQuantity, 0m, 100000000m, 2);
            ConfigureNumber(numReorderLevel, 0m, 100000000m, 2);

            AddField("Cost Price (₱)", numCostPrice, 500, 110);
            AddField("Selling Unit Price (₱) *", numUnitPrice, 500, 185);
            AddField("Initial Quantity", numQuantity, 500, 260);
            AddField("Reorder Level", numReorderLevel, 500, 335);

            // Right column: product image
            var lblImg = new Label
            {
                Text = "Product Image (optional)",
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
            var btnPickImg = UiKit.Button("Choose Image…", ButtonKind.Secondary, 140, (_, _) => PickImage());
            btnPickImg.Location = new Point(176, 445);
            var btnClearImg = UiKit.Button("Clear", ButtonKind.Ghost, 90, (_, _) =>
            {
                _imageBytes = null;
                _imageContentType = null;
                picPreview.Image = null;
            });
            btnClearImg.Location = new Point(176, 492);

            Controls.Add(lblImg);
            Controls.Add(picPreview);
            Controls.Add(btnPickImg);
            Controls.Add(btnClearImg);

            btnSave = new Button
            {
                Text = "Save Product",
                Location = new Point(500, 445),
                Size = new Size(200, 44),
                BackColor = gold,
                ForeColor = navy,
                FlatStyle = FlatStyle.Flat,
                Font = Theme.BodyBold,
                Cursor = Cursors.Hand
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

        private void ConfigureNumber(NumericUpDown control, decimal minimum, decimal maximum, int decimalPlaces)
        {
            control.Minimum = minimum;
            control.Maximum = maximum;
            control.DecimalPlaces = decimalPlaces;
            control.Increment = 1m;
            control.ThousandsSeparator = true;
            UiKit.EnableEasyEdit(control);
        }

        private async Task LoadCategoriesAsync()
        {
            try
            {
                var cats = await _catalogApi.GetCategoriesAsync();
                cboCategory.Items.Clear();
                cboCategory.Items.Add(new CatItem(null, "— None —"));
                foreach (var c in cats)
                    cboCategory.Items.Add(new CatItem(c.CategoryId, c.CategoryName));
                cboCategory.SelectedIndex = 0;
            }
            catch
            {
                // non-fatal
            }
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
            _imageContentType = ext switch
            {
                ".png" => "image/png",
                ".gif" => "image/gif",
                ".bmp" => "image/bmp",
                _ => "image/jpeg"
            };
            _imageBytes = bytes;
            using var ms = new MemoryStream(bytes);
            picPreview.Image = Image.FromStream(ms);
        }

        private async void BtnSave_Click(object? sender, EventArgs e)
        {
            string productCode = "AUTO";
            string productName = txtProductName.Text.Trim();

            if (string.IsNullOrWhiteSpace(productName))
            {
                Dialogs.Warn(this, "Please enter the product name.", "Missing Information");
                return;
            }

            btnSave.Enabled = false;
            btnSave.Text = "Saving...";

            try
            {
                var catId = (cboCategory.SelectedItem as CatItem)?.Id;
                Product product = new Product
                {
                    ProductCode = string.IsNullOrWhiteSpace(productCode) ? "AUTO" : productCode,
                    ProductName = productName,
                    Barcode = string.IsNullOrWhiteSpace(txtBarcode.Text) ? null : txtBarcode.Text.Trim(),
                    CategoryId = catId,
                    CostPrice = numCostPrice.Value,
                    UnitPrice = numUnitPrice.Value,
                    IsActive = true
                };

                Product? savedProduct = await _inventoryApi.AddProductAsync(product);
                if (savedProduct == null || savedProduct.ProductId <= 0)
                    throw new Exception("Product was not returned by the API.");

                Inventory inventory = new Inventory
                {
                    ProductId = savedProduct.ProductId,
                    QuantityOnHand = numQuantity.Value,
                    ReorderLevel = numReorderLevel.Value,
                    LastUpdatedAt = DateTime.UtcNow
                };
                await _inventoryApi.AddInventoryAsync(inventory, Session.ActiveBranchId);

                if (_imageBytes != null && _imageContentType != null)
                    await _catalogApi.UploadProductImageAsync(savedProduct.ProductId, _imageBytes, _imageContentType);

                Dialogs.Info(this, $"Product successfully added!\nGenerated Code: {savedProduct.ProductCode}", "Polarity Inventory");
                _onSaved();
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Unable to save product.", ex, "Save Error");
            }
            finally
            {
                btnSave.Enabled = true;
                btnSave.Text = "Save Product";
            }
        }
    }
}
