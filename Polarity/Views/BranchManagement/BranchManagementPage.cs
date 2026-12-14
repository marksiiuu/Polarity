using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    [System.ComponentModel.DesignerCategory("Code")]
    public class BranchManagementPage : PageBase
    {
        private readonly OperationsApiService _api = new();
        private readonly DataGridView _grid;
        private readonly GridPager _pager;

        public BranchManagementPage()
            : base("Branch Management", "Manage company branches and store locations.")
        {
            AddActions(
                UiKit.Button("+ Add Branch", ButtonKind.Primary, 140, OnAdd),
                UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync())
            );

            _grid = UiKit.Grid();
            _grid.Columns.Add("Code", "Branch Code");
            _grid.Columns.Add("Name", "Branch Name");
            _grid.Columns.Add("Addr", "Address");
            _grid.Columns.Add("Phone", "Contact");
            _grid.Columns.Add("Status", "Status");
            UiKit.ColorStatusColumn(_grid, "Status");
            _grid.Columns.Add(UiKit.GridButton("Edit", "Edit", 70));
            _grid.CellContentClick += OnGridClick;

            SetContent(_grid);
            _pager = new GridPager(_grid);
            SetFooter(_pager);
        }

        public override async Task LoadAsync()
        {
            ShowLoading("Loading branches…");
            try
            {
                var list = await _api.GetBranchesAsync();
                _pager.SetRows(list.Select(b => new object[]
                {
                    b.BranchCode, b.BranchName, b.Address ?? "—", b.ContactNumber ?? "—",
                    b.IsActive ? "Active" : "Inactive", "Edit"
                }).ToList(), list.Select(b => (object?)b).ToList());
                if (list.Count == 0) ShowEmpty("No branches configured yet. Click '+ Add Branch' to add one.");
                else HideState();
            }
            catch (Exception ex) { ShowError("Unable to load branches: " + ex.Message, LoadAsync); }
        }

        private async void OnAdd(object? sender, EventArgs e)
        {
            using var dlg = new BranchDialog();
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }

        private async void OnGridClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Columns[e.ColumnIndex].Name != "Edit") return;
            if (_grid.Rows[e.RowIndex].Tag is not Branch b) return;
            using var dlg = new BranchDialog(b);
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }
    }
}

