using System.Drawing;
using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    public class CustomersPage : PageBase
    {
        private readonly SalesApiService _api = new();
        private readonly TextBox _txtSearch;
        private readonly DataGridView _grid;
        private readonly GridPager _pager;
        private List<Customer> _items = new();

        public CustomersPage()
            : base("Customers", "Manage customer directory and contact details.")
        {
            AddActions(
                UiKit.Button("+ Add Customer", ButtonKind.Primary, 145, OnAdd),
                UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync())
            );

            _txtSearch = UiKit.SearchBox("Search customer code, name, or email…", 320);
            _txtSearch.TextChanged += (_, _) => ApplyFilter();
            AddFilters(_txtSearch);

            _grid = UiKit.Grid();
            _grid.Columns.Add("Code", "Code");
            _grid.Columns.Add("Name", "Customer Name");
            _grid.Columns.Add("Phone", "Contact Number");
            _grid.Columns.Add("Email", "Email Address");
            _grid.Columns.Add("Address", "Address");
            _grid.Columns.Add("Status", "Status");
            UiKit.ColorStatusColumn(_grid, "Status");

            SetContent(_grid);
            _pager = new GridPager(_grid);
            SetFooter(_pager);
        }

        public override async Task LoadAsync()
        {
            ShowLoading("Loading customers…");
            try
            {
                _items = await _api.GetCustomersAsync();
                ApplyFilter();
            }
            catch (Exception ex)
            {
                ShowError("Unable to load customers: " + ex.Message, LoadAsync);
            }
        }

        private void ApplyFilter()
        {
            var term = _txtSearch.Text.Trim();
            var filtered = _items.Where(c => string.IsNullOrEmpty(term) ||
                c.CustomerName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                c.CustomerCode.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (c.EmailAddress?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();

            _pager.SetRows(filtered.Select(c => new object[]
            {
                c.CustomerCode, c.CustomerName, c.ContactNumber ?? "—",
                c.EmailAddress ?? "—", c.Address ?? "—", c.IsActive ? "Active" : "Inactive"
            }).ToList());

            if (_items.Count == 0) ShowEmpty("No customers yet. Click '+ Add Customer' to add one.");
            else HideState();
        }

        private async void OnAdd(object? sender, EventArgs e)
        {
            using var dlg = new AddCustomerDialog();
            if (dlg.ShowDialog(this) == DialogResult.OK)
                await LoadAsync();
        }

        private sealed class AddCustomerDialog : DialogBase
        {
            private readonly SalesApiService _api = new();
            private readonly TextBox _code = UiKit.TextBox("Auto-generated (CUS-0001)", 400);
            private readonly TextBox _name = UiKit.TextBox("Customer or company name", 400);
            private readonly TextBox _phone = UiKit.TextBox("Contact number", 400);
            private readonly TextBox _email = UiKit.TextBox("Email address", 400);
            private readonly TextBox _address = UiKit.TextBox("Address", 400);
            private readonly Button _save;

            public AddCustomerDialog() : base("Add Customer", 470, 470)
            {
                var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
                stack.Controls.Add(UiKit.Field("Customer Code (leave blank for CUS-0001)", _code, 400));
                stack.Controls.Add(UiKit.Field("Customer Name *", _name, 400));
                stack.Controls.Add(UiKit.Field("Contact Number", _phone, 400));
                stack.Controls.Add(UiKit.Field("Email Address", _email, 400));
                stack.Controls.Add(UiKit.Field("Address", _address, 400));
                Body.Controls.Add(stack);

                _save = AddFooterButton("Save", ButtonKind.Primary, OnSave);
                AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);
            }

            private async void OnSave(object? sender, EventArgs e)
            {
                if (string.IsNullOrWhiteSpace(_name.Text))
                {
                    Dialogs.Warn(this, "Customer name is required.");
                    return;
                }
                _save.Enabled = false;
                try
                {
                    var created = await _api.AddCustomerAsync(new Customer
                    {
                        CustomerCode = string.IsNullOrWhiteSpace(_code.Text) ? "AUTO" : _code.Text.Trim(),
                        CustomerName = _name.Text.Trim(),
                        ContactNumber = _phone.Text.Trim(),
                        EmailAddress = _email.Text.Trim(),
                        Address = _address.Text.Trim()
                    });
                    Dialogs.Info(this, $"Customer added with code {created.CustomerCode}.");
                    DialogResult = DialogResult.OK;
                }
                catch (Exception ex) { Dialogs.Error(this, "Unable to save customer.", ex); }
                finally { _save.Enabled = true; }
            }
        }
    }

    public class SuppliersPage : PageBase
    {
        private readonly SalesApiService _api = new();
        private readonly TextBox _txtSearch;
        private readonly DataGridView _grid;
        private readonly GridPager _pager;
        private List<Supplier> _items = new();

        public SuppliersPage()
            : base("Supplier Management", "Manage IT equipment suppliers and vendor contacts.")
        {
            AddActions(
                UiKit.Button("+ Add Supplier", ButtonKind.Primary, 145, OnAdd),
                UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync())
            );

            _txtSearch = UiKit.SearchBox("Search supplier code, name, or contact…", 320);
            _txtSearch.TextChanged += (_, _) => ApplyFilter();
            AddFilters(_txtSearch);

            _grid = UiKit.Grid();
            _grid.Columns.Add("Code", "Code");
            _grid.Columns.Add("Name", "Supplier Name");
            _grid.Columns.Add("Person", "Contact Person");
            _grid.Columns.Add("Phone", "Phone");
            _grid.Columns.Add("Email", "Email");
            _grid.Columns.Add("Status", "Status");
            UiKit.ColorStatusColumn(_grid, "Status");

            SetContent(_grid);
            _pager = new GridPager(_grid);
            SetFooter(_pager);
        }

        public override async Task LoadAsync()
        {
            ShowLoading("Loading suppliers…");
            try
            {
                _items = await _api.GetSuppliersAsync();
                ApplyFilter();
            }
            catch (Exception ex)
            {
                ShowError("Unable to load suppliers: " + ex.Message, LoadAsync);
            }
        }

        private void ApplyFilter()
        {
            var term = _txtSearch.Text.Trim();
            var filtered = _items.Where(s => string.IsNullOrEmpty(term) ||
                s.SupplierName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                s.SupplierCode.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                (s.ContactPerson?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();

            _pager.SetRows(filtered.Select(s => new object[]
            {
                s.SupplierCode, s.SupplierName, s.ContactPerson ?? "—",
                s.ContactNumber ?? "—", s.EmailAddress ?? "—", s.IsActive ? "Active" : "Inactive"
            }).ToList());

            if (_items.Count == 0) ShowEmpty("No suppliers yet. Click '+ Add Supplier' to add one.");
            else HideState();
        }

        private async void OnAdd(object? sender, EventArgs e)
        {
            using var dlg = new AddSupplierDialog();
            if (dlg.ShowDialog(this) == DialogResult.OK)
                await LoadAsync();
        }

        private sealed class AddSupplierDialog : DialogBase
        {
            private readonly SalesApiService _api = new();
            private readonly TextBox _code = UiKit.TextBox("Auto-generated (SUP-0001)", 400);
            private readonly TextBox _name = UiKit.TextBox("Supplier company name", 400);
            private readonly TextBox _person = UiKit.TextBox("Contact person", 400);
            private readonly TextBox _phone = UiKit.TextBox("Contact number", 400);
            private readonly TextBox _email = UiKit.TextBox("Email address", 400);
            private readonly Button _save;

            public AddSupplierDialog() : base("Add Supplier", 470, 470)
            {
                var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
                stack.Controls.Add(UiKit.Field("Supplier Code (leave blank for SUP-0001)", _code, 400));
                stack.Controls.Add(UiKit.Field("Supplier Name *", _name, 400));
                stack.Controls.Add(UiKit.Field("Contact Person", _person, 400));
                stack.Controls.Add(UiKit.Field("Contact Number", _phone, 400));
                stack.Controls.Add(UiKit.Field("Email Address", _email, 400));
                Body.Controls.Add(stack);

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
                _save.Enabled = false;
                try
                {
                    var created = await _api.AddSupplierAsync(new Supplier
                    {
                        SupplierCode = string.IsNullOrWhiteSpace(_code.Text) ? "AUTO" : _code.Text.Trim(),
                        SupplierName = _name.Text.Trim(),
                        ContactPerson = _person.Text.Trim(),
                        ContactNumber = _phone.Text.Trim(),
                        EmailAddress = _email.Text.Trim()
                    });
                    Dialogs.Info(this, $"Supplier added with code {created.SupplierCode}.");
                    DialogResult = DialogResult.OK;
                }
                catch (Exception ex) { Dialogs.Error(this, "Unable to save supplier.", ex); }
                finally { _save.Enabled = true; }
            }
        }
    }

    public class ModuleComingSoonPage : PageBase
    {
        public ModuleComingSoonPage(string title, string description)
            : base(title, description)
        {
            ShowEmpty($"{title} is scheduled for the next implementation phase.\n\nNo hardcoded sample records are displayed.");
        }
    }
}

