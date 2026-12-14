
using System;
using System.Drawing;
using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity
{
    public partial class AddProductForm : Form
    {
        private readonly InventoryApiService _inventoryApi;

        private readonly Color navy = Color.FromArgb(8, 20, 38);
        private readonly Color cardColor = Color.FromArgb(17, 33, 53);
        private readonly Color gold = Color.FromArgb(214, 173, 88);
        private readonly Color white = Color.White;
        private readonly Color muted = Color.FromArgb(135, 160, 190);

        private TextBox txtProductCode = new();
        private TextBox txtProductName = new();
        private NumericUpDown numUnitPrice = new();
        private NumericUpDown numQuantity = new();
        private NumericUpDown numReorderLevel = new();
        private Button btnSave = new();

        public AddProductForm(InventoryApiService inventoryApi)
        {
            InitializeComponent();

            _inventoryApi = inventoryApi;

            BuildForm();
        }

        private void BuildForm()
        {
            Text = "Add Product - Polarity ERP";
            Size = new Size(520, 570);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = navy;
            ForeColor = white;

            Label title = new Label
            {
                Text = "Add New Product",
                Font = new Font("Segoe UI", 20, FontStyle.Bold),
                ForeColor = gold,
                Location = new Point(30, 25),
                AutoSize = true
            };

            Label subtitle = new Label
            {
                Text = "Enter product details and initial stock.",
                Font = new Font("Segoe UI", 9),
                ForeColor = muted,
                Location = new Point(33, 65),
                AutoSize = true
            };

            Controls.Add(title);
            Controls.Add(subtitle);

            AddField("Product Code / SKU", txtProductCode, 110);
            AddField("Product Name", txtProductName, 185);

            ConfigureNumber(numUnitPrice, 0.01m, 100000000m, 2);
            numUnitPrice.Value = 1000m;
            ConfigureNumber(numQuantity, 0, 100000000m, 2);
            ConfigureNumber(numReorderLevel, 0, 100000000m, 2);

            AddField("Unit Price (₱)", numUnitPrice, 260);
            AddField("Initial Quantity", numQuantity, 335);
            AddField("Reorder Level", numReorderLevel, 410);

            btnSave = new Button
            {
                Text = "Save Product",
                Location = new Point(30, 475),
                Size = new Size(210, 42),
                BackColor = gold,
                ForeColor = navy,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                Cursor = Cursors.Hand
            };

            btnSave.FlatAppearance.BorderSize = 0;
            btnSave.Click += BtnSave_Click;

            Button btnCancel = new Button
            {
                Text = "Cancel",
                Location = new Point(255, 475),
                Size = new Size(210, 42),
                BackColor = cardColor,
                ForeColor = white,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 10),
                DialogResult = DialogResult.Cancel
            };

            btnCancel.FlatAppearance.BorderColor = muted;

            Controls.Add(btnSave);
            Controls.Add(btnCancel);

            AcceptButton = btnSave;
            CancelButton = btnCancel;
        }

        private void AddField(string labelText, Control input, int top)
        {
            Label label = new Label
            {
                Text = labelText,
                Location = new Point(32, top),
                AutoSize = true,
                ForeColor = muted,
                Font = new Font("Segoe UI", 9)
            };

            input.Location = new Point(32, top + 23);
            input.Size = new Size(430, 30);
            input.Font = new Font("Segoe UI", 10);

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
                number.Width = 430;
            }

            Controls.Add(label);
            Controls.Add(input);
        }

        private void ConfigureNumber(
            NumericUpDown control,
            decimal minimum,
            decimal maximum,
            int decimalPlaces)
        {
            control.Minimum = minimum;
            control.Maximum = maximum;
            control.DecimalPlaces = decimalPlaces;
            control.Increment = 1m;
            control.ThousandsSeparator = true;
            Polarity.Ui.UiKit.EnableEasyEdit(control);
        }

        private async void BtnSave_Click(object? sender, EventArgs e)
        {
            string productCode = txtProductCode.Text.Trim();
            string productName = txtProductName.Text.Trim();

            if (string.IsNullOrWhiteSpace(productCode) ||
                string.IsNullOrWhiteSpace(productName))
            {
                MessageBox.Show(
                    "Please enter both the product code and product name.",
                    "Missing Information",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            btnSave.Enabled = false;
            btnSave.Text = "Saving...";

            try
            {
                Product product = new Product
                {
                    ProductCode = productCode,
                    ProductName = productName,
                    UnitPrice = numUnitPrice.Value,
                    IsActive = true
                };

                Product? savedProduct =
                    await _inventoryApi.AddProductAsync(product);

                if (savedProduct == null || savedProduct.ProductId <= 0)
                {
                    throw new Exception(
                        "The product was not returned by the API.");
                }

                Inventory inventory = new Inventory
                {
                    ProductId = savedProduct.ProductId,
                    QuantityOnHand = numQuantity.Value,
                    ReorderLevel = numReorderLevel.Value,
                    LastUpdatedAt = DateTime.UtcNow
                };

                await _inventoryApi.AddInventoryAsync(inventory);

                MessageBox.Show(
                    "Product successfully added!",
                    "Polarity Inventory",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);

                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Unable to save the product.\n\n" + ex.Message +
                    "\n\nIf the product was already created, check the " +
                    "Products table before trying again.",
                    "Save Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            finally
            {
                btnSave.Enabled = true;
                btnSave.Text = "Save Product";
            }
        }
    }
}