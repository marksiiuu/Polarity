using System.Windows.Forms;
using Polarity.Services;

namespace Polarity.Ui
{
    [System.ComponentModel.DesignerCategory("Code")]
    public class ModuleManagementPage : PageBase
    {
        private readonly OperationsApiService _api = new();
        private readonly ComboBox _cboCompany = UiKit.Combo(280);
        private readonly DataGridView _grid = UiKit.Grid();
        private List<CompanyModulesDto> _companies = new();

        public ModuleManagementPage()
            : base("Module Management", $"Configure enabled modules per tenant ({Polarity.domain.entities.ErpModules.CoreModules.Length} core modules are always enabled).")
        {
            AddActions(UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync()));

            _cboCompany.SelectedIndexChanged += (_, _) => RenderSelected();
            AddFilters(_cboCompany);

            _grid.Columns.Add("Key", "Module Key");
            _grid.Columns.Add("Type", "Category");
            _grid.Columns.Add("Status", "Status");
            UiKit.ColorStatusColumn(_grid, "Status");
            _grid.Columns.Add(new DataGridViewCheckBoxColumn
            {
                Name = "Enabled",
                HeaderText = "Enabled",
                Width = 90,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                ThreeState = false
            });
            _grid.CellContentClick += OnToggleClick;
            SetContent(_grid);
        }

        public override async Task LoadAsync()
        {
            ShowLoading("Loading tenant module configurations…");
            try
            {
                int prevIndex = _cboCompany.SelectedIndex;
                _companies = await _api.GetAllTenantModulesAsync();
                _cboCompany.Items.Clear();
                foreach (var c in _companies)
                    _cboCompany.Items.Add($"{c.CompanyName} ({c.CompanyCode}) — {c.EnterpriseTier}");
                if (_cboCompany.Items.Count > 0)
                    _cboCompany.SelectedIndex = prevIndex >= 0 && prevIndex < _cboCompany.Items.Count ? prevIndex : 0;
                RenderSelected();
                HideState();
            }
            catch (Exception ex) { ShowError("Unable to load module configurations: " + ex.Message, LoadAsync); }
        }

        private void RenderSelected()
        {
            _grid.Rows.Clear();
            if (_cboCompany.SelectedIndex < 0 || _cboCompany.SelectedIndex >= _companies.Count) return;
            var comp = _companies[_cboCompany.SelectedIndex];
            foreach (var m in comp.Modules)
            {
                int idx = _grid.Rows.Add(
                    m.ModuleKey,
                    m.IsCore ? "Core (Required)" : "Optional / Enterprise",
                    m.IsEnabled ? "Active" : "Inactive",
                    m.IsEnabled);
                _grid.Rows[idx].Tag = (comp.CompanyId, m);
            }
        }

        private async void OnToggleClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Columns[e.ColumnIndex].Name != "Enabled") return;
            if (_grid.Rows[e.RowIndex].Tag is not ValueTuple<int, TenantModuleInfoDto> item) return;
            var (companyId, mod) = item;
            if (mod.IsCore)
            {
                _grid.CancelEdit();
                _grid.Rows[e.RowIndex].Cells["Enabled"].Value = true;
                _grid.EndEdit();
                Dialogs.Warn(this, "Core modules cannot be disabled.");
                return;
            }
            try
            {
                await _api.SetTenantModuleAsync(companyId, mod.ModuleKey, !mod.IsEnabled);
                await LoadAsync();
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to update module.", ex); }
        }
    }
}

