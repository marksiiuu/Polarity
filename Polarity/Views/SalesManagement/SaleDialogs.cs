using System.Drawing;
using System.Windows.Forms;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    [System.ComponentModel.DesignerCategory("Code")]
    public class SaleDetailDialog : DialogBase
    {
        private readonly SalesApiService _api = new();
        private readonly int _saleId;
        private readonly bool _canVoidOrReturn;
        private SaleDetailDto? _detail;

        private readonly Panel _metaCard;
        private readonly Label _lblMeta;
        private readonly DataGridView _dgvItems;
        private readonly Button _btnPrint;
        private readonly Button _btnReturn;
        private readonly Button _btnVoid;

        public bool Changed { get; private set; }

        public SaleDetailDialog(int saleId) : base("Sale Details", 880, 580)
        {
            _saleId = saleId;
            _canVoidOrReturn = Session.IsManagerOrAbove;

            _metaCard = new Panel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BackColor = Theme.CardAlt,
                Padding = new Padding(14, 10, 14, 10)
            };
            _lblMeta = UiKit.Label("Loading…", 9.5f, Theme.Muted);
            _lblMeta.UseMnemonic = false;
            _lblMeta.AutoSize = true;
            _lblMeta.BackColor = Theme.CardAlt;
            _metaCard.Controls.Add(_lblMeta);

            void SyncMetaWidth()
            {
                if (_metaCard.ClientSize.Width <= 0) return;
                _lblMeta.MaximumSize = new Size(Math.Max(360, _metaCard.ClientSize.Width - 28), 0);
            }
            _metaCard.SizeChanged += (_, _) => SyncMetaWidth();
            _metaCard.HandleCreated += (_, _) => SyncMetaWidth();

            var spacer = new Panel { Dock = DockStyle.Top, Height = 10, BackColor = Theme.Navy };

            _dgvItems = UiKit.Grid();
            _dgvItems.Columns.Add("Code", "SKU");
            _dgvItems.Columns.Add("Name", "Product");
            _dgvItems.Columns.Add("Price", "Unit Price");
            _dgvItems.Columns.Add("Qty", "Qty");
            _dgvItems.Columns.Add("Returned", "Returned");
            _dgvItems.Columns.Add("Total", "Line Total");
            UiKit.ConfigureAuditGrid(_dgvItems,
                ("Code", 82f, 95, false),
                ("Name", 210f, 200, true),
                ("Price", 95f, 100, false),
                ("Qty", 54f, 58, false),
                ("Returned", 66f, 74, false),
                ("Total", 98f, 105, false));
            UiKit.EnableRowDetailPreview(_dgvItems, "Sale Line Item");

            Body.Controls.Add(_dgvItems);
            Body.Controls.Add(spacer);
            Body.Controls.Add(_metaCard);

            _btnPrint = AddFooterButton("Print Receipt", ButtonKind.Primary, (_, _) =>
            {
                if (_detail != null) ReceiptPrinter.ShowPreview(this, _detail.Sale);
            }, 135);

            _btnReturn = AddFooterButton("Process Return", ButtonKind.Secondary, OnReturn, 135);
            _btnVoid = AddFooterButton("Void Sale", ButtonKind.Danger, OnVoid, 115);
            AddFooterButton("Close", ButtonKind.Secondary, (_, _) => Close());

            _btnReturn.Visible = false;
            _btnVoid.Visible = false;

            Load += async (_, _) => await ReloadAsync();
        }

        private async Task ReloadAsync()
        {
            try
            {
                _detail = await _api.GetSaleAsync(_saleId);
                var s = _detail.Sale;
                Text = $"Sale {s.SaleNumber} — {s.Status}";

                bool isVatIncl = s.IsTaxInclusive || (s.TaxAmount > 0 && s.Total <= s.Subtotal - s.DiscountAmount + 0.01m);
                string cls = string.IsNullOrWhiteSpace(s.TaxClassification) ? TaxClassifications.Vatable : s.TaxClassification;
                string taxLabel = cls != TaxClassifications.Vatable
                    ? $"VAT ({cls})"
                    : isVatIncl ? $"VAT ({s.TaxRate:0.##}% Incl.)" : $"Tax ({s.TaxRate:0.##}% Excl.)";
                _lblMeta.Text =
                    $"Invoice: {s.SaleNumber}   |   Date: {s.SaleDate.ToLocalTime():yyyy-MM-dd HH:mm}   |   Cashier: {s.CashierName}\n" +
                    $"Customer: {s.CustomerName ?? "Walk-in"}   |   Payment: {s.PaymentMethod}   |   Status: {s.Status}\n" +
                    $"Subtotal: {Theme.Money(s.Subtotal)}   |   Discount: {Theme.Money(s.DiscountAmount)}   |   {taxLabel}: {Theme.Money(s.TaxAmount)}\n" +
                    $"Total: {Theme.Money(s.Total)}   |   Refunded: {Theme.Money(s.RefundedAmount)}";

                _dgvItems.Rows.Clear();
                foreach (var it in s.Items)
                {
                    _dgvItems.Rows.Add(
                        it.ProductCode,
                        it.ProductName,
                        Theme.Money(it.UnitPrice),
                        it.Quantity.ToString("0.##"),
                        it.ReturnedQuantity.ToString("0.##"),
                        Theme.Money(it.LineTotal));
                }

                bool hasReturnable = s.Items.Any(i => i.Quantity > i.ReturnedQuantity);
                _btnVoid.Visible = _canVoidOrReturn && s.Status == SaleStatus.Completed && s.RefundedAmount == 0;
                _btnReturn.Visible = _canVoidOrReturn && s.Status != SaleStatus.Voided && s.Status != SaleStatus.Returned && hasReturnable;
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Unable to load sale details.", ex);
            }
        }

        private async void OnVoid(object? sender, EventArgs e)
        {
            if (_detail == null) return;
            var reason = Dialogs.Prompt(this, "Void Sale", "Reason for cancelling / voiding this sale:");
            if (reason == null) return;

            if (!Dialogs.Confirm(this,
                $"Void sale {_detail.Sale.SaleNumber}?\nThis will restore all item quantities to inventory and reverse the income entry.",
                "Confirm Void", destructive: true))
                return;

            try
            {
                await _api.VoidSaleAsync(_saleId, reason);
                Changed = true;
                Dialogs.Info(this, "Sale voided and stock restored.");
                await ReloadAsync();
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Unable to void sale.", ex);
            }
        }

        private async void OnReturn(object? sender, EventArgs e)
        {
            if (_detail == null) return;
            using var dlg = new SaleReturnDialog(_detail.Sale);
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                Changed = true;
                await ReloadAsync();
            }
        }
    }

    [System.ComponentModel.DesignerCategory("Code")]
    public class SaleReturnDialog : DialogBase
    {
        private readonly SalesApiService _api = new();
        private readonly Sale _sale;
        private readonly DataGridView _grid;
        private readonly TextBox _txtReason;
        private readonly Button _btnSubmit;

        public SaleReturnDialog(Sale sale) : base($"Return Items — {sale.SaleNumber}", 700, 480)
        {
            _sale = sale;

            _grid = UiKit.Grid();
            _grid.ReadOnly = false;
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "SaleItemId", Visible = false });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Product", HeaderText = "Product", ReadOnly = true, FillWeight = 150 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Returnable", HeaderText = "Max Returnable", ReadOnly = true, FillWeight = 75 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ReturnQty", HeaderText = "Return Qty", FillWeight = 70 });
            _grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Restock", HeaderText = "Restock?", FillWeight = 60 });

            foreach (var it in sale.Items.Where(i => i.Quantity > i.ReturnedQuantity))
            {
                decimal max = it.Quantity - it.ReturnedQuantity;
                _grid.Rows.Add(it.SaleItemId, it.ProductName, max.ToString("0.##"), "0", true);
            }

            _txtReason = UiKit.TextBox("e.g. Defective unit, wrong model", 640);
            var fReason = UiKit.Field("Return Reason (required)", _txtReason, 640);
            fReason.Dock = DockStyle.Bottom;

            Body.Controls.Add(_grid);
            Body.Controls.Add(fReason);

            _btnSubmit = AddFooterButton("Confirm Return", ButtonKind.Primary, OnSubmit, 145);
            AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);
        }

        private async void OnSubmit(object? sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_txtReason.Text))
            {
                Dialogs.Warn(this, "Please enter a return reason.");
                return;
            }

            var items = new List<CreateReturnItemRequest>();
            foreach (DataGridViewRow row in _grid.Rows)
            {
                if (!decimal.TryParse(row.Cells["ReturnQty"].Value?.ToString(), out decimal qty) || qty < 0)
                {
                    Dialogs.Warn(this, "Return quantities must be valid non-negative numbers.");
                    return;
                }
                if (qty == 0) continue;

                decimal max = decimal.Parse(row.Cells["Returnable"].Value!.ToString()!);
                if (qty > max)
                {
                    Dialogs.Warn(this, $"Cannot return {qty:0.##} of '{row.Cells["Product"].Value}'. Max: {max:0.##}.");
                    return;
                }

                items.Add(new CreateReturnItemRequest
                {
                    SaleItemId = Convert.ToInt32(row.Cells["SaleItemId"].Value),
                    Quantity = qty,
                    Restock = Convert.ToBoolean(row.Cells["Restock"].Value ?? true)
                });
            }

            if (items.Count == 0)
            {
                Dialogs.Warn(this, "Enter a return quantity greater than 0 for at least one item.");
                return;
            }

            _btnSubmit.Enabled = false;
            try
            {
                var ret = await _api.CreateReturnAsync(_sale.SaleId, new CreateReturnRequest
                {
                    Reason = _txtReason.Text.Trim(),
                    Items = items
                });
                Dialogs.Info(this, $"Return {ret.ReturnNumber} processed.\nRefund: {Theme.Money(ret.RefundAmount)}");
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Unable to process return.", ex);
            }
            finally
            {
                _btnSubmit.Enabled = true;
            }
        }
    }
}

