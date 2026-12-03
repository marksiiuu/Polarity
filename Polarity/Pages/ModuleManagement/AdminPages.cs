using System.Drawing;
using System.IO;
using System.Text.Json;
using System.Windows.Forms;
using Polarity.Services;

namespace Polarity.Ui
{
    public class BackupRestorePage : PageBase
    {
        private readonly ReportApiService _api = new();
        private readonly Label _lblStatus;

        public BackupRestorePage()
            : base("Backup and Restore", "Export a complete JSON snapshot of your company's tenant database.")
        {
            var card = UiKit.Section("Tenant Data Backup", "Includes products, inventory, sales, procurement, finance, HR, payroll, and branches.", out var body);
            _lblStatus = UiKit.Label("Click 'Export Backup Snapshot' to download a timestamped JSON archive.", 10, Theme.Muted);
            _lblStatus.Location = new Point(0, 10);

            var btnExport = UiKit.Button("Export Backup Snapshot (.json)", ButtonKind.Primary, 240, OnExport);
            btnExport.Location = new Point(0, 50);

            body.Controls.Add(_lblStatus);
            body.Controls.Add(btnExport);
            SetContent(card);
        }

        private async void OnExport(object? sender, EventArgs e)
        {
            using var sfd = new SaveFileDialog
            {
                Filter = "JSON Backup (*.json)|*.json",
                FileName = $"Polarity_Company{Session.CompanyId}_Backup_{DateTime.Now:yyyyMMdd_HHmm}.json"
            };
            if (sfd.ShowDialog(this) != DialogResult.OK) return;

            _lblStatus.Text = "Exporting tenant database snapshot…";
            try
            {
                var json = await _api.ExportBackupAsync();
                var text = JsonSerializer.Serialize(json, new JsonSerializerOptions { WriteIndented = true });
                await File.WriteAllTextAsync(sfd.FileName, text);
                _lblStatus.Text = $"Last backup saved to {sfd.FileName}";
                Dialogs.Info(this, "Backup exported successfully.");
            }
            catch (Exception ex)
            {
                _lblStatus.Text = "Backup export failed.";
                Dialogs.Error(this, "Unable to export backup.", ex);
            }
        }
    }

    public class SettingsPage : PageBase
    {
        public SettingsPage()
            : base("Settings", "System configuration, tenant context, and security overview.")
        {
            var card = UiKit.Section("System & Tenant Configuration", null, out var body);
            string info =
                $"Application:       Polarity IT Trading ERP\n" +
                $"API Endpoint:      {ApiClientBase.ApiBaseUrl}\n" +
                $"Signed-In User:    {Session.Current.FullName} ({Session.Current.Email})\n" +
                $"Assigned Role:     {Session.PrimaryRole}\n" +
                $"Tenant Company ID: {Session.CompanyId}\n" +
                $"Currency Symbol:   {Theme.Currency} (PHP)\n" +
                $"Authentication:    ASP.NET Core Identity + JWT Bearer";

            var lbl = UiKit.Label(info, 10.5f, Theme.Text);
            lbl.Location = new Point(0, 10);
            body.Controls.Add(lbl);
            SetContent(card);
        }
    }

    public class ModuleManagementPage : PageBase
    {
        private readonly OperationsApiService _api = new();
        private readonly ComboBox _cboCompany = UiKit.Combo(280);
        private readonly DataGridView _grid = UiKit.Grid();
        private List<CompanyModulesDto> _companies = new();

        public ModuleManagementPage()
            : base("Module Management", "Configure enabled modules per tenant (9 core modules are always enabled).")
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

