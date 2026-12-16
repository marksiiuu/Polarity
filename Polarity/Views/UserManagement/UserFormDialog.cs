using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    [System.ComponentModel.DesignerCategory("Code")]
    internal sealed class UserFormDialog : DialogBase
    {
        private readonly OperationsApiService _api = new();
        private readonly UserAccountDto? _editing;
        private readonly EmployeeAccountStatusDto? _forEmployee;
        private readonly TextBox _name = UiKit.NameBox("Full name *", 400);
        private readonly TextBox _email = UiKit.TextBox("Work email *", 400);
        private readonly TextBox _pw = UiKit.TextBox("Temporary password *", 400);
        private readonly ComboBox _cboRole = UiKit.Combo(190);
        private readonly ComboBox _cboBranch = UiKit.Combo(190);
        private readonly ComboBox _cboCompany = UiKit.Combo(400);
        private readonly CheckBox _active = new() { Text = "Account Active", Checked = true, ForeColor = Theme.Text, AutoSize = true };
        private readonly CheckBox _chkFinRelease = new() { Text = "Can Release Payroll Funds (Finance Sign-off)", Checked = false, ForeColor = Theme.Gold, AutoSize = true, Margin = new Padding(0, 6, 0, 4) };
        private readonly Button _save;

        private record CompOpt(int Id, string Name) { public override string ToString() => Name; }

        public UserFormDialog(UserAccountDto? editing = null, EmployeeAccountStatusDto? forEmployee = null)
            : base(editing != null ? $"Edit User — {editing.FullName}"
                 : forEmployee != null ? $"Create Account — {forEmployee.FullName} ({forEmployee.EmployeeCode})"
                 : "Create User Account", 470, editing == null ? 550 : 495)
        {
            _editing = editing;
            _forEmployee = forEmployee;
            _pw.UseSystemPasswordChar = true;

            foreach (var r in AppRoles.All)
            {
                if (r == AppRoles.SuperAdmin && !Session.IsInRole(AppRoles.SuperAdmin)) continue;
                _cboRole.Items.Add(r);
            }
            _cboRole.SelectedIndex = _cboRole.Items.Count - 1;

            _cboBranch.Items.Add("Main Branch");
            _cboBranch.SelectedIndex = 0;

            var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            stack.Controls.Add(UiKit.Field("Full Name *", _name, 400));
            if (editing == null)
            {
                stack.Controls.Add(UiKit.Field("Email *", _email, 400));
                stack.Controls.Add(UiKit.Field("Temporary Password * (8+ chars, Aa1!)", _pw, 400));
            }

            var row = new FlowLayoutPanel { Width = 420, Height = 66, Margin = Padding.Empty, WrapContents = false };
            row.Controls.Add(UiKit.Field("Role *", _cboRole, 190));
            row.Controls.Add(UiKit.Field("Branch", _cboBranch, 190));
            stack.Controls.Add(row);

            if (Session.IsInRole(AppRoles.SuperAdmin))
                stack.Controls.Add(UiKit.Field("Company", _cboCompany, 400));

            if (forEmployee != null)
            {
                _name.Text = forEmployee.FullName;
                _email.Text = forEmployee.EmailAddress ?? "";
                if (forEmployee.Position.StartsWith("Administrator", StringComparison.OrdinalIgnoreCase))
                    _cboRole.SelectedItem = AppRoles.Administrator;
                else if (forEmployee.Position.StartsWith("Manager", StringComparison.OrdinalIgnoreCase))
                    _cboRole.SelectedItem = AppRoles.Manager;
                else
                    _cboRole.SelectedItem = AppRoles.Staff;
            }

            if (editing != null)
            {
                _name.Text = editing.FullName;
                _cboRole.SelectedItem = editing.Roles.FirstOrDefault() ?? AppRoles.Staff;
                _active.Checked = editing.IsActive;
                _chkFinRelease.Checked = editing.CanReleaseFinance;
                stack.Controls.Add(_active);
            }

            stack.Controls.Add(_chkFinRelease);
            _cboRole.SelectedIndexChanged += (_, _) =>
            {
                var r = _cboRole.SelectedItem?.ToString();
                _chkFinRelease.Visible = r is AppRoles.Manager or AppRoles.Administrator or AppRoles.SuperAdmin;
                if (r is AppRoles.Administrator or AppRoles.SuperAdmin) _chkFinRelease.Checked = true;
            };

            Body.Controls.Add(stack);

            _save = AddFooterButton("Save User", ButtonKind.Primary, OnSave, 130);
            AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);

            Load += async (_, _) => await LoadLookupsAsync();
        }

        private async Task LoadLookupsAsync()
        {
            try
            {
                if (Session.IsModuleEnabled(ErpModules.Branches))
                {
                    var branches = (await _api.GetBranchesAsync()).Where(x => x.IsActive)
                        .OrderByDescending(x => x.IsHeadOffice).ThenBy(x => x.BranchId).ToList();
                    if (branches.Count > 0)
                    {
                        _cboBranch.Items.Clear();
                        foreach (var b in branches)
                            _cboBranch.Items.Add(b.BranchName);
                        _cboBranch.SelectedIndex = 0;
                    }
                }
                if (_editing?.Branch != null && _cboBranch.Items.Contains(_editing.Branch))
                    _cboBranch.SelectedItem = _editing.Branch;

                if (Session.IsInRole(AppRoles.SuperAdmin))
                {
                    var comps = await _api.GetCompaniesAsync();
                    foreach (var c in comps)
                        _cboCompany.Items.Add(new CompOpt(c.CompanyId, $"{c.CompanyName} ({c.CompanyCode})"));
                    int targetComp = _editing?.CompanyId ?? Session.CompanyId;
                    for (int i = 0; i < _cboCompany.Items.Count; i++)
                        if (((CompOpt)_cboCompany.Items[i]!).Id == targetComp) _cboCompany.SelectedIndex = i;
                }
            }
            catch { }
        }

        private async void OnSave(object? sender, EventArgs e)
        {
            if (!UiKit.IsValidPersonName(_name.Text)) { Dialogs.Warn(this, "Full name is required and must contain letters only (no numbers)."); return; }
            _save.Enabled = false;
            try
            {
                string role = _cboRole.SelectedItem?.ToString() ?? AppRoles.Staff;
                string branch = _cboBranch.SelectedItem?.ToString() ?? "Main Branch";
                int? compId = (_cboCompany.SelectedItem as CompOpt)?.Id ?? Session.CompanyId;

                if (_editing == null)
                {
                    if (string.IsNullOrWhiteSpace(_email.Text) || string.IsNullOrWhiteSpace(_pw.Text))
                    {
                        Dialogs.Warn(this, "Email and temporary password are required.");
                        return;
                    }
                    await _api.CreateUserAsync(_name.Text.Trim(), _email.Text.Trim(), _pw.Text, role, compId, branch, _forEmployee?.EmployeeId, _chkFinRelease.Checked);
                }
                else
                {
                    await _api.UpdateUserAsync(_editing.Id, _name.Text.Trim(), role, compId, branch, _active.Checked, _chkFinRelease.Checked);
                }
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to save user.", ex); }
            finally { _save.Enabled = true; }
        }
    }
}

