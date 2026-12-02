using System.Drawing;
using System.Windows.Forms;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.WinForms.Services;

namespace Polarity.WinForms.Ui
{
    public class RecordExpenseDialog : DialogBase
    {
        private readonly FinanceApiService _api = new();
        private readonly string _clientRef = Guid.NewGuid().ToString("N");
        private readonly ComboBox _cboCategory = UiKit.Combo(400);
        private readonly NumericUpDown _numAmount = UiKit.Number(0.01m, 100000000m, 2, 190);
        private readonly ComboBox _cboMethod = UiKit.Combo(190);
        private readonly DateTimePicker _dtDate = UiKit.DatePicker(190);
        private readonly TextBox _txtRef = UiKit.TextBox("OR / Receipt # (optional)", 190);
        private readonly TextBox _txtDesc = UiKit.TextBox("Description of expense", 400);
        private readonly Button _btnSave;

        public RecordExpenseDialog() : base("Record Expense", 470, 440)
        {
            _cboMethod.Items.AddRange(PaymentMethods.All);
            _cboMethod.SelectedIndex = 0;

            var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            stack.Controls.Add(UiKit.Field("Expense Category *", _cboCategory, 400));

            var row1 = new FlowLayoutPanel { Width = 420, Height = 66, Margin = Padding.Empty, WrapContents = false };
            row1.Controls.Add(UiKit.Field("Amount (₱) *", _numAmount, 190));
            row1.Controls.Add(UiKit.Field("Payment Method", _cboMethod, 190));

            var row2 = new FlowLayoutPanel { Width = 420, Height = 66, Margin = Padding.Empty, WrapContents = false };
            row2.Controls.Add(UiKit.Field("Date", _dtDate, 190));
            row2.Controls.Add(UiKit.Field("Reference #", _txtRef, 190));

            stack.Controls.Add(row1);
            stack.Controls.Add(row2);
            stack.Controls.Add(UiKit.Field("Description *", _txtDesc, 400));

            Body.Controls.Add(stack);

            _btnSave = AddFooterButton("Save Expense", ButtonKind.Primary, OnSave, 140);
            AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);

            Load += async (_, _) =>
            {
                _cboCategory.Items.AddRange(new object[] { "Utilities", "Rent", "Logistics & Delivery", "Office Supplies", "Equipment Maintenance", "Marketing", "Other" });
                try
                {
                    var custom = await _api.GetExpenseCategoriesAsync();
                    foreach (var c in custom)
                        if (!_cboCategory.Items.Contains(c.CategoryName))
                            _cboCategory.Items.Add(c.CategoryName);
                }
                catch { }
                _cboCategory.SelectedIndex = 0;
            };
        }

        private async void OnSave(object? sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_txtDesc.Text))
            {
                Dialogs.Warn(this, "Description is required.");
                return;
            }
            _btnSave.Enabled = false;
            try
            {
                await _api.RecordExpenseAsync(new RecordExpenseDto
                {
                    ClientReference = _clientRef,
                    Category = _cboCategory.SelectedItem?.ToString() ?? "Other",
                    Amount = _numAmount.Value,
                    PaymentMethod = _cboMethod.SelectedItem?.ToString() ?? PaymentMethods.Cash,
                    TransactionDate = _dtDate.Value,
                    Reference = _txtRef.Text.Trim(),
                    Description = _txtDesc.Text.Trim()
                });
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to record expense.", ex); }
            finally { _btnSave.Enabled = true; }
        }
    }

    public class CreateBalanceDialog : DialogBase
    {
        private readonly FinanceApiService _api = new();
        private readonly bool _isPayable;
        private readonly TextBox _txtParty = UiKit.TextBox("", 400);
        private readonly NumericUpDown _numAmount = UiKit.Number(0.01m, 100000000m, 2, 190);
        private readonly DateTimePicker _dtDue = UiKit.DatePicker(190);
        private readonly TextBox _txtNotes = UiKit.TextBox("Optional notes / invoice #", 400);
        private readonly Button _btnSave;

        public CreateBalanceDialog(bool isPayable)
            : base(isPayable ? "New Account Payable" : "New Account Receivable", 470, 380)
        {
            _isPayable = isPayable;
            _dtDue.Value = DateTime.Today.AddDays(30);

            var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            stack.Controls.Add(UiKit.Field(isPayable ? "Supplier Name *" : "Customer Name *", _txtParty, 400));

            var row = new FlowLayoutPanel { Width = 420, Height = 66, Margin = Padding.Empty, WrapContents = false };
            row.Controls.Add(UiKit.Field("Total Amount (₱) *", _numAmount, 190));
            row.Controls.Add(UiKit.Field("Due Date", _dtDue, 190));

            stack.Controls.Add(row);
            stack.Controls.Add(UiKit.Field("Notes", _txtNotes, 400));
            Body.Controls.Add(stack);

            _btnSave = AddFooterButton("Save", ButtonKind.Primary, OnSave);
            AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);
        }

        private async void OnSave(object? sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_txtParty.Text))
            {
                Dialogs.Warn(this, "Party name is required.");
                return;
            }
            _btnSave.Enabled = false;
            try
            {
                if (_isPayable)
                    await _api.CreatePayableAsync(new CreatePayableDto { SupplierName = _txtParty.Text.Trim(), TotalAmount = _numAmount.Value, DueDate = _dtDue.Value, Notes = _txtNotes.Text.Trim() });
                else
                    await _api.CreateReceivableAsync(new CreateReceivableDto { CustomerName = _txtParty.Text.Trim(), TotalAmount = _numAmount.Value, DueDate = _dtDue.Value, Notes = _txtNotes.Text.Trim() });
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to save record.", ex); }
            finally { _btnSave.Enabled = true; }
        }
    }

    public class RecordPaymentDialog : DialogBase
    {
        private readonly FinanceApiService _api = new();
        private readonly string _type;
        private readonly int _targetId;
        private readonly decimal _remaining;
        private readonly string _clientRef = Guid.NewGuid().ToString("N");

        private readonly NumericUpDown _numAmount = UiKit.Number(0.01m, 100000000m, 2, 190);
        private readonly ComboBox _cboMethod = UiKit.Combo(190);
        private readonly TextBox _txtRef = UiKit.TextBox("Check / transfer ref #", 400);
        private readonly Button _btnSave;

        public RecordPaymentDialog(string type, int targetId, string refNum, string party, decimal remaining)
            : base($"Record {type} Payment — {refNum}", 470, 350)
        {
            _type = type;
            _targetId = targetId;
            _remaining = remaining;

            _numAmount.Maximum = Math.Max(0.01m, remaining);
            _numAmount.Value = remaining;
            _cboMethod.Items.AddRange(PaymentMethods.All);
            _cboMethod.SelectedIndex = 0;

            var info = UiKit.Label($"{party}   •   Outstanding Balance: {Theme.Money(remaining)}", 10, Theme.Muted);
            info.Location = new Point(22, 6);

            var row = new FlowLayoutPanel { Location = new Point(22, 42), Width = 420, Height = 68, WrapContents = false };
            row.Controls.Add(UiKit.Field("Payment Amount (₱) *", _numAmount, 190));
            row.Controls.Add(UiKit.Field("Payment Method", _cboMethod, 190));

            var fRef = UiKit.Field("Reference #", _txtRef, 400);
            fRef.Location = new Point(22, 120);

            Body.Controls.Add(info);
            Body.Controls.Add(row);
            Body.Controls.Add(fRef);

            _btnSave = AddFooterButton("Confirm Payment", ButtonKind.Primary, OnSave, 150);
            AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);
        }

        private async void OnSave(object? sender, EventArgs e)
        {
            _btnSave.Enabled = false;
            try
            {
                var dto = new RecordPaymentDto
                {
                    ClientReference = _clientRef,
                    Amount = _numAmount.Value,
                    PaymentMethod = _cboMethod.SelectedItem?.ToString() ?? PaymentMethods.Cash,
                    Reference = _txtRef.Text.Trim()
                };
                if (_type == "AP") await _api.RecordPayablePaymentAsync(_targetId, dto);
                else await _api.RecordReceivablePaymentAsync(_targetId, dto);
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to record payment.", ex); }
            finally { _btnSave.Enabled = true; }
        }
    }
}

