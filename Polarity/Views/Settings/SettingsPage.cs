using System.Drawing;
using System.Windows.Forms;
using Polarity.Services;

namespace Polarity.Ui
{
    [System.ComponentModel.DesignerCategory("Code")]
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

