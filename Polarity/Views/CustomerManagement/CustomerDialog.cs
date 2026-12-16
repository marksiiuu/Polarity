using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    [System.ComponentModel.DesignerCategory("Code")]
    internal sealed class CustomerDialog : DialogBase
    {
        private readonly SalesApiService _api = new();
        private readonly Customer? _editing;
        private readonly TextBox _code = UiKit.TextBox("Auto-generated (CUS-0001)", 400);
        private readonly TextBox _name = UiKit.NameBox("Full name (letters only)", 400);
        private readonly TextBox _phone = UiKit.ContactBox("09XXXXXXXXX (11 digits)", 400);
        private readonly TextBox _email = UiKit.TextBox("Email address", 400);
        private readonly TextBox _address = UiKit.TextBox("Address", 400);
        private readonly NumericUpDown _numCreditLimit = UiKit.Number(0, 100000000m, 2, 190, 50000m);
        private readonly NumericUpDown _numTermsDays = UiKit.Number(0, 365, 0, 190);
        private readonly CheckBox _chkCreditHold = new() { Text = "Credit Hold (block credit POS/AR orders)", Checked = false, ForeColor = Theme.Warning, AutoSize = true, Margin = new Padding(0, 6, 0, 0) };
        private readonly Button _save;

        public CustomerDialog(Customer? editing = null) : base(editing == null ? "Add Customer" : $"Edit Customer — {editing.CustomerCode}", 470, 560)
        {
            _editing = editing;
            _code.ReadOnly = true;
            _code.TabStop = false;
            _code.Text = editing?.CustomerCode ?? "Auto-generated (CUS-XXXX)";
            _numCreditLimit.Value = 50000m;
            _numTermsDays.Value = 30;

            var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            stack.Controls.Add(UiKit.Field("Customer Code (Auto)", _code, 400));
            stack.Controls.Add(UiKit.Field("Customer Full Name *", _name, 400));
            stack.Controls.Add(UiKit.Field("Contact Number", _phone, 400));
            stack.Controls.Add(UiKit.Field("Email Address", _email, 400));
            stack.Controls.Add(UiKit.Field("Address", _address, 400));

            var finRow = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty, WrapContents = false };
            finRow.Controls.Add(UiKit.Field("Credit Limit (₱, 0 = none)", _numCreditLimit, 190));
            finRow.Controls.Add(UiKit.Field("Payment Terms (Days)", _numTermsDays, 190));
            stack.Controls.Add(finRow);
            stack.Controls.Add(_chkCreditHold);
            Body.Controls.Add(stack);

            if (editing != null)
            {
                _name.Text = editing.CustomerName;
                _phone.Text = editing.ContactNumber ?? "";
                _email.Text = editing.EmailAddress ?? "";
                _address.Text = editing.Address ?? "";
                _numCreditLimit.Value = Math.Clamp(editing.CreditLimit, _numCreditLimit.Minimum, _numCreditLimit.Maximum);
                _numTermsDays.Value = Math.Clamp(editing.PaymentTermsDays, 0, 365);
                _chkCreditHold.Checked = editing.CreditHold;
            }

            _save = AddFooterButton("Save", ButtonKind.Primary, OnSave);
            AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);
        }

        private async void OnSave(object? sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_name.Text))
            {
                Dialogs.Warn(this, "Customer full name is required.");
                return;
            }
            if (!UiKit.IsValidPersonName(_name.Text))
            {
                Dialogs.Warn(this, "Customer full name must contain letters only (numbers are not allowed).");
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
                var payload = new Customer
                {
                    CustomerCode = _editing == null ? "AUTO" : _editing.CustomerCode,
                    CustomerName = _name.Text.Trim(),
                    ContactNumber = _phone.Text.Trim(),
                    EmailAddress = _email.Text.Trim(),
                    Address = _address.Text.Trim(),
                    CreditLimit = _numCreditLimit.Value,
                    PaymentTermsDays = (int)_numTermsDays.Value,
                    CreditHold = _chkCreditHold.Checked,
                    IsActive = _editing?.IsActive ?? true
                };
                if (_editing == null)
                {
                    var created = await _api.AddCustomerAsync(payload);
                    Dialogs.Info(this, $"Customer added with code {created.CustomerCode}.");
                }
                else
                {
                    await _api.UpdateCustomerAsync(_editing.CustomerId, payload);
                }
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to save customer.", ex); }
            finally { _save.Enabled = true; }
        }
    }
}

