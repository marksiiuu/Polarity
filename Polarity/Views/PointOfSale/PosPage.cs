using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    /// <summary>
    /// Full Point of Sale (POS) interface:
    ///   Left  (58%): Barcode scanner input, search, category filter, product grid with images &amp; stock badges.
    ///   Right (42%): Shopping cart, qty +/- controls, customer selector, discount, tax, payment method, change, Complete Sale.
    /// </summary>
    [System.ComponentModel.DesignerCategory("Code")]
    public class PosPage : PageBase
    {
        private readonly SalesApiService _salesApi = new();
        private readonly CatalogApiService _catalogApi = new();
        private readonly Action _onOpenHistory;

        private List<PosProductDto> _products = new();
        private List<ProductCategory> _categories = new();
        private List<Customer> _customers = new();
        private readonly Dictionary<int, Image> _imageCache = new();

        private readonly List<CartLine> _cart = new();
        private string _currentClientRef = Guid.NewGuid().ToString("N");

        private TextBox _txtBarcode = null!;
        private TextBox _txtSearch = null!;
        private ComboBox _cboCategory = null!;
        private FlowLayoutPanel _catalogFlow = null!;

        private ComboBox _cboCustomer = null!;
        private DataGridView _dgvCart = null!;
        private NumericUpDown _numDiscount = null!;
        private ComboBox _cboTaxClass = null!;
        private NumericUpDown _numTaxRate = null!;
        private CheckBox _chkVatInclusive = null!;
        private ComboBox _cboPayment = null!;
        private bool _tenantVatRegistered = true;
        private decimal _tenantVatRate = 12m;
        private TextBox _txtPayRef = null!;
        private NumericUpDown _numReceived = null!;

        private Label _lblSubtotal = null!;
        private Label _lblTax = null!;
        private Label _lblTotal = null!;
        private Label _lblChange = null!;
        private Button _btnComplete = null!;

        private sealed class CartLine
        {
            public PosProductDto Product { get; init; } = null!;
            public decimal Quantity { get; set; }
            public decimal LineTotal => Math.Round(Product.UnitPrice * Quantity, 2);
        }

        private record CatOpt(int? Id, string Name) { public override string ToString() => Name; }
        private record CustOpt(int? Id, string Name) { public override string ToString() => Name; }

        public PosPage(Action onOpenHistory)
            : base("Point of Sale (POS)", "Scan barcodes or select products to process customer sales.")
        {
            _onOpenHistory = onOpenHistory;

            AddActions(
                UiKit.Button("Sales History", ButtonKind.Secondary, 130, (_, _) => _onOpenHistory()),
                UiKit.Button("Clear Cart", ButtonKind.Danger, 110, (_, _) => ClearCart()),
                UiKit.Button("↻ Reload Catalogue", ButtonKind.Secondary, 145, async (_, _) => await LoadAsync())
            );

            BuildLayout();
        }

        private void BuildLayout()
        {
            var split = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = Theme.Navy
            };
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42));
            split.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            // ---- LEFT: Product Catalogue ----
            var left = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Navy, Padding = new Padding(0, 0, 14, 0) };

            var filterBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 46,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = Theme.Navy,
                Margin = Padding.Empty
            };

            _txtBarcode = UiKit.TextBox("Scan barcode / SKU + Enter…", 210);
            _txtBarcode.KeyDown += OnBarcodeKeyDown;

            _txtSearch = UiKit.SearchBox("Search products…", 200);
            _txtSearch.TextChanged += (_, _) => RenderCatalog();

            _cboCategory = UiKit.Combo(160);
            _cboCategory.SelectedIndexChanged += (_, _) => RenderCatalog();

            filterBar.Controls.Add(_txtBarcode);
            filterBar.Controls.Add(_txtSearch);
            filterBar.Controls.Add(_cboCategory);

            _catalogFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                BackColor = Theme.Navy,
                Padding = new Padding(0, 6, 0, 6)
            };

            left.Controls.Add(_catalogFlow);
            left.Controls.Add(filterBar);

            // ---- RIGHT: Cart & Checkout ----
            var right = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Card,
                Padding = new Padding(16)
            };

            var custRow = new Panel { Dock = DockStyle.Top, Height = 38, BackColor = Theme.Card };
            var lblCust = UiKit.Label("Customer:", 9.5f, Theme.Muted);
            lblCust.Location = new Point(0, 7);
            _cboCustomer = UiKit.Combo(260);
            int custLeft = Math.Max(98, lblCust.PreferredWidth + 12);
            _cboCustomer.Location = new Point(custLeft, 3);
            _cboCustomer.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            custRow.Controls.Add(lblCust);
            custRow.Controls.Add(_cboCustomer);
            custRow.Resize += (_, _) => _cboCustomer.Width = Math.Max(150, custRow.Width - custLeft - 4);

            _dgvCart = UiKit.Grid();
            _dgvCart.Columns.Add("ProductId", "ID");
            _dgvCart.Columns.Add("Name", "Item");
            _dgvCart.Columns.Add("Price", "Price");
            _dgvCart.Columns.Add("Qty", "Qty");
            _dgvCart.Columns.Add("Total", "Total");
            _dgvCart.Columns["ProductId"]!.Visible = false;
            _dgvCart.Columns["Name"]!.FillWeight = 130;
            _dgvCart.Columns["Price"]!.FillWeight = 65;
            _dgvCart.Columns["Qty"]!.FillWeight = 45;
            _dgvCart.Columns["Total"]!.FillWeight = 75;
            _dgvCart.Columns.Add(UiKit.GridButton("Minus", "−", 36));
            _dgvCart.Columns.Add(UiKit.GridButton("Plus", "+", 36));
            _dgvCart.Columns.Add(UiKit.GridButton("Remove", "✕", 36));
            _dgvCart.CellContentClick += OnCartClick;

            var checkout = BuildCheckoutPanel();
            checkout.Dock = DockStyle.Bottom;

            right.Controls.Add(_dgvCart);
            right.Controls.Add(custRow);
            right.Controls.Add(checkout);

            split.Controls.Add(left, 0, 0);
            split.Controls.Add(right, 1, 0);
            SetContent(split);
        }

        private Panel BuildCheckoutPanel()
        {
            var p = new Panel { Height = 336, BackColor = Theme.CardAlt, Padding = new Padding(16, 10, 16, 10) };

            _numDiscount = UiKit.Number(0, 10_000_000m, 2, 82);
            _numDiscount.ValueChanged += (_, _) => RecalculateTotals();

            _cboTaxClass = UiKit.Combo(104);
            _cboTaxClass.Items.AddRange(TaxClassifications.All);
            _cboTaxClass.SelectedIndex = 0;
            _cboTaxClass.SelectedIndexChanged += (_, _) => OnTaxClassChanged();

            _numTaxRate = UiKit.Number(0, 100m, 2, 72);
            _numTaxRate.Value = 12m;
            _numTaxRate.ValueChanged += (_, _) => RecalculateTotals();

            _chkVatInclusive = new CheckBox
            {
                Text = "Items Incl. VAT",
                Checked = true,
                AutoSize = true,
                ForeColor = Theme.Gold,
                BackColor = Color.Transparent,
                Font = Theme.Font(8.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _chkVatInclusive.CheckedChanged += (_, _) => RecalculateTotals();

            _cboPayment = UiKit.Combo(110);
            _cboPayment.Items.AddRange(PaymentMethods.All);
            _cboPayment.SelectedIndex = 0;
            _cboPayment.SelectedIndexChanged += (_, _) => OnPaymentMethodChanged();

            _txtPayRef = UiKit.TextBox("Ref # (optional)", 130);
            _txtPayRef.Visible = false;

            _numReceived = UiKit.Number(0, 100_000_000m, 2, 132);
            _numReceived.ValueChanged += (_, _) => RecalculateTotals();

            // Compute left column X from label widths so text never collides with inputs at 100%–150% DPI
            var lDisc = UiKit.Label("Discount (₱):", 9, Theme.Muted);
            var lTax = UiKit.Label("Tax (%):", 9, Theme.Muted);
            var lPay = UiKit.Label("Payment:", 9, Theme.Muted);
            var lRec = UiKit.Label("Received (₱):", 9, Theme.Muted);
            var lClass = UiKit.Label("Class:", 9, Theme.Muted);

            int xInput = Math.Max(124, 16 + Math.Max(Math.Max(lDisc.PreferredWidth, lRec.PreferredWidth), Math.Max(lTax.PreferredWidth, lPay.PreferredWidth)) + 14);

            // Row 1: Discount & Classification
            lDisc.Location = new Point(16, 14);
            _numDiscount.Location = new Point(xInput, 10);

            int xClassLbl = _numDiscount.Right + 12;
            lClass.Location = new Point(xClassLbl, 14);
            _cboTaxClass.Location = new Point(xClassLbl + Math.Max(46, lClass.PreferredWidth + 8), 10);

            // Row 2: Tax Rate & Inclusive Mode
            lTax.Location = new Point(16, 50);
            _numTaxRate.Location = new Point(xInput, 46);
            _chkVatInclusive.Location = new Point(_numTaxRate.Right + 12, 49);

            // Row 3: Payment Method & Ref
            lPay.Location = new Point(16, 86);
            _cboPayment.Location = new Point(xInput, 82);
            _txtPayRef.Location = new Point(_cboPayment.Right + 10, 82);

            // Row 4: Received Amount
            lRec.Location = new Point(16, 122);
            _numReceived.Location = new Point(xInput, 118);

            // Divider
            var sep = new Panel { Location = new Point(16, 154), Height = 1, Width = 360, BackColor = Theme.Border, Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top };

            // Summary totals
            _lblSubtotal = UiKit.Label("VATable Sales: ₱0.00", 9f, Theme.Muted);
            _lblSubtotal.Location = new Point(16, 162);
            _lblTax = UiKit.Label("VAT (12% Incl.): ₱0.00", 9f, Theme.Muted);
            _lblTax.Location = new Point(16, 182);

            _lblTotal = UiKit.Label("TOTAL: ₱0.00", 16, Theme.Gold, true);
            _lblTotal.Location = new Point(16, 206);

            _lblChange = UiKit.Label("Change: ₱0.00", 11, Theme.Success, true);
            _lblChange.Location = new Point(16, 238);

            _btnComplete = UiKit.Button("Complete Sale", ButtonKind.Primary, 360, OnCompleteSale);
            _btnComplete.Height = 44;
            _btnComplete.Font = Theme.Font(11, FontStyle.Bold);
            _btnComplete.Location = new Point(16, 276);
            _btnComplete.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            p.Resize += (_, _) =>
            {
                _btnComplete.Width = Math.Max(200, p.Width - 32);
                sep.Width = Math.Max(200, p.Width - 32);
            };

            p.Controls.AddRange(new Control[]
            {
                lDisc, _numDiscount, lClass, _cboTaxClass, lTax, _numTaxRate, _chkVatInclusive,
                lPay, _cboPayment, _txtPayRef, lRec, _numReceived, sep,
                _lblSubtotal, _lblTax, _lblTotal, _lblChange, _btnComplete
            });
            return p;
        }

        private void OnTaxClassChanged()
        {
            string cls = _cboTaxClass.SelectedItem?.ToString() ?? TaxClassifications.Vatable;
            bool taxable = _tenantVatRegistered && cls == TaxClassifications.Vatable;
            _numTaxRate.Enabled = taxable;
            _chkVatInclusive.Enabled = taxable;
            _numTaxRate.Value = taxable ? Math.Clamp(_tenantVatRate, 0m, 100m) : 0m;
            RecalculateTotals();
        }

        public override async Task LoadAsync()
        {
            ShowLoading("Loading POS catalogue…");
            try
            {
                var pTask = _salesApi.GetPosProductsAsync(Session.ActiveBranchId);
                var cTask = _catalogApi.GetCategoriesAsync();
                var custTask = _salesApi.GetCustomersAsync();
                await Task.WhenAll(pTask, cTask, custTask);

                _products = pTask.Result;
                _categories = cTask.Result;
                _customers = custTask.Result;

                _cboCategory.Items.Clear();
                _cboCategory.Items.Add(new CatOpt(null, "All Categories"));
                foreach (var c in _categories)
                    _cboCategory.Items.Add(new CatOpt(c.CategoryId, c.CategoryName));
                _cboCategory.SelectedIndex = 0;

                _cboCustomer.Items.Clear();
                _cboCustomer.Items.Add(new CustOpt(null, "Walk-in Customer"));
                foreach (var cust in _customers.Where(c => c.IsActive))
                    _cboCustomer.Items.Add(new CustOpt(cust.CustomerId, $"{cust.CustomerName} ({cust.CustomerCode})"));
                _cboCustomer.SelectedIndex = 0;

                try
                {
                    var taxCfg = await _salesApi.GetPosTaxConfigAsync();
                    _tenantVatRegistered = taxCfg.VatRegistrationStatus == VatRegistrationStatuses.VatRegistered;
                    _tenantVatRate = taxCfg.VatRatePercent;
                    _chkVatInclusive.Checked = taxCfg.DefaultIsTaxInclusive;
                    if (_cboTaxClass.Items.Contains(taxCfg.DefaultTaxClassification))
                        _cboTaxClass.SelectedItem = taxCfg.DefaultTaxClassification;
                    OnTaxClassChanged();
                }
                catch { }

                RenderCatalog();
                HideState();
                _ = PreloadImagesAsync();
            }
            catch (Exception ex)
            {
                ShowError("Unable to load POS catalogue: " + ex.Message, LoadAsync);
            }
        }

        private async Task PreloadImagesAsync()
        {
            foreach (var p in _products.Where(x => x.HasImage))
            {
                if (_imageCache.ContainsKey(p.ProductId)) continue;
                try
                {
                    var bytes = await _catalogApi.GetProductImageAsync(p.ProductId);
                    if (bytes != null && bytes.Length > 0)
                    {
                        using var ms = new MemoryStream(bytes);
                        _imageCache[p.ProductId] = Image.FromStream(ms);
                    }
                }
                catch
                {
                    // ignore individual image errors
                }
            }
            if (!IsDisposed) RenderCatalog();
        }

        private void RenderCatalog()
        {
            var term = _txtSearch.Text.Trim();
            var catId = (_cboCategory.SelectedItem as CatOpt)?.Id;

            var filtered = _products.Where(p =>
            {
                if (catId.HasValue && p.CategoryId != catId) return false;
                if (!string.IsNullOrEmpty(term))
                {
                    return p.ProductName.Contains(term, StringComparison.OrdinalIgnoreCase)
                        || p.ProductCode.Contains(term, StringComparison.OrdinalIgnoreCase)
                        || (p.Barcode?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false);
                }
                return true;
            }).ToList();

            _catalogFlow.SuspendLayout();
            _catalogFlow.Controls.Clear();

            foreach (var p in filtered)
                _catalogFlow.Controls.Add(BuildProductCard(p));

            _catalogFlow.ResumeLayout();
        }

        private Panel BuildProductCard(PosProductDto p)
        {
            bool outOfStock = p.QuantityOnHand <= 0;
            var card = new Panel
            {
                Width = 175,
                Height = 185,
                BackColor = outOfStock ? Color.FromArgb(24, 30, 44) : Theme.Card,
                Margin = new Padding(0, 0, 10, 10),
                Padding = new Padding(8),
                Cursor = outOfStock ? Cursors.No : Cursors.Hand
            };

            var pic = new PictureBox
            {
                Location = new Point(8, 8),
                Size = new Size(159, 80),
                BackColor = Theme.CardAlt,
                SizeMode = PictureBoxSizeMode.Zoom
            };
            if (_imageCache.TryGetValue(p.ProductId, out var img))
                pic.Image = img;
            else
            {
                var ph = UiKit.Label(p.ProductCode, 9, Theme.Muted, true);
                ph.Location = new Point(8, 30);
                pic.Controls.Add(ph);
            }

            var lblName = new Label
            {
                Text = p.ProductName,
                Location = new Point(8, 94),
                Size = new Size(159, 36),
                ForeColor = outOfStock ? Theme.Muted : Theme.Text,
                Font = Theme.Font(9, FontStyle.Bold),
                AutoEllipsis = true
            };

            var lblPrice = UiKit.Label(Theme.Money(p.UnitPrice), 10.5f, Theme.Gold, true);
            lblPrice.Location = new Point(8, 134);

            var lblStock = UiKit.Label(
                outOfStock ? "Out of stock" : $"Stock: {p.QuantityOnHand:0.##}",
                8,
                outOfStock ? Theme.Danger : Theme.Success);
            lblStock.Location = new Point(8, 158);

            card.Controls.AddRange(new Control[] { pic, lblName, lblPrice, lblStock });

            if (!outOfStock)
            {
                void OnClick(object? s, EventArgs e) => AddToCart(p);
                card.Click += OnClick;
                foreach (Control c in card.Controls) c.Click += OnClick;
            }

            return card;
        }

        private void OnBarcodeKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            var code = _txtBarcode.Text.Trim();
            if (string.IsNullOrEmpty(code)) return;

            var match = _products.FirstOrDefault(p =>
                string.Equals(p.Barcode, code, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p.ProductCode, code, StringComparison.OrdinalIgnoreCase));

            if (match == null)
            {
                Dialogs.Warn(this, $"No active product matches barcode or SKU '{code}'.", "Not Found");
            }
            else
            {
                AddToCart(match);
                _txtBarcode.Clear();
            }
        }

        private void AddToCart(PosProductDto product)
        {
            var existing = _cart.FirstOrDefault(l => l.Product.ProductId == product.ProductId);
            decimal nextQty = (existing?.Quantity ?? 0) + 1;

            if (nextQty > product.QuantityOnHand)
            {
                Dialogs.Warn(this, $"Insufficient stock for '{product.ProductName}'. Available: {product.QuantityOnHand:0.##}.");
                return;
            }

            if (existing != null)
                existing.Quantity = nextQty;
            else
                _cart.Add(new CartLine { Product = product, Quantity = 1 });

            RefreshCartGrid();
        }

        private void OnCartClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex >= _cart.Count) return;
            var col = _dgvCart.Columns[e.ColumnIndex].Name;
            var line = _cart[e.RowIndex];

            if (col == "Plus")
            {
                if (line.Quantity + 1 > line.Product.QuantityOnHand)
                {
                    Dialogs.Warn(this, $"Only {line.Product.QuantityOnHand:0.##} unit(s) available.");
                    return;
                }
                line.Quantity += 1;
            }
            else if (col == "Minus")
            {
                if (line.Quantity > 1) line.Quantity -= 1;
                else _cart.RemoveAt(e.RowIndex);
            }
            else if (col == "Remove")
            {
                _cart.RemoveAt(e.RowIndex);
            }

            RefreshCartGrid();
        }

        private void RefreshCartGrid()
        {
            _dgvCart.Rows.Clear();
            foreach (var line in _cart)
            {
                _dgvCart.Rows.Add(
                    line.Product.ProductId,
                    line.Product.ProductName,
                    Theme.Money(line.Product.UnitPrice),
                    line.Quantity.ToString("0.##"),
                    Theme.Money(line.LineTotal),
                    "−", "+", "✕");
            }
            RecalculateTotals();
        }

        private void OnPaymentMethodChanged()
        {
            bool isCash = _cboPayment.SelectedItem?.ToString() == PaymentMethods.Cash;
            _numReceived.Enabled = isCash;
            _txtPayRef.Visible = !isCash;
            RecalculateTotals();
        }

        private void RecalculateTotals()
        {
            decimal subtotal = _cart.Sum(l => l.LineTotal);
            decimal discount = Math.Min(_numDiscount.Value, subtotal);
            decimal taxable = subtotal - discount;
            string cls = _cboTaxClass.SelectedItem?.ToString() ?? TaxClassifications.Vatable;
            decimal taxRate = _tenantVatRegistered && cls == TaxClassifications.Vatable ? _numTaxRate.Value : 0m;
            decimal tax;
            decimal total;
            decimal netExVat;

            if (taxRate <= 0m)
            {
                netExVat = taxable;
                tax = 0m;
                total = taxable;
            }
            else if (_chkVatInclusive.Checked)
            {
                total = taxable;
                netExVat = Math.Round(taxable / (1m + taxRate / 100m), 2, MidpointRounding.AwayFromZero);
                tax = total - netExVat;
            }
            else
            {
                netExVat = taxable;
                tax = Math.Round(taxable * taxRate / 100m, 2, MidpointRounding.AwayFromZero);
                total = taxable + tax;
            }

            if (_cboPayment.SelectedItem?.ToString() != PaymentMethods.Cash)
                _numReceived.Value = Math.Min(_numReceived.Maximum, total);

            decimal change = Math.Max(0, _numReceived.Value - total);

            _lblSubtotal.Text = cls != TaxClassifications.Vatable
                ? $"Subtotal ({cls}): {Theme.Money(subtotal)}"
                : _chkVatInclusive.Checked
                    ? $"Items: {Theme.Money(subtotal)}  (VATable Sales: {Theme.Money(netExVat)})"
                    : $"Subtotal: {Theme.Money(subtotal)}";
            _lblTax.Text = cls != TaxClassifications.Vatable || !_tenantVatRegistered
                ? $"VAT ({cls}): ₱0.00"
                : _chkVatInclusive.Checked
                    ? $"VAT ({taxRate:0.##}% Incl.): {Theme.Money(tax)}"
                    : $"Tax ({taxRate:0.##}%): {Theme.Money(tax)}";
            _lblTotal.Text = $"TOTAL: {Theme.Money(total)}";
            _lblChange.Text = $"Change: {Theme.Money(change)}";
            _lblChange.ForeColor = _numReceived.Value >= total ? Theme.Success : Theme.Danger;
        }

        private void ClearCart()
        {
            _cart.Clear();
            _numDiscount.Value = 0;
            _numReceived.Value = 0;
            _txtPayRef.Clear();
            _currentClientRef = Guid.NewGuid().ToString("N");
            RefreshCartGrid();
        }

        private async void OnCompleteSale(object? sender, EventArgs e)
        {
            if (_cart.Count == 0)
            {
                Dialogs.Warn(this, "Your cart is empty.");
                return;
            }

            if (!UiKit.TryCommitNumber(_numDiscount, "Discount", out decimal discount, this))
                return;
            if (!UiKit.TryCommitNumber(_numTaxRate, "Tax Rate (%)", out decimal rawTaxRate, this))
                return;

            string method = _cboPayment.SelectedItem?.ToString() ?? PaymentMethods.Cash;
            decimal receivedAmt = 0m;
            if (method == PaymentMethods.Cash && !UiKit.TryCommitNumber(_numReceived, "Amount Received", out receivedAmt, this))
                return;

            decimal subtotal = _cart.Sum(l => l.LineTotal);
            if (discount > subtotal)
            {
                Dialogs.Warn(this, "Discount cannot exceed the subtotal.");
                return;
            }

            decimal taxable = subtotal - discount;
            string cls = _cboTaxClass.SelectedItem?.ToString() ?? TaxClassifications.Vatable;
            decimal taxRate = _tenantVatRegistered && cls == TaxClassifications.Vatable ? rawTaxRate : 0m;
            decimal total = taxRate <= 0m || _chkVatInclusive.Checked
                ? taxable
                : taxable + Math.Round(taxable * taxRate / 100m, 2, MidpointRounding.AwayFromZero);

            var custId = (_cboCustomer.SelectedItem as CustOpt)?.Id;
            if (method == PaymentMethods.Credit && custId == null)
            {
                Dialogs.Warn(this, "Please select a customer before completing a Credit sale.");
                return;
            }
            if (method == PaymentMethods.Cash && receivedAmt < total)
            {
                Dialogs.Warn(this, $"Amount received ({Theme.Money(receivedAmt)}) is less than total ({Theme.Money(total)}).");
                return;
            }

            _btnComplete.Enabled = false;
            _btnComplete.Text = "Processing Sale…";

            try
            {
                var request = new CreateSaleRequest
                {
                    ClientReference = _currentClientRef,
                    CustomerId = custId,
                    BranchId = Session.ActiveBranchId,
                    Items = _cart.Select(l => new CreateSaleItemRequest
                    {
                        ProductId = l.Product.ProductId,
                        Quantity = l.Quantity
                    }).ToList(),
                    DiscountAmount = discount,
                    TaxRate = taxRate,
                    IsTaxInclusive = _chkVatInclusive.Checked,
                    TaxClassification = cls,
                    PaymentMethod = method,
                    PaymentReference = _txtPayRef.Visible ? _txtPayRef.Text.Trim() : null,
                    AmountReceived = method == PaymentMethods.Credit ? 0m : (method == PaymentMethods.Cash ? _numReceived.Value : total)
                };

                var sale = await _salesApi.CreateSaleAsync(request);
                ClearCart();
                await LoadAsync();

                if (Dialogs.Confirm(this,
                    $"Sale {sale.SaleNumber} completed!\nTotal: {Theme.Money(sale.Total)}\nChange: {Theme.Money(sale.ChangeAmount)}\n\nWould you like to preview / print the receipt?",
                    "Sale Completed"))
                {
                    ReceiptPrinter.ShowPreview(this, sale);
                }
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Unable to complete sale.", ex);
            }
            finally
            {
                _btnComplete.Enabled = true;
                _btnComplete.Text = "Complete Sale";
            }
        }
    }
}

