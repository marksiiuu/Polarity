using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    [System.ComponentModel.DesignerCategory("Code")]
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
            if (Session.IsManagerOrAbove)
            {
                AddActions(
                    UiKit.Button("+ Add Supplier", ButtonKind.Primary, 145, OnAdd),
                    UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync())
                );
            }
            else
            {
                AddActions(UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync()));
            }

            _txtSearch = UiKit.SearchBox("Search supplier code, name, or contact…", 320);
            _txtSearch.TextChanged += (_, _) => ApplyFilter();
            AddFilters(_txtSearch);

            _grid = UiKit.Grid();
            _grid.Columns.Add("Code", "Code");
            _grid.Columns.Add("Name", "Supplier Name");
            _grid.Columns.Add("Person", "Contact Person");
            _grid.Columns.Add("Phone", "Phone");
            _grid.Columns.Add("Email", "Email");
            _grid.Columns.Add("Vat", "VAT Status");
            _grid.Columns.Add("CreditLimit", "Credit Limit");
            _grid.Columns.Add("OpenAp", "Open AP");
            _grid.Columns.Add("AvailCredit", "Available Credit");
            _grid.Columns.Add("Terms", "Terms");
            _grid.Columns.Add("CreditStatus", "Credit Status");
            _grid.Columns.Add("Status", "Status");
            UiKit.ColorStatusColumn(_grid, "CreditStatus");
            UiKit.ColorStatusColumn(_grid, "Status");
            if (Session.IsManagerOrAbove)
            {
                _grid.Columns.Add(UiKit.GridButton("Edit", "Edit", 78));
                _grid.Columns.Add(UiKit.GridButton("Archive", "", 116));
            }
            _grid.CellContentClick += OnGridClick;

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

            _pager.SetRows(filtered.Select(s =>
            {
                string creditLimit = s.CreditLimit > 0m ? Theme.Money(s.CreditLimit) : "No Limit";
                string openAp = Theme.Money(s.OpenApBalance);
                string avail = s.CreditLimit > 0m ? Theme.Money(s.AvailableCredit) : "—";
                string terms = $"Net {s.PaymentTermsDays}d";
                string creditState = s.CreditHold
                    ? "Credit Hold"
                    : (s.OverdueApCount > 0 ? "Overdue" : (s.CreditLimit > 0m && s.AvailableCredit <= 0m ? "Maxed" : "Active"));
                var row = new List<object>
                {
                    s.SupplierCode, s.SupplierName, s.ContactPerson ?? "—",
                    s.ContactNumber ?? "—", s.EmailAddress ?? "—",
                    s.IsVatRegistered ? "VAT-Registered" : "Non-VAT",
                    creditLimit, openAp, avail, terms, creditState,
                    s.IsActive ? "Active" : "Archived"
                };
                if (Session.IsManagerOrAbove)
                {
                    row.Add("Edit");
                    row.Add(s.IsActive ? "Archive" : "Restore");
                }
                return row.ToArray();
            }).ToList(), filtered.Select(s => (object?)s).ToList());

            if (_items.Count == 0) ShowEmpty("No suppliers yet.");
            else if (filtered.Count == 0) ShowEmpty("No suppliers match your search.");
            else HideState();
        }

        private async void OnAdd(object? sender, EventArgs e)
        {
            using var dlg = new SupplierDialog();
            if (dlg.ShowDialog(this) == DialogResult.OK)
                await LoadAsync();
        }

        private async void OnGridClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].Tag is not Supplier sup) return;
            string col = _grid.Columns[e.ColumnIndex].Name;
            if (col == "Edit")
            {
                using var dlg = new SupplierDialog(sup);
                if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
            }
            else if (col == "Archive")
            {
                string verb = sup.IsActive ? "archive" : "restore";
                if (!Dialogs.Confirm(this, $"Are you sure you want to {verb} '{sup.SupplierName}'?", "Confirm Status", sup.IsActive))
                    return;
                try
                {
                    await _api.ToggleSupplierActiveAsync(sup.SupplierId);
                    await LoadAsync();
                }
                catch (Exception ex) { Dialogs.Error(this, "Unable to update supplier status.", ex); }
            }
        }
    }
}

