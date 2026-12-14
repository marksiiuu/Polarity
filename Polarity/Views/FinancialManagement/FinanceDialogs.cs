using System.Drawing;
using System.Windows.Forms;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    [System.ComponentModel.DesignerCategory("Code")]
    public class RecordExpenseDialog : DialogBase
    {
        private readonly FinanceApiService _api = new();
        private readonly string _clientRef = Guid.NewGuid().ToString("N");
        private readonly ComboBox _cboCategory = UiKit.Combo(400);
        private readonly NumericUpDown _numAmount = UiKit.Number(0.01m, 100000000m, 2, 190, 1000m);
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
                _cboCategory.Items.AddRange(new object[] { "Utilities", "Rent", "Logistics & Delivery", "Office Supplies", "Equipment Maintenance", "Marketing", "Tax Payment", "VAT Payment", "Other" });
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

    [System.ComponentModel.DesignerCategory("Code")]
    public class CreateBalanceDialog : DialogBase
    {
        private readonly FinanceApiService _api = new();
        private readonly bool _isPayable;
        private readonly TextBox _txtParty = UiKit.TextBox("", 400);
        private readonly NumericUpDown _numAmount = UiKit.Number(0.01m, 100000000m, 2, 190, 1000m);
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

    [System.ComponentModel.DesignerCategory("Code")]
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

    [System.ComponentModel.DesignerCategory("Code")]
    public class PayTaxDialog : DialogBase
    {
        private readonly FinanceApiService _api = new();
        private readonly string _clientRef = Guid.NewGuid().ToString("N");
        private readonly string _periodMode;
        private readonly string _fixedPeriodKey;
        private readonly string _fixedPeriodLabel;
        private DateTime _fromLocal;
        private DateTime _toLocalExclusive;

        private readonly Label _lblSummary;
        private readonly DateTimePicker _dtMonth;
        private readonly TextBox _txtPeriod = UiKit.TextBox("", 190);
        private readonly ComboBox _cboTaxType = UiKit.Combo(210);
        private readonly TextBox _txtAmountPayable = UiKit.TextBox("₱0.00", 190);
        private readonly NumericUpDown _numAmount = UiKit.Number(0.01m, 100000000m, 2, 210, 1000m);
        private readonly ComboBox _cboMethod = UiKit.Combo(190);
        private readonly DateTimePicker _dtDate = UiKit.DatePicker(210);
        private readonly TextBox _txtRef = UiKit.TextBox("BIR Form 2550M / eFPS Ref #", 190);
        private readonly TextBox _txtDoc = UiKit.TextBox("Receipt file name or OR reference", 315);
        private readonly TextBox _txtNotes = UiKit.TextBox("Tax payment / remittance notes", 415);
        private readonly Label _lblRecordedBy;
        private readonly Button _btnPay;

        private TaxWorkspaceDto? _workspace;

        public PayTaxDialog(DateTime selectedMonth, string defaultTaxType = "Net VAT Payable")
            : this(
                new DateTime(selectedMonth.Year, selectedMonth.Month, 1),
                new DateTime(selectedMonth.Year, selectedMonth.Month, 1).AddMonths(1),
                "Monthly",
                $"{selectedMonth:yyyy-MM}",
                $"{selectedMonth:MMMM yyyy}",
                defaultTaxType)
        {
        }

        public PayTaxDialog(
            DateTime fromLocal,
            DateTime toLocalExclusive,
            string periodMode,
            string periodKey,
            string periodLabel,
            string defaultTaxType = "Net VAT Payable")
            : base("Record Tax Payment (VAT & Income Tax)", 515, 675)
        {
            _periodMode = string.IsNullOrWhiteSpace(periodMode) ? "Monthly" : periodMode;
            _fromLocal = fromLocal.Date;
            _toLocalExclusive = toLocalExclusive.Date > _fromLocal ? toLocalExclusive.Date : _fromLocal.AddDays(1);
            _fixedPeriodKey = string.IsNullOrWhiteSpace(periodKey) ? $"{_fromLocal:yyyy-MM}" : periodKey;
            _fixedPeriodLabel = string.IsNullOrWhiteSpace(periodLabel) ? $"{_fromLocal:MMMM yyyy}" : periodLabel;

            _dtMonth = new DateTimePicker
            {
                Format = DateTimePickerFormat.Custom,
                CustomFormat = "MMMM yyyy",
                ShowUpDown = true,
                Font = Theme.Body,
                Width = 190,
                Value = new DateTime(_fromLocal.Year, _fromLocal.Month, 1),
                Margin = new Padding(0, 0, 10, 0),
                Visible = _periodMode == "Monthly"
            };
            _dtMonth.ValueChanged += async (_, _) =>
            {
                _fromLocal = new DateTime(_dtMonth.Value.Year, _dtMonth.Value.Month, 1);
                _toLocalExclusive = _fromLocal.AddMonths(1);
                await LoadBalancesAsync();
            };

            _txtPeriod.Text = $"{_fixedPeriodLabel} ({_fixedPeriodKey})";
            _txtPeriod.ReadOnly = true;
            _txtPeriod.BackColor = Theme.Card;
            _txtPeriod.ForeColor = Theme.Gold;
            _txtPeriod.Visible = _periodMode != "Monthly";

            _txtAmountPayable.ReadOnly = true;
            _txtAmountPayable.BackColor = Theme.Card;
            _txtAmountPayable.ForeColor = Theme.Text;

            _lblSummary = UiKit.Label("Calculating tax balances…", 9.2f, Theme.Muted);
            _lblSummary.MaximumSize = new Size(425, 0);
            _lblSummary.AutoSize = true;

            var summaryBox = new Panel
            {
                Width = 445,
                Height = 134,
                BackColor = Theme.CardAlt,
                Padding = new Padding(12, 10, 12, 10),
                Margin = new Padding(0, 0, 0, 12)
            };
            _lblSummary.Dock = DockStyle.Fill;
            summaryBox.Controls.Add(_lblSummary);

            _cboTaxType.Items.AddRange(new object[]
            {
                "Net VAT Payable",
                "Corporate Income Tax"
            });
            _cboTaxType.SelectedIndex = defaultTaxType.Contains("Corporate", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
            _cboTaxType.SelectedIndexChanged += (_, _) => ApplySelectedBalance();

            _cboMethod.Items.AddRange(PaymentMethods.All);
            _cboMethod.SelectedIndex = 0;

            var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            stack.Controls.Add(summaryBox);

            var periodHost = new Panel { Width = 190, Height = 30, Margin = new Padding(0, 0, 10, 0) };
            _dtMonth.Dock = DockStyle.Fill;
            _txtPeriod.Dock = DockStyle.Fill;
            periodHost.Controls.Add(_dtMonth);
            periodHost.Controls.Add(_txtPeriod);

            var rowPeriod = new FlowLayoutPanel { Width = 445, Height = 66, Margin = Padding.Empty, WrapContents = false };
            rowPeriod.Controls.Add(UiKit.Field("Tax Period *", periodHost, 190));
            rowPeriod.Controls.Add(UiKit.Field("Tax Type *", _cboTaxType, 210));

            var rowAmounts = new FlowLayoutPanel { Width = 445, Height = 66, Margin = Padding.Empty, WrapContents = false };
            rowAmounts.Controls.Add(UiKit.Field("Amount Payable (Due)", _txtAmountPayable, 190));
            rowAmounts.Controls.Add(UiKit.Field("Actual Paid (₱) *", _numAmount, 210));

            var rowPay = new FlowLayoutPanel { Width = 445, Height = 66, Margin = Padding.Empty, WrapContents = false };
            rowPay.Controls.Add(UiKit.Field("Payment Method *", _cboMethod, 190));
            rowPay.Controls.Add(UiKit.Field("Payment Date *", _dtDate, 210));

            var docPanel = new FlowLayoutPanel { Width = 415, Height = 32, Margin = Padding.Empty, WrapContents = false };
            _txtDoc.Margin = new Padding(0, 0, 8, 0);
            var btnBrowse = UiKit.Button("Browse…", ButtonKind.Secondary, 90, (_, _) =>
            {
                using var ofd = new OpenFileDialog
                {
                    Title = "Select Supporting Receipt or BIR Document",
                    Filter = "Documents & Images|*.pdf;*.png;*.jpg;*.jpeg;*.txt;*.xlsx;*.csv|All Files|*.*"
                };
                if (ofd.ShowDialog(this) == DialogResult.OK)
                    _txtDoc.Text = System.IO.Path.GetFileName(ofd.FileName);
            });
            docPanel.Controls.Add(_txtDoc);
            docPanel.Controls.Add(btnBrowse);

            var rowRef = new FlowLayoutPanel { Width = 445, Height = 66, Margin = Padding.Empty, WrapContents = false };
            rowRef.Controls.Add(UiKit.Field("BIR Reference / Confirmation #", _txtRef, 220));
            _lblRecordedBy = UiKit.Label($"Recorded By: {Session.Current?.FullName ?? "Authenticated User"}", 9f, Theme.Muted);
            _lblRecordedBy.Padding = new Padding(8, 22, 0, 0);
            _lblRecordedBy.AutoSize = true;
            rowRef.Controls.Add(_lblRecordedBy);

            stack.Controls.Add(rowPeriod);
            stack.Controls.Add(rowAmounts);
            stack.Controls.Add(rowPay);
            stack.Controls.Add(rowRef);
            stack.Controls.Add(UiKit.Field("Supporting Receipt / Document", docPanel, 415));
            stack.Controls.Add(UiKit.Field("Notes / Remarks", _txtNotes, 415));
            Body.Controls.Add(stack);

            _btnPay = AddFooterButton("Record Payment", ButtonKind.Primary, OnPay, 185);
            AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);

            Load += async (_, _) => await LoadBalancesAsync();
        }

        private string CurrentPeriodKey =>
            _periodMode == "Monthly" ? $"{_dtMonth.Value:yyyy-MM}" : _fixedPeriodKey;

        private string CurrentPeriodLabel =>
            _periodMode == "Monthly" ? $"{_dtMonth.Value:MMMM yyyy}" : _fixedPeriodLabel;

        private async Task LoadBalancesAsync()
        {
            _btnPay.Enabled = false;
            _lblSummary.ForeColor = Theme.Muted;
            _lblSummary.Text = $"Calculating tax liabilities for {CurrentPeriodLabel}…";

            try
            {
                _workspace = await _api.GetTaxWorkspaceAsync(_fromLocal, _toLocalExclusive, _periodMode, CurrentPeriodKey, CurrentPeriodLabel);
                ApplySelectedBalance();
            }
            catch (Exception ex)
            {
                _lblSummary.ForeColor = Theme.Danger;
                _lblSummary.Text = "Unable to compute tax balances: " + ex.Message;
            }
        }

        private void ApplySelectedBalance()
        {
            string pLabel = CurrentPeriodLabel;
            bool isVat = _cboTaxType.SelectedIndex == 0;
            _txtNotes.Text = isVat
                ? $"Net VAT remittance for {pLabel}"
                : $"Corporate Income Tax payment for {pLabel}";

            if (_workspace == null) return;
            var s = _workspace.Summary;

            decimal assessed = isVat ? s.NetVatPayable : s.CorporateTaxExpense;
            decimal paid = isVat ? s.VatPaid : s.CorporateTaxPaid;
            decimal due = isVat ? s.RemainingVatPayable : s.RemainingCorporateTaxPayable;
            _txtAmountPayable.Text = Theme.Money(due);

            string statusLine;
            if (paid > 0 && due <= 0)
            {
                _lblSummary.ForeColor = Theme.Success;
                statusLine = $"STATUS: PAID IN FULL for {pLabel} ({Theme.Money(paid)} recorded).";
                _numAmount.Maximum = 100000000m;
                _numAmount.Value = 1000m;
                _numAmount.Enabled = false;
                _btnPay.Enabled = false;
                _btnPay.Text = "Already Paid";
            }
            else if (due <= 0)
            {
                _lblSummary.ForeColor = Theme.Warning;
                statusLine = isVat
                    ? (s.AvailableVatCredit > 0
                        ? $"STATUS: NO VAT DUE — Available Input VAT Credit: {Theme.Money(s.AvailableVatCredit)}."
                        : $"STATUS: NO VAT DUE for {pLabel} ({s.VatRegistrationStatus}).")
                    : $"STATUS: NO CORPORATE TAX DUE for {pLabel} (Operating Income ≤ ₱0).";
                _numAmount.Maximum = 100000000m;
                _numAmount.Value = 1000m;
                _numAmount.Enabled = false;
                _btnPay.Enabled = false;
                _btnPay.Text = "No Balance Due";
            }
            else
            {
                _lblSummary.ForeColor = Theme.Text;
                statusLine = $"STATUS: UNPAID BALANCE — {Theme.Money(due)} remaining for {pLabel}.";
                _numAmount.Maximum = Math.Max(0.01m, due);
                _numAmount.Value = Math.Clamp(due, _numAmount.Minimum, _numAmount.Maximum);
                _numAmount.Enabled = true;
                _btnPay.Enabled = true;
                _btnPay.Text = isVat ? "Record VAT Payment" : "Record Tax Payment";
            }

            _lblSummary.Text =
                $"{statusLine}\n" +
                $"VAT ({s.VatRegistrationStatus} {s.EffectiveVatRatePercent:0.##}%): Out {Theme.Money(s.OutputVat)} − In {Theme.Money(s.EligibleInputVat)} ± Adj {Theme.Money(s.TaxAdjustments)} = Due {Theme.Money(s.NetVatPayable)} | Paid {Theme.Money(s.VatPaid)} | Unpaid {Theme.Money(s.RemainingVatPayable)}\n" +
                $"Corporate Tax ({s.CorporateTaxRatePercent:0.##}% of {Theme.Money(s.OperatingIncome)}): Due {Theme.Money(s.CorporateTaxExpense)} | Paid {Theme.Money(s.CorporateTaxPaid)} | Unpaid {Theme.Money(s.RemainingCorporateTaxPayable)}";
        }

        private async void OnPay(object? sender, EventArgs e)
        {
            if (_workspace == null) return;
            string taxType = _cboTaxType.SelectedIndex == 0 ? "Net VAT Payable" : "Corporate Income Tax";

            _btnPay.Enabled = false;
            try
            {
                var created = await _api.RecordTaxPaymentAsync(new CreateTaxPaymentDto
                {
                    ClientReference = _clientRef,
                    TaxType = taxType,
                    TaxPeriod = CurrentPeriodKey,
                    AmountPaid = _numAmount.Value,
                    PaymentDate = _dtDate.Value,
                    PaymentMethod = _cboMethod.SelectedItem?.ToString() ?? PaymentMethods.Cash,
                    BirReferenceNumber = string.IsNullOrWhiteSpace(_txtRef.Text) ? null : _txtRef.Text.Trim(),
                    SupportingDocument = string.IsNullOrWhiteSpace(_txtDoc.Text) ? null : _txtDoc.Text.Trim(),
                    Notes = string.IsNullOrWhiteSpace(_txtNotes.Text) ? null : _txtNotes.Text.Trim()
                });
                decimal remAfter = Math.Max(0m, created.AmountPayable - created.AmountPaid);
                Dialogs.Info(this, $"{taxType} payment {created.PaymentNumber} ({Theme.Money(created.AmountPaid)}) recorded.\nRemaining balance snapshot: {Theme.Money(remAfter)}.");
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to record tax payment.", ex); }
            finally { ApplySelectedBalance(); }
        }
    }

    [System.ComponentModel.DesignerCategory("Code")]
    public class TaxAdjustmentDialog : DialogBase
    {
        private readonly FinanceApiService _api = new();
        private readonly string _periodKey;
        private readonly TextBox _txtPeriod = UiKit.TextBox("", 190);
        private readonly ComboBox _cboType = UiKit.Combo(230);
        private readonly DateTimePicker _dtDate = UiKit.DatePicker(190);
        private readonly NumericUpDown _numSignedAmount = UiKit.Number(-100000000m, 100000000m, 2, 230, 0m);
        private readonly TextBox _txtRef = UiKit.TextBox("Memo / BIR adjustment ref #", 190);
        private readonly TextBox _txtReason = UiKit.TextBox("Reason for VAT adjustment (e.g. Prior VAT credit carry-over)", 430);
        private readonly Button _btnSave;

        public TaxAdjustmentDialog(string periodKey, string periodLabel)
            : base("Record VAT Tax Adjustment", 500, 420)
        {
            _periodKey = periodKey;
            _txtPeriod.Text = $"{periodLabel} ({periodKey})";
            _txtPeriod.ReadOnly = true;
            _txtPeriod.BackColor = Theme.Card;
            _txtPeriod.ForeColor = Theme.Gold;

            _cboType.Items.AddRange(new object[]
            {
                "Input VAT Credit Carry-Over",
                "Output VAT Adjustment",
                "Sales Return VAT Adjustment",
                "Withholding / BIR Adjustment",
                "Other Tax Adjustment"
            });
            _cboType.SelectedIndex = 0;

            var hint = UiKit.Label(
                "Enter negative (-) amount to reduce Net VAT Payable (e.g., Input VAT credit carry-over) or positive (+) to increase Net VAT Payable.",
                9f, Theme.Muted);
            hint.MaximumSize = new Size(430, 0);
            hint.AutoSize = true;
            hint.Margin = new Padding(0, 0, 0, 10);

            var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            stack.Controls.Add(hint);

            var row1 = new FlowLayoutPanel { Width = 440, Height = 66, Margin = Padding.Empty, WrapContents = false };
            row1.Controls.Add(UiKit.Field("Tax Period", _txtPeriod, 190));
            row1.Controls.Add(UiKit.Field("Adjustment Type *", _cboType, 230));

            var row2 = new FlowLayoutPanel { Width = 440, Height = 66, Margin = Padding.Empty, WrapContents = false };
            row2.Controls.Add(UiKit.Field("Adjustment Date", _dtDate, 190));
            row2.Controls.Add(UiKit.Field("Signed Amount (₱, + / -) *", _numSignedAmount, 230));

            stack.Controls.Add(row1);
            stack.Controls.Add(row2);
            stack.Controls.Add(UiKit.Field("Reference #", _txtRef, 430));
            stack.Controls.Add(UiKit.Field("Reason *", _txtReason, 430));
            Body.Controls.Add(stack);

            _btnSave = AddFooterButton("Save Adjustment", ButtonKind.Primary, OnSave, 165);
            AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);
        }

        private async void OnSave(object? sender, EventArgs e)
        {
            if (_numSignedAmount.Value == 0m)
            {
                Dialogs.Warn(this, "Signed adjustment amount cannot be zero.");
                return;
            }
            if (string.IsNullOrWhiteSpace(_txtReason.Text))
            {
                Dialogs.Warn(this, "Reason is required.");
                return;
            }
            _btnSave.Enabled = false;
            try
            {
                await _api.RecordTaxAdjustmentAsync(new CreateTaxAdjustmentDto
                {
                    TaxPeriod = _periodKey,
                    AdjustmentDate = _dtDate.Value,
                    AdjustmentType = _cboType.SelectedItem?.ToString() ?? "Other Tax Adjustment",
                    SignedAmount = _numSignedAmount.Value,
                    Reference = string.IsNullOrWhiteSpace(_txtRef.Text) ? null : _txtRef.Text.Trim(),
                    Reason = _txtReason.Text.Trim()
                });
                Dialogs.Info(this, "Tax adjustment recorded.");
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to record tax adjustment.", ex); }
            finally { _btnSave.Enabled = true; }
        }
    }

    [System.ComponentModel.DesignerCategory("Code")]
    public class TaxSettingsDialog : DialogBase
    {
        private readonly FinanceApiService _api = new();
        private readonly NumericUpDown _numRate = UiKit.Number(0m, 100m, 2, 160);
        private readonly Button _btnSave;

        public TaxSettingsDialog() : base("Corporate Tax Rate Settings", 450, 290)
        {
            var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            var hint = UiKit.Label(
                "Applied to positive Operating Income (EBIT) in Financial Statements & Tax.\nUse the Tax Configuration tab inside Finance Management for full VAT & rate history.",
                9f, Theme.Muted);
            hint.MaximumSize = new Size(395, 0);
            hint.AutoSize = true;
            hint.Margin = new Padding(0, 0, 0, 14);

            stack.Controls.Add(hint);
            stack.Controls.Add(UiKit.Field("Corporate Income Tax Rate (%) *", _numRate, 220));
            Body.Controls.Add(stack);

            _btnSave = AddFooterButton("Save Rate", ButtonKind.Primary, OnSave, 120);
            AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);

            Load += async (_, _) =>
            {
                try
                {
                    var s = await _api.GetTaxSettingsAsync();
                    _numRate.Value = Math.Clamp(s.CorporateTaxRatePercent, 0m, 100m);
                }
                catch { }
            };
        }

        private async void OnSave(object? sender, EventArgs e)
        {
            _btnSave.Enabled = false;
            try
            {
                await _api.UpdateTaxSettingsAsync(_numRate.Value);
                Dialogs.Info(this, $"Corporate income tax rate saved ({_numRate.Value:0.##}%).");
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to update tax settings.", ex); }
            finally { _btnSave.Enabled = true; }
        }
    }
}

