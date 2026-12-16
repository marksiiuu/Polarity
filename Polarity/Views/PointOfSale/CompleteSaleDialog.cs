using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    public sealed record SaleCartLineInput(PosProductDto Product, decimal Quantity);

    /// <summary>
    /// Complete Sale confirmation modal with an interactive quantity adjuster, live subtotal/VAT/total
    /// recalculation, payment/change review, and stock/credit validation before committing the sale.
    /// </summary>
    [System.ComponentModel.DesignerCategory("Code")]
    internal sealed class CompleteSaleDialog : DialogBase
    {
        private sealed class EditableLine
        {
            public PosProductDto Product { get; init; } = null!;
            public decimal Quantity { get; set; }
            public decimal LineTotal => Math.Round(Product.UnitPrice * Quantity, 2, MidpointRounding.AwayFromZero);
        }

        private readonly List<EditableLine> _lines;
        private readonly Customer? _customer;
        private readonly string _customerLabel;
        private readonly decimal _discount;
        private readonly decimal _taxRate;
        private readonly bool _isTaxInclusive;
        private readonly string _taxClassification;
        private readonly bool _tenantVatRegistered;
        private readonly string _paymentMethod;
        private readonly string? _paymentReference;

        private readonly DataGridView _grid;
        private readonly NumericUpDown _numReceived;
        private readonly Button _btnExact;
        private readonly CheckBox _chkAutoExact;
        private readonly Label _lblSubtotal;
        private readonly Label _lblTax;
        private readonly Label _lblTotal;
        private readonly Label _lblChange;
        private readonly Label _lblPaymentSummary;

        private bool _programmaticReceived;
        private bool _userEditedReceived;

        public IReadOnlyList<SaleCartLineInput> ResultItems { get; private set; } = Array.Empty<SaleCartLineInput>();
        public decimal FinalReceivedAmount { get; private set; }
        public bool FinalAutoExact => _chkAutoExact.Checked;

        public CompleteSaleDialog(
            IEnumerable<SaleCartLineInput> items,
            Customer? customer,
            string customerLabel,
            decimal discount,
            decimal taxRate,
            bool isTaxInclusive,
            string taxClassification,
            bool tenantVatRegistered,
            string paymentMethod,
            string? paymentReference,
            decimal initialReceived,
            bool autoExact)
            : base("Complete Sale — Review & Adjust Quantities", 780, 560)
        {
            _lines = items.Select(i => new EditableLine { Product = i.Product, Quantity = i.Quantity }).ToList();
            _customer = customer;
            _customerLabel = customerLabel;
            _discount = discount;
            _taxRate = taxRate;
            _isTaxInclusive = isTaxInclusive;
            _taxClassification = taxClassification;
            _tenantVatRegistered = tenantVatRegistered;
            _paymentMethod = paymentMethod;
            _paymentReference = paymentReference;
            _userEditedReceived = !autoExact && paymentMethod == PaymentMethods.Cash;
            Body.AutoScroll = false;

            // Top transaction summary strip
            var topStrip = new Panel
            {
                Dock = DockStyle.Top,
                Height = 46,
                BackColor = Theme.CardAlt,
                Padding = new Padding(12, 6, 12, 6),
                Margin = new Padding(0, 0, 0, 8)
            };
            string payTag = string.IsNullOrWhiteSpace(_paymentReference)
                ? _paymentMethod
                : $"{_paymentMethod} (Ref: {_paymentReference})";
            string taxTag = !_tenantVatRegistered || _taxClassification != TaxClassifications.Vatable
                ? _taxClassification
                : $"VAT {_taxRate:0.##}% {(_isTaxInclusive ? "Incl." : "Excl.")}";
            var lblMeta = UiKit.Label(
                $"Customer: {_customerLabel}   •   Payment: {payTag}   •   Tax: {taxTag}",
                9.5f, Theme.Text, true);
            lblMeta.Dock = DockStyle.Top;
            lblMeta.Height = 18;
            lblMeta.UseMnemonic = false;

            var lblHint = UiKit.Label(
                "Type an exact quantity in the gold Qty column or use − / + buttons before confirming the sale.",
                8.5f, Theme.Muted);
            lblHint.Dock = DockStyle.Bottom;
            lblHint.Height = 16;

            topStrip.Controls.Add(lblMeta);
            topStrip.Controls.Add(lblHint);

            // Center cart grid with Qty adjuster
            _grid = UiKit.Grid();
            _grid.Columns.Add("ProductId", "ID");
            _grid.Columns.Add("Name", "Item");
            _grid.Columns.Add("Stock", "Avail.");
            _grid.Columns.Add("Price", "Unit Price");
            _grid.Columns.Add("Qty", "Qty (Edit)");
            _grid.Columns.Add(UiKit.GridButton("Minus", "−", 42));
            _grid.Columns.Add(UiKit.GridButton("Plus", "+", 42));
            _grid.Columns.Add(UiKit.GridButton("Remove", "✕", 42));
            _grid.Columns.Add("LineTotal", "Line Total");

            _grid.Columns["ProductId"]!.Visible = false;
            _grid.Columns["Name"]!.FillWeight = 135;
            _grid.Columns["Stock"]!.FillWeight = 48;
            _grid.Columns["Price"]!.FillWeight = 68;
            _grid.Columns["Qty"]!.FillWeight = 58;
            _grid.Columns["LineTotal"]!.FillWeight = 78;

            _grid.Columns["Stock"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            _grid.Columns["Price"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            _grid.Columns["LineTotal"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;

            _grid.ReadOnly = false;
            _grid.EditMode = DataGridViewEditMode.EditOnEnter;
            foreach (DataGridViewColumn col in _grid.Columns)
                col.ReadOnly = col.Name != "Qty";

            _grid.Columns["Qty"]!.DefaultCellStyle.BackColor = Theme.Input;
            _grid.Columns["Qty"]!.DefaultCellStyle.ForeColor = Theme.Gold;
            _grid.Columns["Qty"]!.DefaultCellStyle.Font = Theme.Font(9.5f, FontStyle.Bold);
            _grid.Columns["Qty"]!.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;

            _grid.DataError += (_, ev) => ev.ThrowException = false;
            _grid.EditingControlShowing += OnGridEditingControlShowing;
            _grid.CellEndEdit += OnGridCellEndEdit;
            _grid.CellContentClick += OnGridCellContentClick;

            // Bottom checkout & payment summary panel
            var summaryPanel = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 148,
                BackColor = Theme.CardAlt,
                Padding = new Padding(14, 10, 14, 10),
                Margin = new Padding(0, 8, 0, 0)
            };

            bool isCash = _paymentMethod == PaymentMethods.Cash;

            var lblDisc = UiKit.Label($"Discount Applied: {Theme.Money(_discount)}", 9.5f, Theme.Muted);
            lblDisc.Location = new Point(14, 12);
            lblDisc.UseMnemonic = false;

            var lblRec = UiKit.Label("Amount Received (₱):", 9.5f, Theme.Muted, true);
            lblRec.Location = new Point(14, 44);
            lblRec.Visible = isCash;

            _numReceived = UiKit.Number(0, 100_000_000m, 2, 130, initialReceived);
            _numReceived.Location = new Point(14, 68);
            _numReceived.Visible = isCash;

            _btnExact = UiKit.Button("Exact", ButtonKind.Secondary, 68);
            _btnExact.Height = 28;
            _btnExact.Location = new Point(_numReceived.Right + 8, 67);
            _btnExact.Visible = isCash;

            _chkAutoExact = new CheckBox
            {
                Text = "Auto Exact",
                Checked = autoExact,
                AutoSize = true,
                ForeColor = Theme.Gold,
                BackColor = Color.Transparent,
                Font = Theme.Font(8.8f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Location = new Point(_btnExact.Right + 8, 71),
                Visible = isCash
            };
            _btnExact.SizeChanged += (_, _) => _chkAutoExact.Left = _btnExact.Right + 8;

            _numReceived.ValueChanged += (_, _) =>
            {
                if (!_programmaticReceived && _numReceived.Focused)
                {
                    _userEditedReceived = true;
                    _chkAutoExact.Checked = false;
                }
                RecalculateTotals();
            };
            _btnExact.Click += (_, _) =>
            {
                _userEditedReceived = false;
                _chkAutoExact.Checked = true;
                RecalculateTotals();
            };
            _chkAutoExact.CheckedChanged += (_, _) =>
            {
                if (_chkAutoExact.Checked)
                    _userEditedReceived = false;
                RecalculateTotals();
            };

            _lblPaymentSummary = UiKit.Label("", 9.2f, Theme.Info, true);
            _lblPaymentSummary.Location = new Point(14, 44);
            _lblPaymentSummary.Size = new Size(340, 56);
            _lblPaymentSummary.UseMnemonic = false;
            _lblPaymentSummary.Visible = !isCash;

            _lblSubtotal = UiKit.Label("", 9.5f, Theme.Muted);
            _lblTax = UiKit.Label("", 9.5f, Theme.Muted);
            _lblTotal = UiKit.Label("", 15f, Theme.Gold, true);
            _lblChange = UiKit.Label("", 11f, Theme.Success, true);

            foreach (var lbl in new[] { _lblSubtotal, _lblTax, _lblTotal, _lblChange })
            {
                lbl.AutoSize = false;
                lbl.Width = 340;
                lbl.TextAlign = ContentAlignment.MiddleRight;
                lbl.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                lbl.UseMnemonic = false;
            }
            _lblSubtotal.Height = 20;
            _lblTax.Height = 20;
            _lblTotal.Height = 32;
            _lblChange.Height = 24;

            summaryPanel.Resize += (_, _) => PositionRightLabels(summaryPanel);

            summaryPanel.Controls.AddRange(new Control[]
            {
                lblDisc, lblRec, _numReceived, _btnExact, _chkAutoExact, _lblPaymentSummary,
                _lblSubtotal, _lblTax, _lblTotal, _lblChange
            });
            PositionRightLabels(summaryPanel);

            Body.Controls.Add(_grid);
            Body.Controls.Add(topStrip);
            Body.Controls.Add(summaryPanel);

            AddFooterButton("Confirm & Complete Sale", ButtonKind.Primary, OnConfirmSale, 200);
            AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) =>
            {
                DialogResult = DialogResult.Cancel;
                Close();
            }, 110);

            BindRows();
            RecalculateTotals();
        }

        private void PositionRightLabels(Panel summaryPanel)
        {
            int rightX = Math.Max(360, summaryPanel.ClientSize.Width - 354);
            _lblSubtotal.Location = new Point(rightX, 12);
            _lblTax.Location = new Point(rightX, 34);
            _lblTotal.Location = new Point(rightX, 60);
            _lblChange.Location = new Point(rightX, 98);
        }

        private void BindRows()
        {
            _grid.Rows.Clear();
            foreach (var line in _lines)
            {
                _grid.Rows.Add(
                    line.Product.ProductId,
                    line.Product.ProductName,
                    line.Product.QuantityOnHand.ToString("0.##"),
                    Theme.Money(line.Product.UnitPrice),
                    line.Quantity.ToString("0.##"),
                    "−", "+", "✕",
                    Theme.Money(line.LineTotal));
            }
        }

        private void OnGridEditingControlShowing(object? sender, DataGridViewEditingControlShowingEventArgs e)
        {
            if (e.Control is not TextBox tb) return;
            tb.KeyPress -= OnQtyKeyPress;
            if (_grid.CurrentCell?.OwningColumn?.Name == "Qty")
                tb.KeyPress += OnQtyKeyPress;
        }

        private static void OnQtyKeyPress(object? sender, KeyPressEventArgs e)
        {
            if (char.IsControl(e.KeyChar) || char.IsDigit(e.KeyChar)) return;
            if (e.KeyChar == '.' && sender is TextBox tb && !tb.Text.Contains('.')) return;
            e.Handled = true;
        }

        private void OnGridCellEndEdit(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex >= _lines.Count) return;
            if (_grid.Columns[e.ColumnIndex].Name != "Qty") return;

            var row = _grid.Rows[e.RowIndex];
            var line = _lines[e.RowIndex];
            string raw = (row.Cells["Qty"].Value?.ToString() ?? string.Empty).Replace(",", "").Trim();

            if (!decimal.TryParse(raw, NumberStyles.Number, CultureInfo.CurrentCulture, out decimal parsed) &&
                !decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out parsed))
            {
                Dialogs.Warn(this, "Quantity must be a valid positive number.");
                row.Cells["Qty"].Value = line.Quantity.ToString("0.##");
                return;
            }

            parsed = Math.Round(parsed, 2, MidpointRounding.AwayFromZero);
            if (parsed <= 0m)
            {
                Dialogs.Warn(this, "Quantity must be greater than zero (use ✕ to remove item).");
                row.Cells["Qty"].Value = line.Quantity.ToString("0.##");
                return;
            }

            if (parsed > line.Product.QuantityOnHand)
            {
                Dialogs.Warn(this, $"Insufficient stock for '{line.Product.ProductName}'. Available: {line.Product.QuantityOnHand:0.##}.");
                row.Cells["Qty"].Value = line.Quantity.ToString("0.##");
                return;
            }

            line.Quantity = parsed;
            row.Cells["Qty"].Value = line.Quantity.ToString("0.##");
            row.Cells["LineTotal"].Value = Theme.Money(line.LineTotal);
            RecalculateTotals();
        }

        private void OnGridCellContentClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex >= _lines.Count) return;
            string col = _grid.Columns[e.ColumnIndex].Name;
            var line = _lines[e.RowIndex];

            if (col == "Plus")
            {
                if (line.Quantity + 1m > line.Product.QuantityOnHand)
                {
                    Dialogs.Warn(this, $"Only {line.Product.QuantityOnHand:0.##} unit(s) available for '{line.Product.ProductName}'.");
                    return;
                }
                line.Quantity = Math.Round(line.Quantity + 1m, 2, MidpointRounding.AwayFromZero);
                _grid.Rows[e.RowIndex].Cells["Qty"].Value = line.Quantity.ToString("0.##");
                _grid.Rows[e.RowIndex].Cells["LineTotal"].Value = Theme.Money(line.LineTotal);
                RecalculateTotals();
            }
            else if (col == "Minus")
            {
                if (line.Quantity > 1m)
                {
                    line.Quantity = Math.Round(line.Quantity - 1m, 2, MidpointRounding.AwayFromZero);
                    _grid.Rows[e.RowIndex].Cells["Qty"].Value = line.Quantity.ToString("0.##");
                    _grid.Rows[e.RowIndex].Cells["LineTotal"].Value = Theme.Money(line.LineTotal);
                    RecalculateTotals();
                }
                else
                {
                    if (_lines.Count <= 1)
                    {
                        Dialogs.Warn(this, "At least one item is required in the sale.");
                        return;
                    }
                    _lines.RemoveAt(e.RowIndex);
                    BindRows();
                    RecalculateTotals();
                }
            }
            else if (col == "Remove")
            {
                if (_lines.Count <= 1)
                {
                    Dialogs.Warn(this, "At least one item is required in the sale.");
                    return;
                }
                _lines.RemoveAt(e.RowIndex);
                BindRows();
                RecalculateTotals();
            }
        }

        private (decimal subtotal, decimal netExVat, decimal tax, decimal total) ComputeTotals()
        {
            decimal subtotal = _lines.Sum(l => l.LineTotal);
            decimal discount = Math.Min(_discount, subtotal);
            decimal taxable = subtotal - discount;
            decimal effectiveRate = _tenantVatRegistered && _taxClassification == TaxClassifications.Vatable
                ? _taxRate
                : 0m;

            decimal netExVat;
            decimal tax;
            decimal total;

            if (effectiveRate <= 0m)
            {
                netExVat = taxable;
                tax = 0m;
                total = taxable;
            }
            else if (_isTaxInclusive)
            {
                total = taxable;
                netExVat = Math.Round(taxable / (1m + effectiveRate / 100m), 2, MidpointRounding.AwayFromZero);
                tax = total - netExVat;
            }
            else
            {
                netExVat = taxable;
                tax = Math.Round(taxable * effectiveRate / 100m, 2, MidpointRounding.AwayFromZero);
                total = taxable + tax;
            }

            return (subtotal, netExVat, tax, total);
        }

        private void RecalculateTotals()
        {
            var (subtotal, netExVat, tax, total) = ComputeTotals();

            if (_paymentMethod == PaymentMethods.Cash && _chkAutoExact.Checked && !_userEditedReceived)
            {
                _programmaticReceived = true;
                _numReceived.Value = Math.Min(_numReceived.Maximum, total);
                _programmaticReceived = false;
            }

            _lblSubtotal.Text = _taxClassification != TaxClassifications.Vatable
                ? $"Subtotal ({_taxClassification}): {Theme.Money(subtotal)}"
                : _isTaxInclusive
                    ? $"Items: {Theme.Money(subtotal)}  (VATable Sales: {Theme.Money(netExVat)})"
                    : $"Subtotal: {Theme.Money(subtotal)}";

            _lblTax.Text = _taxClassification != TaxClassifications.Vatable || !_tenantVatRegistered
                ? $"VAT ({_taxClassification}): ₱0.00"
                : _isTaxInclusive
                    ? $"VAT ({_taxRate:0.##}% Incl.): {Theme.Money(tax)}"
                    : $"Tax ({_taxRate:0.##}%): {Theme.Money(tax)}";

            _lblTotal.Text = $"TOTAL: {Theme.Money(total)}";

            if (_paymentMethod == PaymentMethods.Credit)
            {
                _lblPaymentSummary.Text = _customer != null && _customer.CreditLimit > 0m
                    ? $"Credit Line Sale (AR)\nAvailable Credit: {Theme.Money(_customer.AvailableCredit)}"
                    : "Credit Line Sale (Charged to Accounts Receivable)";
                _lblPaymentSummary.ForeColor = Theme.Info;
                _lblChange.Text = $"Charged to Credit (AR): {Theme.Money(total)}";
                _lblChange.ForeColor = Theme.Info;
            }
            else if (_paymentMethod == PaymentMethods.Cash)
            {
                decimal change = Math.Max(0m, _numReceived.Value - total);
                _lblChange.Text = $"Change: {Theme.Money(change)}";
                _lblChange.ForeColor = _numReceived.Value >= total ? Theme.Success : Theme.Danger;
            }
            else
            {
                _lblPaymentSummary.Text = string.IsNullOrWhiteSpace(_paymentReference)
                    ? $"{_paymentMethod} Payment — Exact Total"
                    : $"{_paymentMethod} Payment\nRef #: {_paymentReference}";
                _lblPaymentSummary.ForeColor = Theme.Text;
                _lblChange.Text = $"Settled ({_paymentMethod}): {Theme.Money(total)}";
                _lblChange.ForeColor = Theme.Success;
            }
        }

        private void OnConfirmSale(object? sender, EventArgs e)
        {
            _grid.EndEdit();

            if (_lines.Count == 0)
            {
                Dialogs.Warn(this, "Cart cannot be empty.");
                return;
            }

            foreach (var line in _lines)
            {
                if (line.Quantity <= 0m)
                {
                    Dialogs.Warn(this, $"Quantity must be greater than zero for '{line.Product.ProductName}'.");
                    return;
                }
                if (line.Quantity > line.Product.QuantityOnHand)
                {
                    Dialogs.Warn(this, $"Insufficient stock for '{line.Product.ProductName}'. Available: {line.Product.QuantityOnHand:0.##}.");
                    return;
                }
            }

            var (subtotal, _, _, total) = ComputeTotals();
            if (_discount > subtotal)
            {
                Dialogs.Warn(this, $"Applied discount ({Theme.Money(_discount)}) exceeds the order subtotal ({Theme.Money(subtotal)}). Adjust item quantities or reduce the discount.");
                return;
            }

            if (_paymentMethod == PaymentMethods.Credit)
            {
                if (_customer == null)
                {
                    Dialogs.Warn(this, "Please select a customer before completing a Credit sale.");
                    return;
                }
                if (_customer.CreditHold)
                {
                    Dialogs.Warn(this, $"Customer '{_customer.CustomerName}' is currently on Credit Hold.");
                    return;
                }
                if (_customer.CreditLimit > 0m && _customer.OpenArBalance + total > _customer.CreditLimit)
                {
                    Dialogs.Warn(this, $"Credit limit exceeded for '{_customer.CustomerName}'.\nLimit: {Theme.Money(_customer.CreditLimit)} | Open AR: {Theme.Money(_customer.OpenArBalance)} | Order Total: {Theme.Money(total)}");
                    return;
                }
                FinalReceivedAmount = 0m;
            }
            else if (_paymentMethod == PaymentMethods.Cash)
            {
                if (!UiKit.TryCommitNumber(_numReceived, "Amount Received", out decimal receivedAmt, this))
                    return;
                if (receivedAmt < total)
                {
                    Dialogs.Warn(this, $"Amount received ({Theme.Money(receivedAmt)}) is less than total ({Theme.Money(total)}).");
                    _numReceived.Focus();
                    return;
                }
                FinalReceivedAmount = receivedAmt;
            }
            else
            {
                FinalReceivedAmount = total;
            }

            ResultItems = _lines
                .Select(l => new SaleCartLineInput(l.Product, l.Quantity))
                .ToList();

            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
