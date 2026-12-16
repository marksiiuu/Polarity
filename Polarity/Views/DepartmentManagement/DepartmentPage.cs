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
            _grid.Columns.Add(UiKit.GridButton("Archive", "", 96));
            _grid.CellContentClick += OnGridClick;
            UiKit.ConfigureAuditGrid(_grid,
                ("Code", 95f, 100, false),
                ("Name", 160f, 150, true),
                ("Desc", 210f, 180, true),
                ("Status", 90f, 90, false));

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
                    d.IsActive ? "Active" : "Archived", "Edit", d.IsActive ? "Archive" : "Restore"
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
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].Tag is not Department d) return;
            string col = _grid.Columns[e.ColumnIndex].Name;
            if (col == "Edit")
            {
                using var dlg = new DepartmentDialog(d);
                if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
            }
            else if (col == "Archive")
            {
                string verb = d.IsActive ? "archive" : "restore";
                if (!Dialogs.Confirm(this,
                    $"Are you sure you want to {verb} department '{d.DepartmentName}' ({d.DepartmentCode})?",
                    $"{(d.IsActive ? "Archive" : "Restore")} Department",
                    destructive: d.IsActive))
                    return;
                try
                {
                    await _api.ToggleDepartmentActiveAsync(d.DepartmentId);
                    await LoadAsync();
                }
                catch (Exception ex) { Dialogs.Error(this, $"Unable to {verb} department.", ex); }
            }
        }
    }
}

