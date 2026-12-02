using System.Drawing;
using System.IO;
using System.Text.Json;
using System.Windows.Forms;
using Polarity.WinForms.Services;

namespace Polarity.WinForms.Ui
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
}

