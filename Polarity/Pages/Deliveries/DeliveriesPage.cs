using System.Drawing;
using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    public class DeliveriesPage : PageBase
    {
        private readonly OperationsApiService _api = new();
        private readonly HrApiService _hrApi = new();
        private readonly SalesApiService _salesApi = new();
        private Label _lblTotal = null!, _lblPending = null!, _lblInTransit = null!, _lblDelivered = null!;
        private ComboBox _cboStatus = null!;
        private TextBox _txtSearch = null!;
        private DataGridView _grid = null!;
        private GridPager _pager = null!;
        private List<Employee> _employees = new();
        private List<Customer> _customers = new();

        public DeliveriesPage()
            : base("Deliveries Management", "Manage delivery orders, assigned personnel, schedules, and proof of delivery.")
        {
            AddActions(
                UiKit.Button("+ New Delivery Order", ButtonKind.Primary, 175, OnNewDelivery),
                UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync())
            );

            SetCards(
                UiKit.SummaryCard("Total Deliveries", out _lblTotal, out _, Theme.Info),
                UiKit.SummaryCard("Pending", out _lblPending, out _, Theme.Warning),
                UiKit.SummaryCard("In Transit", out _lblInTransit, out _, Theme.Gold),
                UiKit.SummaryCard("Delivered", out _lblDelivered, out _, Theme.Success)
            );

            _cboStatus = UiKit.Combo(165);
            _cboStatus.Items.Add("All Status");
            _cboStatus.Items.AddRange(DeliveryStatus.All);
            _cboStatus.SelectedIndex = 0;

            _txtSearch = UiKit.SearchBox("Delivery #, customer, driver…", 280);
            var btnApply = UiKit.Button("Apply", ButtonKind.Secondary, 85, async (_, _) => await LoadAsync());
            AddFilters(_cboStatus, _txtSearch, btnApply);

            _grid = UiKit.Grid();
            _grid.Columns.Add("Num", "Delivery #");
            _grid.Columns.Add("Sale", "Invoice #");
            _grid.Columns.Add("Customer", "Customer");
            _grid.Columns.Add("Address", "Delivery Address");
            _grid.Columns.Add("Driver", "Assigned To");
            _grid.Columns.Add("Sched", "Scheduled");
            _grid.Columns.Add("Status", "Status");
            _grid.Columns.Add("Proof", "Proof of Delivery");
            UiKit.ColorStatusColumn(_grid, "Status");
            _grid.Columns.Add(UiKit.GridButton("Update", "Update", 82));
            _grid.CellContentClick += OnGridClick;

            SetContent(_grid);
            _pager = new GridPager(_grid);
            SetFooter(_pager);
        }

        public override async Task LoadAsync()
        {
            ShowLoading("Loading delivery orders…");
            try
            {
                string? status = _cboStatus.SelectedIndex <= 0 ? null : _cboStatus.SelectedItem?.ToString();
                var delivTask = _api.GetDeliveriesAsync(status, _txtSearch.Text.Trim());
                var empTask = LoadEmployeesSafeAsync();
                var custTask = LoadCustomersSafeAsync();
                await Task.WhenAll(delivTask, empTask, custTask);

                var list = delivTask.Result;
                _employees = empTask.Result;
                _customers = custTask.Result;

                _lblTotal.Text = list.Count.ToString("#,##0");
                _lblPending.Text = list.Count(d => d.Status == DeliveryStatus.Pending).ToString("#,##0");
                _lblInTransit.Text = list.Count(d => d.Status == DeliveryStatus.InTransit).ToString("#,##0");
                _lblDelivered.Text = list.Count(d => d.Status == DeliveryStatus.Delivered).ToString("#,##0");

                _pager.SetRows(list.Select(d => new object[]
                {
                    d.DeliveryNumber, d.SaleNumber ?? "—", d.CustomerName, d.DeliveryAddress,
                    d.AssignedPersonnel ?? "Unassigned", d.ScheduledDate.ToLocalTime().ToString("yyyy-MM-dd"),
                    d.Status, d.ProofOfDelivery ?? "—", "Update"
                }).ToList(), list.Select(d => (object?)d).ToList());

                if (list.Count == 0) ShowEmpty("No delivery orders found."); else HideState();
            }
            catch (Exception ex) { ShowError("Unable to load deliveries: " + ex.Message, LoadAsync); }
        }

        private async Task<List<Employee>> LoadEmployeesSafeAsync()
        {
            try { return await _hrApi.GetEmployeesAsync(activeOnly: true); }
            catch { return new List<Employee>(); }
        }

        private async Task<List<Customer>> LoadCustomersSafeAsync()
        {
            try { return await _salesApi.GetCustomersAsync(); }
            catch { return new List<Customer>(); }
        }

        private async void OnNewDelivery(object? sender, EventArgs e)
        {
            using var dlg = new NewDeliveryDialog(_employees, _customers);
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }

        private async void OnGridClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Columns[e.ColumnIndex].Name != "Update") return;
            if (_grid.Rows[e.RowIndex].Tag is not DeliveryOrder d) return;
            using var dlg = new UpdateDeliveryDialog(d, _employees);
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }

        private sealed class NewDeliveryDialog : DialogBase
        {
            private readonly OperationsApiService _api = new();
            private readonly List<Customer> _customers;
            private readonly TextBox _cust = UiKit.TextBox("Customer name *", 400);
            private readonly TextBox _phone = UiKit.TextBox("Contact number", 190);
            private readonly DateTimePicker _sched = UiKit.DatePicker(190);
            private readonly TextBox _addr = UiKit.TextBox("Full delivery address *", 400);
            private readonly TextBox _details = UiKit.TextBox("Order / items summary", 400);
            private readonly ComboBox _cboDriver = UiKit.Combo(190);
            private readonly TextBox _saleNo = UiKit.TextBox("Invoice # (optional)", 190);
            private readonly Button _save;

            public NewDeliveryDialog(List<Employee> employees, List<Customer> customers) : base("New Delivery Order", 470, 500)
            {
                _customers = customers;
                _sched.Value = DateTime.Today.AddDays(1);

                var ac = new AutoCompleteStringCollection();
                foreach (var c in _customers)
                    ac.Add(c.CustomerName);
                _cust.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
                _cust.AutoCompleteSource = AutoCompleteSource.CustomSource;
                _cust.AutoCompleteCustomSource = ac;
                _cust.TextChanged += OnCustomerNameChanged;

                _cboDriver.Items.Add("Unassigned");
                foreach (var emp in employees)
                    _cboDriver.Items.Add(emp.FullName);
                _cboDriver.SelectedIndex = 0;

                var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
                stack.Controls.Add(UiKit.Field("Customer Name *", _cust, 400));
                var r1 = new FlowLayoutPanel { Width = 420, Height = 66, Margin = Padding.Empty, WrapContents = false };
                r1.Controls.Add(UiKit.Field("Contact Number", _phone, 190));
                r1.Controls.Add(UiKit.Field("Scheduled Date", _sched, 190));
                stack.Controls.Add(r1);
                stack.Controls.Add(UiKit.Field("Delivery Address *", _addr, 400));
                stack.Controls.Add(UiKit.Field("Order Details", _details, 400));
                var r2 = new FlowLayoutPanel { Width = 420, Height = 66, Margin = Padding.Empty, WrapContents = false };
                r2.Controls.Add(UiKit.Field("Assigned Personnel", _cboDriver, 190));
                r2.Controls.Add(UiKit.Field("Invoice #", _saleNo, 190));
                stack.Controls.Add(r2);
                Body.Controls.Add(stack);

                _save = AddFooterButton("Create Delivery", ButtonKind.Primary, OnSave, 145);
                AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);
            }

            private void OnCustomerNameChanged(object? sender, EventArgs e)
            {
                string name = _cust.Text.Trim();
                if (string.IsNullOrEmpty(name)) return;
                var match = _customers.FirstOrDefault(c =>
                    string.Equals(c.CustomerName, name, StringComparison.OrdinalIgnoreCase));
                if (match != null)
                {
                    if (!string.IsNullOrWhiteSpace(match.ContactNumber))
                        _phone.Text = match.ContactNumber;
                    if (!string.IsNullOrWhiteSpace(match.Address))
                        _addr.Text = match.Address;
                }
            }

            private async void OnSave(object? sender, EventArgs e)
            {
                if (string.IsNullOrWhiteSpace(_cust.Text) || string.IsNullOrWhiteSpace(_addr.Text))
                {
                    Dialogs.Warn(this, "Customer name and delivery address are required.");
                    return;
                }
                _save.Enabled = false;
                try
                {
                    string? driver = _cboDriver.SelectedIndex <= 0 ? null : _cboDriver.SelectedItem?.ToString();
                    await _api.CreateDeliveryAsync(new DeliveryOrder
                    {
                        CustomerName = _cust.Text.Trim(),
                        ContactNumber = _phone.Text.Trim(),
                        DeliveryAddress = _addr.Text.Trim(),
                        OrderDetails = _details.Text.Trim(),
                        AssignedPersonnel = driver,
                        SaleNumber = _saleNo.Text.Trim(),
                        ScheduledDate = _sched.Value
                    });
                    DialogResult = DialogResult.OK;
                }
                catch (Exception ex) { Dialogs.Error(this, "Unable to create delivery order.", ex); }
                finally { _save.Enabled = true; }
            }
        }

        private sealed class UpdateDeliveryDialog : DialogBase
        {
            private readonly OperationsApiService _api = new();
            private readonly DeliveryOrder _d;
            private readonly ComboBox _cboStatus = UiKit.Combo(400);
            private readonly ComboBox _cboDriver = UiKit.Combo(400);
            private readonly TextBox _proof = UiKit.TextBox("Recipient name / signature / photo ref", 400);
            private readonly Button _save;

            public UpdateDeliveryDialog(DeliveryOrder d, List<Employee> employees) : base($"Update Delivery — {d.DeliveryNumber}", 470, 360)
            {
                _d = d;
                _cboStatus.Items.AddRange(DeliveryStatus.All);
                _cboStatus.SelectedItem = d.Status;

                _cboDriver.Items.Add("Unassigned");
                foreach (var emp in employees)
                    _cboDriver.Items.Add(emp.FullName);
                if (!string.IsNullOrWhiteSpace(d.AssignedPersonnel))
                {
                    int idx = _cboDriver.Items.IndexOf(d.AssignedPersonnel);
                    if (idx < 0)
                    {
                        _cboDriver.Items.Add(d.AssignedPersonnel);
                        idx = _cboDriver.Items.Count - 1;
                    }
                    _cboDriver.SelectedIndex = idx;
                }
                else
                {
                    _cboDriver.SelectedIndex = 0;
                }

                _proof.Text = d.ProofOfDelivery ?? "";

                var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
                stack.Controls.Add(UiKit.Field("Status", _cboStatus, 400));
                stack.Controls.Add(UiKit.Field("Assigned Personnel", _cboDriver, 400));
                stack.Controls.Add(UiKit.Field("Proof of Delivery", _proof, 400));
                Body.Controls.Add(stack);

                _save = AddFooterButton("Save Update", ButtonKind.Primary, OnSave, 130);
                AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);
            }

            private async void OnSave(object? sender, EventArgs e)
            {
                _save.Enabled = false;
                try
                {
                    string? driver = _cboDriver.SelectedIndex <= 0 ? null : _cboDriver.SelectedItem?.ToString();
                    await _api.UpdateDeliveryStatusAsync(_d.DeliveryOrderId,
                        _cboStatus.SelectedItem?.ToString() ?? DeliveryStatus.Pending,
                        _proof.Text.Trim(), driver);
                    DialogResult = DialogResult.OK;
                }
                catch (Exception ex) { Dialogs.Error(this, "Unable to update delivery.", ex); }
                finally { _save.Enabled = true; }
            }
        }
    }
}
