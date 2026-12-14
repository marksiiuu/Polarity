using System.Drawing;
using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    [System.ComponentModel.DesignerCategory("Code")]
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
            if (Session.IsManagerOrAbove)
            {
                _grid.Columns.Add(UiKit.GridButton("Edit", "Edit", 76));
                _grid.Columns.Add(UiKit.GridButton("Archive", "", 105));
                _grid.CellContentClick += OnCustomerGridClick;
            }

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

            _pager.SetRows(filtered.Select(c =>
            {
                string status = c.IsActive ? "Active" : "Archived";
                return Session.IsManagerOrAbove
                    ? new object[] { c.CustomerCode, c.CustomerName, c.ContactNumber ?? "—", c.EmailAddress ?? "—", c.Address ?? "—", status, "Edit", c.IsActive ? "Archive" : "Restore" }
                    : new object[] { c.CustomerCode, c.CustomerName, c.ContactNumber ?? "—", c.EmailAddress ?? "—", c.Address ?? "—", status };
            }).ToList(), filtered.Select(c => (object?)c).ToList());

            if (_items.Count == 0) ShowEmpty("No customers yet. Click '+ Add Customer' to add one.");
            else HideState();
        }

        private async void OnAdd(object? sender, EventArgs e)
        {
            using var dlg = new CustomerDialog();
            if (dlg.ShowDialog(this) == DialogResult.OK)
                await LoadAsync();
        }

        private async void OnCustomerGridClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].Tag is not Customer cust) return;
            string col = _grid.Columns[e.ColumnIndex].Name;
            if (col == "Edit")
            {
                using var dlg = new CustomerDialog(cust);
                if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
            }
            else if (col == "Archive")
            {
                string verb = cust.IsActive ? "archive" : "restore";
                if (!Dialogs.Confirm(this, $"Are you sure you want to {verb} '{cust.CustomerName}'?", "Confirm Status", cust.IsActive))
                    return;
                try
                {
                    await _api.ToggleCustomerActiveAsync(cust.CustomerId);
                    await LoadAsync();
                }
                catch (Exception ex) { Dialogs.Error(this, "Unable to update customer status.", ex); }
            }
        }
    }
}

