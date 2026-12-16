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
        private readonly TextBox _refText = UiKit.TextBox("OR / Receipt # (optional)", 190);
        private readonly TextBox _txtDesc = UiKit.TextBox("Description of expense", 400);
        private readonly CheckBox _chkShared = new() { Text = "Shared Head-Office Overhead (allocate across branches)", Checked = false, ForeColor = Theme.Gold, AutoSize = true, Margin = new Padding(0, 4, 0, 0) };
        private readonly Button _btnSave;

        public RecordExpenseDialog() : base("Record Expense", 470, 505)
        {
            _cboMethod.Items.AddRange(PaymentMethods.All);
            _cboMethod.SelectedIndex = 0;

            var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            stack.Controls.Add(UiKit.Field("Expense Category *", _cboCategory, 400));

            var row1 = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty, WrapContents = false };
            row1.Controls.Add(UiKit.Field("Amount (₱) *", _numAmount, 190));
            row1.Controls.Add(UiKit.Field("Payment Method", _cboMethod, 190));

            var row2 = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty, WrapContents = false };
            row2.Controls.Add(UiKit.Field("Date", _dtDate, 190));
            row2.Controls.Add(UiKit.Field("Reference #", _refText, 190));

            stack.Controls.Add(row1);
            stack.Controls.Add(row2);
            stack.Controls.Add(UiKit.Field("Description *", _txtDesc, 400));
            if (Session.IsModuleEnabled(ErpModules.Branches))
                stack.Controls.Add(_chkShared);

            Body.Controls.Add(stack);

            _btnSave = AddFooterButton("Save Expense", ButtonKind.Primary, OnSave, 140);
            AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);

            Load += async (_, _) =>
            {
                _cboCategory.Items.AddRange(new object[] { "Rent", "Utilities", "Transportation", "Maintenance", "Office Supplies", "Taxes", "Other Operating Expenses" });
                try
                {
                    var custom = await _api.GetExpenseCategoriesAsync();
                    foreach (var c in custom.Where(x => x.IsActive && !string.Equals(x.CategoryType, "Income", StringComparison.OrdinalIgnoreCase)))
                        if (!_cboCategory.Items.Contains(c.CategoryName))
                            _cboCategory.Items.Add(c.CategoryName);
                }
                catch { }
                if (_cboCategory.Items.Count > 0) _cboCategory.SelectedIndex = 0;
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
                    Category = _cboCategory.SelectedItem?.ToString() ?? "Other Operating Expenses",
                    Amount = _numAmount.Value,
                    PaymentMethod = _cboMethod.SelectedItem?.ToString() ?? PaymentMethods.Cash,
                    TransactionDate = _dtDate.Value,
                    Reference = _refText.Text.Trim(),
                    Description = _txtDesc.Text.Trim(),
                    BranchId = Session.ActiveBranchId,
                    IsSharedOverhead = _chkShared.Checked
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
        private readonly ComboBox _cboTerms = UiKit.Combo(190);
        private readonly TextBox _txtNotes = UiKit.TextBox("Optional notes / invoice #", 400);
        private readonly Button _btnSave;

        public CreateBalanceDialog(bool isPayable)
            : base(isPayable ? "New Account Payable" : "New Account Receivable", 470, 440)
        {
            _isPayable = isPayable;
            _cboTerms.Items.AddRange(new object[] { "Net 30", "Net 15", "Net 45", "Net 60", "COD (Same Day)" });
            _cboTerms.SelectedIndex = 0;
            _cboTerms.SelectedIndexChanged += (_, _) =>
            {
                int days = _cboTerms.SelectedIndex switch { 1 => 15, 2 => 45, 3 => 60, 4 => 0, _ => 30 };
                _dtDue.Value = DateTime.Today.AddDays(days);
            };
            _dtDue.Value = DateTime.Today.AddDays(30);

            var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            stack.Controls.Add(UiKit.Field(isPayable ? "Supplier Name *" : "Customer Name *", _txtParty, 400));

            var row = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty, WrapContents = false };
            row.Controls.Add(UiKit.Field("Total Amount (₱) *", _numAmount, 190));
            row.Controls.Add(UiKit.Field("Payment Terms", _cboTerms, 190));

            stack.Controls.Add(row);
            stack.Controls.Add(UiKit.Field("Due Date *", _dtDue, 190));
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
                string terms = _cboTerms.SelectedItem?.ToString() ?? "Net 30";
                if (_isPayable)
                    await _api.CreatePayableAsync(new CreatePayableDto { SupplierName = _txtParty.Text.Trim(), TotalAmount = _numAmount.Value, PaymentTerms = terms, BranchId = Session.ActiveBranchId, DueDate = _dtDue.Value, Notes = _txtNotes.Text.Trim() });
                else
                    await _api.CreateReceivableAsync(new CreateReceivableDto { CustomerName = _txtParty.Text.Trim(), TotalAmount = _numAmount.Value, PaymentTerms = terms, BranchId = Session.ActiveBranchId, DueDate = _dtDue.Value, Notes = _txtNotes.Text.Trim() });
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
            info.MaximumSize = new Size(415, 0);
            info.AutoSize = true;
            info.Margin = new Padding(0, 0, 0, 12);

            var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            var row = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty, WrapContents = false };
            row.Controls.Add(UiKit.Field("Payment Amount (₱) *", _numAmount, 190));
            row.Controls.Add(UiKit.Field("Payment Method", _cboMethod, 190));

            stack.Controls.Add(info);
            stack.Controls.Add(row);
            stack.Controls.Add(UiKit.Field("Reference #", _txtRef, 400));
            Body.Controls.Add(stack);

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
        private readonly TextBox _txtPeriod = UiKit.TextBox("", 225);
        private readonly ComboBox _cboTaxType = UiKit.Combo(235);
        private readonly TextBox _txtAmountPayable = UiKit.TextBox("₱0.00", 225);
        private readonly NumericUpDown _numAmount = UiKit.Number(0.01m, 100000000m, 2, 235, 1000m);
        private readonly ComboBox _cboMethod = UiKit.Combo(225);
        private readonly DateTimePicker _dtDate = UiKit.DatePicker(235);
        private readonly TextBox _txtRef = UiKit.TextBox("BIR Form 2550M / eFPS Ref #", 225);
        private readonly TextBox _txtDoc = UiKit.TextBox("Receipt file name or OR reference", 365);
        private readonly TextBox _txtNotes = UiKit.TextBox("Tax payment / remittance notes", 478);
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
            : base("Record Tax Payment (VAT & Income Tax)", 565, 735)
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
                Width = 225,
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
            _lblSummary.UseMnemonic = false;
            _lblSummary.MaximumSize = new Size(465, 0);
            _lblSummary.AutoSize = true;
            _lblSummary.Margin = Padding.Empty;

            var summaryBox = new Panel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size(495, 118),
                BackColor = Theme.CardAlt,
                Padding = new Padding(14, 12, 14, 12),
                Margin = new Padding(0, 0, 0, 14)
            };
            _lblSummary.Location = new Point(14, 12);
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

            var periodHost = new Panel { Width = 225, Height = 30, Margin = Padding.Empty };
            _dtMonth.Dock = DockStyle.Fill;
            _txtPeriod.Dock = DockStyle.Fill;
            periodHost.Controls.Add(_dtMonth);
            periodHost.Controls.Add(_txtPeriod);

            var rowPeriod = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty, WrapContents = false };
            rowPeriod.Controls.Add(UiKit.Field("Tax Period *", periodHost, 225));
            rowPeriod.Controls.Add(UiKit.Field("Tax Type *", _cboTaxType, 235));

            var rowAmounts = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty, WrapContents = false };
            rowAmounts.Controls.Add(UiKit.Field("Amount Payable (Due)", _txtAmountPayable, 225));
            rowAmounts.Controls.Add(UiKit.Field("Actual Paid (₱) *", _numAmount, 235));

            var rowPay = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty, WrapContents = false };
            rowPay.Controls.Add(UiKit.Field("Payment Method *", _cboMethod, 225));
            rowPay.Controls.Add(UiKit.Field("Payment Date *", _dtDate, 235));

            var docPanel = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty, WrapContents = false };
            _txtDoc.Margin = new Padding(0, 4, 8, 0);
            var btnBrowse = UiKit.Button("Browse", ButtonKind.Secondary, 96, (_, _) =>
            {
                using var ofd = new OpenFileDialog
                {
                    Title = "Select Supporting Receipt or BIR Document",
                    Filter = "Documents & Images|*.pdf;*.png;*.jpg;*.jpeg;*.txt;*.xlsx;*.csv|All Files|*.*"
                };
                if (ofd.ShowDialog(this) == DialogResult.OK)
                    _txtDoc.Text = System.IO.Path.GetFileName(ofd.FileName);
            });
            btnBrowse.Margin = Padding.Empty;
            docPanel.Controls.Add(_txtDoc);
            docPanel.Controls.Add(btnBrowse);

            var rowRef = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty, WrapContents = false };
            rowRef.Controls.Add(UiKit.Field("BIR Reference / Confirmation #", _txtRef, 225));
            _lblRecordedBy = UiKit.Label($"Recorded By:\n{Session.Current?.FullName ?? "Authenticated User"}", 9f, Theme.Muted);
            _lblRecordedBy.UseMnemonic = false;
            _lblRecordedBy.MaximumSize = new Size(235, 0);
            _lblRecordedBy.Padding = new Padding(4, 18, 0, 0);
            _lblRecordedBy.AutoSize = true;
            rowRef.Controls.Add(_lblRecordedBy);

            stack.Controls.Add(rowPeriod);
            stack.Controls.Add(rowAmounts);
            stack.Controls.Add(rowPay);
            stack.Controls.Add(rowRef);
            stack.Controls.Add(UiKit.Field("Supporting Receipt / Document", docPanel, 478));
            stack.Controls.Add(UiKit.Field("Notes / Remarks", _txtNotes, 478));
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
            : base("Record VAT Tax Adjustment", 510, 460)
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

            var row1 = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty, WrapContents = false };
            row1.Controls.Add(UiKit.Field("Tax Period", _txtPeriod, 190));
            row1.Controls.Add(UiKit.Field("Adjustment Type *", _cboType, 230));

            var row2 = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty, WrapContents = false };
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

    [System.ComponentModel.DesignerCategory("Code")]
    public class RecordIncomeDialog : DialogBase
    {
        private readonly FinanceApiService _api = new();
        private readonly string _clientRef = Guid.NewGuid().ToString("N");
        private readonly ComboBox _cboCategory = UiKit.Combo(400);
        private readonly NumericUpDown _numAmount = UiKit.Number(0.01m, 100000000m, 2, 190, 1000m);
        private readonly ComboBox _cboMethod = UiKit.Combo(190);
        private readonly DateTimePicker _dtDate = UiKit.DatePicker(190);
        private readonly TextBox _txtRef = UiKit.TextBox("OR / Ref # (optional)", 190);
        private readonly TextBox _txtDesc = UiKit.TextBox("Income description", 400);
        private readonly Button _btnSave;

        public RecordIncomeDialog() : base("Record Other / Service Income", 470, 465)
        {
            _cboMethod.Items.AddRange(PaymentMethods.All);
            _cboMethod.SelectedIndex = 0;

            var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            stack.Controls.Add(UiKit.Field("Income Category *", _cboCategory, 400));

            var row1 = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty, WrapContents = false };
            row1.Controls.Add(UiKit.Field("Amount (₱) *", _numAmount, 190));
            row1.Controls.Add(UiKit.Field("Payment Method", _cboMethod, 190));

            var row2 = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty, WrapContents = false };
            row2.Controls.Add(UiKit.Field("Date", _dtDate, 190));
            row2.Controls.Add(UiKit.Field("Reference #", _txtRef, 190));

            stack.Controls.Add(row1);
            stack.Controls.Add(row2);
            stack.Controls.Add(UiKit.Field("Description *", _txtDesc, 400));
            Body.Controls.Add(stack);

            _btnSave = AddFooterButton("Save Income", ButtonKind.Primary, OnSave, 140);
            AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);

            Load += async (_, _) =>
            {
                _cboCategory.Items.AddRange(new object[] { "Service Revenue", "Other Income", "Interest Income" });
                try
                {
                    var cats = await _api.GetExpenseCategoriesAsync();
                    foreach (var c in cats.Where(x => x.IsActive && string.Equals(x.CategoryType, "Income", StringComparison.OrdinalIgnoreCase) && x.CategoryName != "Sales Revenue"))
                        if (!_cboCategory.Items.Contains(c.CategoryName))
                            _cboCategory.Items.Add(c.CategoryName);
                }
                catch { }
                if (_cboCategory.Items.Count > 0) _cboCategory.SelectedIndex = 0;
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
                await _api.RecordIncomeAsync(new RecordIncomeDto
                {
                    ClientReference = _clientRef,
                    Category = _cboCategory.SelectedItem?.ToString() ?? "Other Income",
                    Amount = _numAmount.Value,
                    PaymentMethod = _cboMethod.SelectedItem?.ToString() ?? PaymentMethods.Cash,
                    TransactionDate = _dtDate.Value,
                    Reference = _txtRef.Text.Trim(),
                    Description = _txtDesc.Text.Trim(),
                    BranchId = Session.ActiveBranchId
                });
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to record income.", ex); }
            finally { _btnSave.Enabled = true; }
        }
    }

    [System.ComponentModel.DesignerCategory("Code")]
    public class ManageCategoriesDialog : DialogBase
    {
        private readonly FinanceApiService _api = new();
        private readonly DataGridView _grid = UiKit.Grid();
        private readonly TextBox _txtName = UiKit.TextBox("New category name", 185);
        private readonly ComboBox _cboType = UiKit.Combo(105);
        private readonly CheckBox _chkOp = new() { Text = "Operating", Checked = true, ForeColor = Theme.Text, AutoSize = true, Margin = new Padding(8, 28, 8, 0) };
        private readonly TextBox _txtDesc = UiKit.TextBox("Description (optional)", 165);

        public ManageCategoriesDialog() : base("Financial Categories (Income & Expense)", 760, 520)
        {
            _cboType.Items.AddRange(new object[] { "Expense", "Income" });
            _cboType.SelectedIndex = 0;

            var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Margin = new Padding(0, 0, 0, 10) };
            top.Controls.Add(UiKit.Field("Category Name", _txtName, 185));
            top.Controls.Add(UiKit.Field("Type", _cboType, 105));
            top.Controls.Add(_chkOp);
            top.Controls.Add(UiKit.Field("Description", _txtDesc, 165));
            var btnAdd = UiKit.Button("Add", ButtonKind.Primary, 90, OnAdd);
            btnAdd.Margin = new Padding(6, 20, 0, 0);
            top.Controls.Add(btnAdd);

            _grid.Columns.Add("Type", "Type");
            _grid.Columns.Add("Name", "Category Name");
            _grid.Columns.Add("Op", "Operating?");
            _grid.Columns.Add("Sys", "System?");
            _grid.Columns.Add("Status", "Status");
            _grid.Columns.Add("Desc", "Description");
            _grid.Columns.Add(UiKit.GridButton("Toggle", "", 82));
            _grid.CellContentClick += OnGridClick;

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Navy };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.Controls.Add(top, 0, 0);
            layout.Controls.Add(_grid, 0, 1);
            Body.Controls.Add(layout);
            AddFooterButton("Close", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.OK);

            Load += async (_, _) => await RefreshAsync();
        }

        private async Task RefreshAsync()
        {
            try
            {
                var list = await _api.GetExpenseCategoriesAsync();
                _grid.Rows.Clear();
                foreach (var c in list)
                {
                    int idx = _grid.Rows.Add(c.CategoryType, c.CategoryName, c.IsOperating ? "Yes" : "No", c.IsSystem ? "System" : "Custom", c.IsActive ? "Active" : "Inactive", c.Description ?? "", c.IsSystem ? "Locked" : (c.IsActive ? "Disable" : "Enable"));
                    _grid.Rows[idx].Tag = c;
                }
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Unable to load financial categories.", ex);
            }
        }

        private async void OnAdd(object? sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_txtName.Text)) { Dialogs.Warn(this, "Enter category name."); return; }
            try
            {
                await _api.AddExpenseCategoryAsync(_txtName.Text.Trim(), _txtDesc.Text.Trim(), _cboType.SelectedItem?.ToString() ?? "Expense", _chkOp.Checked);
                _txtName.Clear(); _txtDesc.Clear();
                await RefreshAsync();
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to add category.", ex); }
        }

        private async void OnGridClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Columns[e.ColumnIndex].Name != "Toggle") return;
            if (_grid.Rows[e.RowIndex].Tag is not ExpenseCategory cat || cat.IsSystem) return;
            try
            {
                await _api.ToggleExpenseCategoryActiveAsync(cat.ExpenseCategoryId);
                await RefreshAsync();
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to toggle category.", ex); }
        }
    }

    [System.ComponentModel.DesignerCategory("Code")]
    public class BranchAllocationsDialog : DialogBase
    {
        private readonly FinanceApiService _api = new();
        private readonly DataGridView _grid = UiKit.Grid();
        private readonly Button _save;
        private List<BranchExpenseAllocationRule> _rules = new();

        public BranchAllocationsDialog() : base("Shared Head-Office Overhead Allocation Rules", 560, 420)
        {
            var note = UiKit.Label("Set percentage weights per branch for allocating shared head-office expenses (must total 100%).", 9f, Theme.Muted);
            note.MaximumSize = new Size(500, 0);
            note.Margin = new Padding(0, 0, 0, 10);

            _grid.ReadOnly = false;
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Branch", HeaderText = "Branch", ReadOnly = true });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Pct", HeaderText = "Allocation % (Editable)", ReadOnly = false });

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Navy };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.Controls.Add(note, 0, 0);
            layout.Controls.Add(_grid, 0, 1);
            Body.Controls.Add(layout);

            _save = AddFooterButton("Save Allocation Rules", ButtonKind.Primary, OnSave, 180);
            AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);

            Load += async (_, _) =>
            {
                try
                {
                    _rules = await _api.GetBranchAllocationsAsync();
                    _grid.Rows.Clear();
                    foreach (var r in _rules)
                    {
                        int idx = _grid.Rows.Add(r.BranchName, r.AllocationPercent.ToString("0.##"));
                        _grid.Rows[idx].Tag = r.BranchId;
                    }
                }
                catch (Exception ex) { Dialogs.Error(this, "Unable to load branch expense allocation rules.", ex); }
            };
        }

        private async void OnSave(object? sender, EventArgs e)
        {
            var input = new UpdateBranchAllocationsDto();
            foreach (DataGridViewRow row in _grid.Rows)
            {
                if (row.Tag is not int bId) continue;
                if (!decimal.TryParse(row.Cells["Pct"].Value?.ToString(), out decimal pct) || pct < 0)
                {
                    Dialogs.Warn(this, "All percentages must be valid non-negative numbers.");
                    return;
                }
                input.Rules.Add(new BranchAllocationWeightInput { BranchId = bId, AllocationPercent = pct });
            }

            _save.Enabled = false;
            try
            {
                await _api.UpdateBranchAllocationsAsync(input);
                Dialogs.Info(this, "Branch expense allocation weights updated.");
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to save allocations.", ex); }
            finally { _save.Enabled = true; }
        }
    }
}

