using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    [System.ComponentModel.DesignerCategory("Code")]
    public class DepartmentPage : PageBase
    {
        private readonly HrApiService _api = new();
        private readonly DataGridView _grid;
        private readonly GridPager _pager;

        public DepartmentPage()
            : base("Department Management", "Organize company departments and organizational units.")
        {
            AddActions(
                UiKit.Button("+ Add Department", ButtonKind.Primary, 160, OnAdd),
                UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync())
            );

            _grid = UiKit.Grid();
            _grid.Columns.Add("Code", "Code");
            _grid.Columns.Add("Name", "Department Name");
            _grid.Columns.Add("Desc", "Description");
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
            ShowLoading("Loading departments…");
            try
            {
                var list = await _api.GetDepartmentsAsync();
                _pager.SetRows(list.Select(d => new object[]
                {
                    d.DepartmentCode, d.DepartmentName, d.Description ?? "—",
                    d.IsActive ? "Active" : "Inactive", "Edit"
                }).ToList(), list.Select(d => (object?)d).ToList());
                if (list.Count == 0) ShowEmpty("No departments yet. Click '+ Add Department' to create one.");
                else HideState();
            }
            catch (Exception ex) { ShowError("Unable to load departments: " + ex.Message, LoadAsync); }
        }

        private async void OnAdd(object? sender, EventArgs e)
        {
            using var dlg = new DepartmentDialog();
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }

        private async void OnGridClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Columns[e.ColumnIndex].Name != "Edit") return;
            if (_grid.Rows[e.RowIndex].Tag is not Department d) return;
            using var dlg = new DepartmentDialog(d);
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }
    }
}

