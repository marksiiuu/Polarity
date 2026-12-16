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
        private NumericUpDown _numCartQty = null!;
        private bool _tenantVatRegistered = true;
        private decimal _tenantVatRate = 12m;
        private TextBox _txtPayRef = null!;
        private NumericUpDown _numReceived = null!;
        private Button _btnExact = null!;
        private CheckBox _chkAutoExact = null!;
        private Label _lblCreditInfo = null!;
        private bool _programmaticReceived;
        private bool _userEditedReceived;
        private bool _syncingCartQty;
        private int _lastSelectedCartIndex = -1;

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

            _txtBarcode = UiKit.TextBox("Barcode / SKU + Enter…", 185);
            _txtBarcode.KeyDown += OnBarcodeKeyDown;

            _txtSearch = UiKit.SearchBox("Search products…", 205);
            _txtSearch.TextChanged += (_, _) => RenderCatalog();

            _cboCategory = UiKit.Combo(155);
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

            var custRow = new Panel { Dock = DockStyle.Top, Height = 60, BackColor = Theme.Card };
            var lblCust = UiKit.Label("Customer:", 9.5f, Theme.Muted);
            lblCust.Location = new Point(0, 7);
            _cboCustomer = UiKit.Combo(260);
            int custLeft = Math.Max(98, lblCust.PreferredWidth + 12);
            _cboCustomer.Location = new Point(custLeft, 3);
            _cboCustomer.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            _cboCustomer.SelectedIndexChanged += (_, _) => UpdateCustomerCreditBanner();

            _lblCreditInfo = UiKit.Label("Walk-in cash/card transaction • Select customer for Credit Line terms", 8.5f, Theme.Muted);
            _lblCreditInfo.UseMnemonic = false;
            _lblCreditInfo.Location = new Point(custLeft, 34);
            _lblCreditInfo.AutoSize = true;

            custRow.Controls.Add(lblCust);
            custRow.Controls.Add(_cboCustomer);
            custRow.Controls.Add(_lblCreditInfo);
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
            _dgvCart.ReadOnly = false;
            _dgvCart.EditMode = DataGridViewEditMode.EditOnEnter;
            foreach (DataGridViewColumn col in _dgvCart.Columns)
                col.ReadOnly = col.Name != "Qty";
            _dgvCart.Columns["Qty"]!.DefaultCellStyle.BackColor = Theme.Input;
            _dgvCart.Columns["Qty"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            _dgvCart.CellContentClick += OnCartClick;
            _dgvCart.CellEndEdit += OnCartCellEndEdit;
            _dgvCart.EditingControlShowing += OnCartEditingControlShowing;
            _dgvCart.SelectionChanged += (_, _) =>
            {
                if (_syncingCartQty) return;
                if (_dgvCart.CurrentRow != null && _dgvCart.CurrentRow.Index >= 0 && _dgvCart.CurrentRow.Index < _cart.Count)
                {
                    _lastSelectedCartIndex = _dgvCart.CurrentRow.Index;
                    SyncQuickQtyFromCart();
                }
            };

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

            _cboPayment = UiKit.Combo(104);
            _cboPayment.Items.AddRange(PaymentMethods.All);
            _cboPayment.SelectedIndex = 0;
            _cboPayment.SelectedIndexChanged += (_, _) => OnPaymentMethodChanged();

            _numCartQty = UiKit.Number(1m, 100_000m, 2, 66, 1m);
            _numCartQty.Enabled = false;
            _numCartQty.ValueChanged += (_, _) => { if (!_syncingCartQty) ApplyQuickQtyFromControl(showWarnings: true, preferText: false); };
            _numCartQty.TextChanged += (_, _) => { if (!_syncingCartQty && _numCartQty.Focused) ApplyQuickQtyFromControl(showWarnings: false, preferText: true); };
            _numCartQty.KeyDown += (_, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    ApplyQuickQtyFromControl(showWarnings: true, preferText: true);
                }
            };
            _numCartQty.Leave += (_, _) => { if (!_syncingCartQty) ApplyQuickQtyFromControl(showWarnings: true, preferText: true); };

            _txtPayRef = UiKit.TextBox("Ref #", 95);
            _txtPayRef.Visible = false;

            _numReceived = UiKit.Number(0, 100_000_000m, 2, 104);
            _numReceived.ValueChanged += (_, _) =>
            {
                if (!_programmaticReceived && _numReceived.Focused)
                {
                    _userEditedReceived = true;
                    _chkAutoExact.Checked = false;
                }
                RecalculateTotals();
            };

            _btnExact = UiKit.Button("Exact", ButtonKind.Secondary, 68, (_, _) =>
            {
                _userEditedReceived = false;
                _chkAutoExact.Checked = true;
                RecalculateTotals();
            });
            _btnExact.Height = 28;
            _btnExact.Font = Theme.Font(8.5f, FontStyle.Bold);
            _btnExact.Margin = Padding.Empty;

            _chkAutoExact = new CheckBox
            {
                Text = "Auto",
                Checked = true,
                AutoSize = true,
                ForeColor = Theme.Gold,
                BackColor = Color.Transparent,
                Font = Theme.Font(8.5f, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _chkAutoExact.CheckedChanged += (_, _) =>
            {
                if (_chkAutoExact.Checked)
                    _userEditedReceived = false;
                RecalculateTotals();
            };

            // Compute left column X from label widths so text never collides with inputs at 100%–150% DPI
            var lDisc = UiKit.Label("Discount (₱):", 9, Theme.Muted);
            var lTax = UiKit.Label("Tax (%):", 9, Theme.Muted);
            var lPay = UiKit.Label("Payment:", 9, Theme.Muted);
            var lQty = UiKit.Label("Qty:", 9, Theme.Muted);
            var lRec = UiKit.Label("Received (₱):", 9, Theme.Muted);
            var lClass = UiKit.Label("Class:", 9, Theme.Muted);

            void PositionCheckoutRows()
            {
                int labelCol = Math.Max(108, 16 + Math.Max(Math.Max(lDisc.PreferredWidth, lRec.PreferredWidth), Math.Max(lTax.PreferredWidth, lPay.PreferredWidth)) + 12);

                // Row 1: Discount & Classification
                lDisc.Location = new Point(16, 14);
                _numDiscount.Location = new Point(labelCol, 10);
                lClass.Location = new Point(_numDiscount.Right + 14, 14);
                _cboTaxClass.Location = new Point(lClass.Right + 8, 10);

                // Row 2: Tax Rate & Inclusive Mode
                lTax.Location = new Point(16, 50);
                _numTaxRate.Location = new Point(labelCol, 46);
                _chkVatInclusive.Location = new Point(_numTaxRate.Right + 14, 49);

                // Row 3: Payment Method, Qty Adjuster & Optional Ref (tracks AttachComboAutoFit resizes cleanly)
                lPay.Location = new Point(16, 86);
                _cboPayment.Location = new Point(labelCol, 82);
                lQty.Location = new Point(_cboPayment.Right + 16, 86);
                _numCartQty.Location = new Point(lQty.Right + 8, 82);
                _txtPayRef.Location = new Point(_numCartQty.Right + 10, 82);
                _txtPayRef.Width = Math.Max(70, p.Width - _txtPayRef.Left - 16);

                // Row 4: Received Amount + Exact Auto-fill
                lRec.Location = new Point(16, 122);
                _numReceived.Location = new Point(labelCol, 118);
                _btnExact.Location = new Point(_numReceived.Right + 8, 117);
                _chkAutoExact.Location = new Point(_btnExact.Right + 8, 121);
            }
            PositionCheckoutRows();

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
            _cboPayment.SizeChanged += (_, _) => PositionCheckoutRows();
            _cboTaxClass.SizeChanged += (_, _) => PositionCheckoutRows();
            _numDiscount.SizeChanged += (_, _) => PositionCheckoutRows();
            _numTaxRate.SizeChanged += (_, _) => PositionCheckoutRows();
            _numCartQty.SizeChanged += (_, _) => PositionCheckoutRows();
            _numReceived.SizeChanged += (_, _) => PositionCheckoutRows();
            _btnExact.SizeChanged += (_, _) => PositionCheckoutRows();
            lQty.SizeChanged += (_, _) => PositionCheckoutRows();
            p.Resize += (_, _) =>
            {
                _btnComplete.Width = Math.Max(200, p.Width - 32);
                sep.Width = Math.Max(200, p.Width - 32);
                PositionCheckoutRows();
            };

            p.Controls.AddRange(new Control[]
            {
                lDisc, _numDiscount, lClass, _cboTaxClass, lTax, _numTaxRate, _chkVatInclusive,
                lPay, _cboPayment, lQty, _numCartQty, _txtPayRef, lRec, _numReceived, _btnExact, _chkAutoExact, sep,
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
                UpdateCustomerCreditBanner();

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
            int existingIdx = _cart.FindIndex(l => l.Product.ProductId == product.ProductId);
            decimal nextQty = (existingIdx >= 0 ? _cart[existingIdx].Quantity : 0m) + 1m;

            if (nextQty > product.QuantityOnHand)
            {
                Dialogs.Warn(this, $"Insufficient stock for '{product.ProductName}'. Available: {product.QuantityOnHand:0.##}.");
                return;
            }

            if (existingIdx >= 0)
            {
                _cart[existingIdx].Quantity = nextQty;
                _lastSelectedCartIndex = existingIdx;
            }
            else
            {
                _cart.Add(new CartLine { Product = product, Quantity = 1m });
                _lastSelectedCartIndex = _cart.Count - 1;
            }

            RefreshCartGrid();
        }

        private void OnCartEditingControlShowing(object? sender, DataGridViewEditingControlShowingEventArgs e)
        {
            if (e.Control is TextBox tb)
            {
                tb.KeyPress -= OnQtyCellKeyPress;
                if (_dgvCart.CurrentCell?.OwningColumn?.Name == "Qty")
                    tb.KeyPress += OnQtyCellKeyPress;
            }
        }

        private static void OnQtyCellKeyPress(object? sender, KeyPressEventArgs e)
        {
            if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar) && e.KeyChar != '.')
                e.Handled = true;
            if (e.KeyChar == '.' && sender is TextBox tb && tb.Text.Contains('.'))
                e.Handled = true;
        }

        private void OnCartCellEndEdit(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex >= _cart.Count) return;
            if (_dgvCart.Columns[e.ColumnIndex].Name != "Qty") return;

            var line = _cart[e.RowIndex];
            string raw = _dgvCart.Rows[e.RowIndex].Cells[e.ColumnIndex].Value?.ToString()?.Trim() ?? "";
            if (!decimal.TryParse(raw, out decimal newQty) || newQty <= 0m)
            {
                Dialogs.Warn(this, "Quantity must be greater than zero (use ✕ to remove item).");
                BeginInvoke(RefreshCartGrid);
                return;
            }

            newQty = Math.Round(newQty, 2);
            if (newQty > line.Product.QuantityOnHand)
            {
                Dialogs.Warn(this, $"Insufficient stock for '{line.Product.ProductName}'. Available: {line.Product.QuantityOnHand:0.##}.");
                BeginInvoke(RefreshCartGrid);
                return;
            }

            line.Quantity = newQty;
            _lastSelectedCartIndex = e.RowIndex;
            BeginInvoke(RefreshCartGrid);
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
                _lastSelectedCartIndex = e.RowIndex;
            }
            else if (col == "Minus")
            {
                if (line.Quantity > 1)
                {
                    line.Quantity -= 1;
                    _lastSelectedCartIndex = e.RowIndex;
                }
                else
                {
                    _cart.RemoveAt(e.RowIndex);
                    _lastSelectedCartIndex = Math.Min(e.RowIndex, _cart.Count - 1);
                }
            }
            else if (col == "Remove")
            {
                _cart.RemoveAt(e.RowIndex);
                _lastSelectedCartIndex = Math.Min(e.RowIndex, _cart.Count - 1);
            }
            else
            {
                _lastSelectedCartIndex = e.RowIndex;
                SyncQuickQtyFromCart();
                return;
            }

            RefreshCartGrid();
        }

        private void RefreshCartGrid()
        {
            _syncingCartQty = true;
            try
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
                if (_cart.Count > 0)
                {
                    int idx = Math.Clamp(_lastSelectedCartIndex < 0 ? _cart.Count - 1 : _lastSelectedCartIndex, 0, _cart.Count - 1);
                    _lastSelectedCartIndex = idx;
                    _dgvCart.Rows[idx].Selected = true;
                    _dgvCart.CurrentCell = _dgvCart.Rows[idx].Cells["Name"];
                }
                else
                {
                    _lastSelectedCartIndex = -1;
                }
            }
            finally
            {
                _syncingCartQty = false;
            }
            SyncQuickQtyFromCart();
            RecalculateTotals();
        }

        private int GetSelectedCartIndex()
        {
            if (_cart.Count == 0) return -1;
            if (_lastSelectedCartIndex >= 0 && _lastSelectedCartIndex < _cart.Count) return _lastSelectedCartIndex;
            return _cart.Count - 1;
        }

        private void SyncQuickQtyFromCart()
        {
            if (_numCartQty == null) return;
            _syncingCartQty = true;
            try
            {
                int idx = GetSelectedCartIndex();
                if (idx < 0)
                {
                    _numCartQty.Enabled = false;
                    _numCartQty.Value = 1m;
                }
                else
                {
                    _numCartQty.Enabled = true;
                    decimal qty = Math.Clamp(_cart[idx].Quantity, _numCartQty.Minimum, _numCartQty.Maximum);
                    _numCartQty.Value = qty;
                }
            }
            finally
            {
                _syncingCartQty = false;
            }
        }

        private bool ApplyQuickQtyFromControl(bool showWarnings, bool preferText = true)
        {
            if (_syncingCartQty || _cart.Count == 0) return true;
            int idx = GetSelectedCartIndex();
            if (idx < 0) return true;

            var line = _cart[idx];
            decimal parsed;
            if (!preferText)
            {
                parsed = _numCartQty.Value;
            }
            else
            {
                string raw = (_numCartQty.Text ?? string.Empty).Replace(",", "").Trim();
                if (!decimal.TryParse(raw, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.CurrentCulture, out parsed) &&
                    !decimal.TryParse(raw, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out parsed))
                {
                    if (!showWarnings) return true;
                    Dialogs.Warn(this, "Quantity must be a valid positive number.");
                    SyncQuickQtyFromCart();
                    _numCartQty.Focus();
                    return false;
                }
            }

            parsed = Math.Round(parsed, 2, MidpointRounding.AwayFromZero);
            if (parsed <= 0m)
            {
                if (!showWarnings) return true;
                Dialogs.Warn(this, "Quantity must be greater than zero (use ✕ to remove item).");
                SyncQuickQtyFromCart();
                _numCartQty.Focus();
                return false;
            }

            if (parsed > line.Product.QuantityOnHand)
            {
                if (!showWarnings) return true;
                Dialogs.Warn(this, $"Insufficient stock for '{line.Product.ProductName}'. Available: {line.Product.QuantityOnHand:0.##}.");
                SyncQuickQtyFromCart();
                _numCartQty.Focus();
                return false;
            }

            if (line.Quantity != parsed)
            {
                line.Quantity = parsed;
                if (idx < _dgvCart.Rows.Count)
                {
                    _dgvCart.Rows[idx].Cells["Qty"].Value = line.Quantity.ToString("0.##");
                    _dgvCart.Rows[idx].Cells["Total"].Value = Theme.Money(line.LineTotal);
                }
                RecalculateTotals();
            }

            if (showWarnings && _numCartQty.Value != parsed)
            {
                _syncingCartQty = true;
                try { _numCartQty.Value = Math.Clamp(parsed, _numCartQty.Minimum, _numCartQty.Maximum); }
                finally { _syncingCartQty = false; }
            }
            return true;
        }

        private void OnPaymentMethodChanged()
        {
            string method = _cboPayment.SelectedItem?.ToString() ?? PaymentMethods.Cash;
            bool isCash = method == PaymentMethods.Cash;
            bool isCredit = method == PaymentMethods.Credit;
            _numReceived.Enabled = isCash;
            _btnExact.Enabled = isCash;
            _chkAutoExact.Enabled = isCash;
            _txtPayRef.Visible = !isCash;
            if (isCash)
                _userEditedReceived = false;
            UpdateCustomerCreditBanner();
            RecalculateTotals();
        }

        private void UpdateCustomerCreditBanner()
        {
            var custId = (_cboCustomer.SelectedItem as CustOpt)?.Id;
            if (custId == null)
            {
                _lblCreditInfo.ForeColor = Theme.Muted;
                _lblCreditInfo.Text = "Walk-in Customer • Select an account customer for Credit Line";
                return;
            }
            var cust = _customers.FirstOrDefault(c => c.CustomerId == custId.Value);
            if (cust == null)
            {
                _lblCreditInfo.ForeColor = Theme.Muted;
                _lblCreditInfo.Text = "";
                return;
            }
            if (cust.CreditHold)
            {
                _lblCreditInfo.ForeColor = Theme.Danger;
                _lblCreditInfo.Text = $"⚠ CREDIT HOLD  •  Open AR: {Theme.Money(cust.OpenArBalance)}  •  Terms: Net {cust.PaymentTermsDays}d";
            }
            else if (cust.OverdueArCount > 0)
            {
                _lblCreditInfo.ForeColor = Theme.Warning;
                _lblCreditInfo.Text = $"⚠ Overdue AR: {Theme.Money(cust.OverdueArBalance)}  •  Avail Credit: {(cust.CreditLimit > 0 ? Theme.Money(cust.AvailableCredit) : "Unlimited")}  •  Net {cust.PaymentTermsDays}d";
            }
            else if (cust.CreditLimit > 0m)
            {
                _lblCreditInfo.ForeColor = cust.AvailableCredit <= 0m ? Theme.Danger : Theme.Success;
                _lblCreditInfo.Text = $"Credit Limit: {Theme.Money(cust.CreditLimit)}  |  Open AR: {Theme.Money(cust.OpenArBalance)}  |  Avail: {Theme.Money(cust.AvailableCredit)} (Net {cust.PaymentTermsDays}d)";
            }
            else
            {
                _lblCreditInfo.ForeColor = Theme.Info;
                _lblCreditInfo.Text = $"Open AR: {Theme.Money(cust.OpenArBalance)}  •  No Cap Configured  •  Terms: Net {cust.PaymentTermsDays}d";
            }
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

            string method = _cboPayment.SelectedItem?.ToString() ?? PaymentMethods.Cash;
            if (method == PaymentMethods.Credit)
            {
                _programmaticReceived = true;
                _numReceived.Value = 0m;
                _programmaticReceived = false;
            }
            else if (method != PaymentMethods.Cash || (_chkAutoExact.Checked && !_userEditedReceived))
            {
                _programmaticReceived = true;
                _numReceived.Value = Math.Min(_numReceived.Maximum, total);
                _programmaticReceived = false;
            }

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
            if (method == PaymentMethods.Credit)
            {
                _lblChange.Text = $"Charged to Credit (AR): {Theme.Money(total)}";
                _lblChange.ForeColor = Theme.Info;
            }
            else
            {
                _lblChange.Text = $"Change: {Theme.Money(change)}";
                _lblChange.ForeColor = _numReceived.Value >= total ? Theme.Success : Theme.Danger;
            }
        }

        private void ClearCart()
        {
            _cart.Clear();
            _userEditedReceived = false;
            _numDiscount.Value = 0;
            _programmaticReceived = true;
            _numReceived.Value = 0;
            _programmaticReceived = false;
            _txtPayRef.Clear();
            _currentClientRef = Guid.NewGuid().ToString("N");
            RefreshCartGrid();
        }

        private async void OnCompleteSale(object? sender, EventArgs e)
        {
            _dgvCart.EndEdit();
            if (!ApplyQuickQtyFromControl(showWarnings: true, preferText: true))
                return;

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
            decimal initialReceived = 0m;
            if (method == PaymentMethods.Cash && !UiKit.TryCommitNumber(_numReceived, "Amount Received", out initialReceived, this))
                return;

            decimal initialSubtotal = _cart.Sum(l => l.LineTotal);
            if (discount > initialSubtotal)
            {
                Dialogs.Warn(this, "Discount cannot exceed the subtotal.");
                return;
            }

            var custOpt = _cboCustomer.SelectedItem as CustOpt;
            var custId = custOpt?.Id;
            Customer? selectedCustomer = custId.HasValue
                ? _customers.FirstOrDefault(c => c.CustomerId == custId.Value)
                : null;
            if (method == PaymentMethods.Credit)
            {
                if (custId == null || selectedCustomer == null)
                {
                    Dialogs.Warn(this, "Please select a customer before completing a Credit sale.");
                    return;
                }
                if (selectedCustomer.CreditHold)
                {
                    Dialogs.Warn(this, $"Customer '{selectedCustomer.CustomerName}' is currently on Credit Hold and cannot make credit purchases.");
                    return;
                }
            }

            string cls = _cboTaxClass.SelectedItem?.ToString() ?? TaxClassifications.Vatable;
            decimal taxRate = _tenantVatRegistered && cls == TaxClassifications.Vatable ? rawTaxRate : 0m;

            using var confirmDlg = new CompleteSaleDialog(
                _cart.Select(l => new SaleCartLineInput(l.Product, l.Quantity)),
                selectedCustomer,
                custOpt?.Name ?? "Walk-in Customer",
                discount,
                taxRate,
                _chkVatInclusive.Checked,
                cls,
                _tenantVatRegistered,
                method,
                _txtPayRef.Visible ? _txtPayRef.Text.Trim() : null,
                initialReceived,
                _chkAutoExact.Checked && !_userEditedReceived);

            if (confirmDlg.ShowDialog(FindForm()) != DialogResult.OK)
                return;

            // Sync cart with quantities confirmed inside the Complete Sale modal
            _cart.Clear();
            foreach (var item in confirmDlg.ResultItems)
                _cart.Add(new CartLine { Product = item.Product, Quantity = item.Quantity });

            if (method == PaymentMethods.Cash)
            {
                _chkAutoExact.Checked = confirmDlg.FinalAutoExact;
                _userEditedReceived = !confirmDlg.FinalAutoExact;
                _programmaticReceived = true;
                _numReceived.Value = Math.Clamp(confirmDlg.FinalReceivedAmount, _numReceived.Minimum, _numReceived.Maximum);
                _programmaticReceived = false;
            }
            RefreshCartGrid();

            decimal subtotal = _cart.Sum(l => l.LineTotal);
            decimal taxable = subtotal - discount;
            decimal total = taxRate <= 0m || _chkVatInclusive.Checked
                ? taxable
                : taxable + Math.Round(taxable * taxRate / 100m, 2, MidpointRounding.AwayFromZero);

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
                    AmountReceived = method == PaymentMethods.Credit ? 0m : (method == PaymentMethods.Cash ? confirmDlg.FinalReceivedAmount : total)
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

