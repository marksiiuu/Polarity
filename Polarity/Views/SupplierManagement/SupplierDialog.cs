using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    [System.ComponentModel.DesignerCategory("Code")]
    internal sealed class SupplierDialog : DialogBase
    {
        private readonly SalesApiService _api = new();
        private readonly Supplier? _editing;
        private readonly TextBox _code = UiKit.TextBox("Auto-generated (SUP-0001)", 400);
        private readonly TextBox _name = UiKit.TextBox("Supplier company name", 400);
        private readonly TextBox _person = UiKit.TextBox("Contact person", 400);
        private readonly TextBox _phone = UiKit.ContactBox("09XXXXXXXXX (11 digits)", 400);
        private readonly TextBox _email = UiKit.TextBox("Email address", 400);
        private readonly TextBox _tin = UiKit.TextBox("TIN # (optional)", 220);
        private readonly NumericUpDown _numCreditLimit = UiKit.Number(0, 100000000m, 2, 190, 50000m);
        private readonly NumericUpDown _numTermsDays = UiKit.Number(0, 365, 0, 190);
        private readonly CheckBox _chkVatReg = new() { Text = "VAT-Registered Supplier (Eligible for Input VAT)", Checked = true, ForeColor = Theme.Gold, AutoSize = true };
        private readonly CheckBox _chkCreditHold = new() { Text = "Credit Hold (block credit Purchase Orders)", Checked = false, ForeColor = Theme.Warning, AutoSize = true, Margin = new Padding(0, 6, 0, 0) };
        private readonly Button _save;

        public SupplierDialog(Supplier? editing = null) : base(editing == null ? "Add Supplier" : $"Edit Supplier — {editing.SupplierCode}", 470, 655)
        {
            _editing = editing;
            _code.ReadOnly = true;
            _code.TabStop = false;
            _code.Text = editing?.SupplierCode ?? "Auto-generated (SUP-XXXX)";
            _numCreditLimit.Value = 50000m;
            _numTermsDays.Value = 30;

            var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            stack.Controls.Add(UiKit.Field("Supplier Code (Auto)", _code, 400));
            stack.Controls.Add(UiKit.Field("Supplier Name *", _name, 400));
            stack.Controls.Add(UiKit.Field("Contact Person", _person, 400));
            stack.Controls.Add(UiKit.Field("Contact Number", _phone, 400));
            stack.Controls.Add(UiKit.Field("Email Address", _email, 400));
            stack.Controls.Add(UiKit.Field("Supplier TIN", _tin, 400));

            var finRow = new FlowLayoutPanel { Width = 420, Height = 66, Margin = Padding.Empty, WrapContents = false };
            finRow.Controls.Add(UiKit.Field("Credit Limit (₱, 0 = none)", _numCreditLimit, 190));
            finRow.Controls.Add(UiKit.Field("Payment Terms (Days)", _numTermsDays, 190));
            stack.Controls.Add(finRow);
            stack.Controls.Add(_chkVatReg);
            stack.Controls.Add(_chkCreditHold);
            Body.Controls.Add(stack);

            if (editing != null)
            {
                _name.Text = editing.SupplierName;
                _person.Text = editing.ContactPerson ?? "";
                _phone.Text = editing.ContactNumber ?? "";
                _email.Text = editing.EmailAddress ?? "";
                _tin.Text = editing.TinNumber ?? "";
                _numCreditLimit.Value = Math.Clamp(editing.CreditLimit, _numCreditLimit.Minimum, _numCreditLimit.Maximum);
                _numTermsDays.Value = Math.Clamp(editing.PaymentTermsDays, 0, 365);
                _chkVatReg.Checked = editing.IsVatRegistered;
                _chkCreditHold.Checked = editing.CreditHold;
            }

            _save = AddFooterButton("Save", ButtonKind.Primary, OnSave);
            AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);
        }

        private async void OnSave(object? sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_name.Text))
            {
                Dialogs.Warn(this, "Supplier name is required.");
                return;
            }
            if (!UiKit.IsValidContact(_phone.Text))
            {
                Dialogs.Warn(this, "Contact number must be exactly 11 digits (numbers only).");
                return;
            }
            _save.Enabled = false;
            try
            {
                var payload = new Supplier
                {
                    SupplierCode = _editing == null ? "AUTO" : _editing.SupplierCode,
                    SupplierName = _name.Text.Trim(),
                    ContactPerson = _person.Text.Trim(),
                    ContactNumber = _phone.Text.Trim(),
                    EmailAddress = _email.Text.Trim(),
                    TinNumber = _tin.Text.Trim(),
                    CreditLimit = _numCreditLimit.Value,
                    PaymentTermsDays = (int)_numTermsDays.Value,
                    CreditHold = _chkCreditHold.Checked,
                    IsVatRegistered = _chkVatReg.Checked,
                    IsActive = _editing?.IsActive ?? true
                };
                if (_editing == null)
                {
                    var created = await _api.AddSupplierAsync(payload);
                    Dialogs.Info(this, $"Supplier added with code {created.SupplierCode}.");
                }
                else
                {
                    await _api.UpdateSupplierAsync(_editing.SupplierId, payload);
                }
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to save supplier.", ex); }
            finally { _save.Enabled = true; }
        }
    }
}

