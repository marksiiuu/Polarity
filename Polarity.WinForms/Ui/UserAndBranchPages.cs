using System.Drawing;
using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.WinForms.Services;

namespace Polarity.WinForms.Ui
{
    public class UserManagementPage : PageBase
    {
        private readonly OperationsApiService _api = new();
        private bool _showLogs;
        private TextBox _txtSearch = null!;
        private DataGridView _grid = null!;
        private GridPager _pager = null!;
        private List<UserAccountDto> _users = new();

        public UserManagementPage()
            : base("User Management", "Manage user accounts, role assignments, branches, password resets, and activity logs.")
        {
            var btnToggle = UiKit.Button("View Activity Logs", ButtonKind.Secondary, 160, null);
            btnToggle.Click += async (_, _) =>
            {
                _showLogs = !_showLogs;
                btnToggle.Text = _showLogs ? "View User Accounts" : "View Activity Logs";
                await LoadAsync();
            };

            AddActions(
                UiKit.Button("+ Create User", ButtonKind.Primary, 140, OnCreateUser),
                btnToggle,
                UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync())
            );

            _txtSearch = UiKit.SearchBox("Search name, email, role…", 300);
            _txtSearch.TextChanged += (_, _) => { if (!_showLogs) ApplyUserFilter(); };
            AddFilters(_txtSearch);

            _grid = UiKit.Grid();
            _grid.CellContentClick += OnGridClick;
            SetContent(_grid);

            _pager = new GridPager(_grid);
            SetFooter(_pager);
        }

        public override async Task LoadAsync()
        {
            ShowLoading(_showLogs ? "Loading user activity logs…" : "Loading user accounts…");
            try
            {
                if (_showLogs)
                {
                    _grid.Columns.Clear();
                    _grid.Columns.Add("Time", "Timestamp");
                    _grid.Columns.Add("User", "User");
                    _grid.Columns.Add("Action", "Action");
                    _grid.Columns.Add("Entity", "Entity");
                    _grid.Columns.Add("Details", "Details");

                    var logs = await _api.GetAuditLogsAsync();
                    _pager.SetRows(logs.Select(l => new object[]
                    {
                        l.Timestamp.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"),
                        l.UserName ?? "—", l.Action, l.EntityType, l.Details ?? ""
                    }).ToList());
                    if (logs.Count == 0) ShowEmpty("No activity logs recorded yet."); else HideState();
                }
                else
                {
                    _grid.Columns.Clear();
                    _grid.Columns.Add("Name", "Full Name");
                    _grid.Columns.Add("Email", "Email");
                    _grid.Columns.Add("Role", "Role");
                    _grid.Columns.Add("Company", "Company ID");
                    _grid.Columns.Add("Branch", "Branch");
                    _grid.Columns.Add("Status", "Status");
                    UiKit.ColorStatusColumn(_grid, "Status");
                    _grid.Columns.Add(UiKit.GridButton("Edit", "Edit", 70));
                    _grid.Columns.Add(UiKit.GridButton("ResetPw", "Reset PW", 90));

                    _users = await _api.GetUsersAsync();
                    ApplyUserFilter();
                }
            }
            catch (Exception ex) { ShowError("Unable to load data: " + ex.Message, LoadAsync); }
        }

        private void ApplyUserFilter()
        {
            var term = _txtSearch.Text.Trim();
            var filtered = _users.Where(u => string.IsNullOrEmpty(term) ||
                u.FullName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                u.Email.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                u.Roles.Any(r => r.Contains(term, StringComparison.OrdinalIgnoreCase))).ToList();

            _pager.SetRows(filtered.Select(u => new object[]
            {
                u.FullName, u.Email, string.Join(", ", u.Roles),
                u.CompanyId?.ToString() ?? "—", u.Branch ?? "Main Branch",
                u.IsActive ? "Active" : "Inactive", "Edit", "Reset PW"
            }).ToList(), filtered.Select(u => (object?)u).ToList());

            if (_users.Count == 0) ShowEmpty("No user accounts found."); else HideState();
        }

        private async void OnCreateUser(object? sender, EventArgs e)
        {
            using var dlg = new UserFormDialog();
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }

        private async void OnGridClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].Tag is not UserAccountDto u) return;
            var col = _grid.Columns[e.ColumnIndex].Name;
            if (col == "Edit")
            {
                using var dlg = new UserFormDialog(u);
                if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
            }
            else if (col == "ResetPw")
            {
                var pw = Dialogs.Prompt(this, $"Reset Password — {u.FullName}", "New password (min 8 chars, upper, lower, digit, symbol):");
                if (pw == null) return;
                try
                {
                    await _api.ResetPasswordAsync(u.Id, pw);
                    Dialogs.Info(this, $"Password reset for {u.Email}.");
                }
                catch (Exception ex) { Dialogs.Error(this, "Unable to reset password.", ex); }
            }
        }

        private sealed class UserFormDialog : DialogBase
        {
            private readonly OperationsApiService _api = new();
            private readonly UserAccountDto? _editing;
            private readonly TextBox _name = UiKit.TextBox("Full name *", 400);
            private readonly TextBox _email = UiKit.TextBox("Work email *", 400);
            private readonly TextBox _pw = UiKit.TextBox("Initial password *", 400);
            private readonly ComboBox _cboRole = UiKit.Combo(190);
            private readonly ComboBox _cboBranch = UiKit.Combo(190);
            private readonly ComboBox _cboCompany = UiKit.Combo(400);
            private readonly CheckBox _active = new() { Text = "Account Active", Checked = true, ForeColor = Theme.Text, AutoSize = true };
            private readonly Button _save;

            private record CompOpt(int Id, string Name) { public override string ToString() => Name; }

            public UserFormDialog(UserAccountDto? editing = null)
                : base(editing == null ? "Create User Account" : $"Edit User — {editing.FullName}", 470, editing == null ? 510 : 450)
            {
                _editing = editing;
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
                    stack.Controls.Add(UiKit.Field("Password * (8+ chars, Aa1!)", _pw, 400));
                }

                var row = new FlowLayoutPanel { Width = 420, Height = 66, Margin = Padding.Empty, WrapContents = false };
                row.Controls.Add(UiKit.Field("Role *", _cboRole, 190));
                row.Controls.Add(UiKit.Field("Branch", _cboBranch, 190));
                stack.Controls.Add(row);

                if (Session.IsInRole(AppRoles.SuperAdmin))
                    stack.Controls.Add(UiKit.Field("Company", _cboCompany, 400));

                if (editing != null)
                {
                    _name.Text = editing.FullName;
                    _cboRole.SelectedItem = editing.Roles.FirstOrDefault() ?? AppRoles.Staff;
                    _active.Checked = editing.IsActive;
                    stack.Controls.Add(_active);
                }

                Body.Controls.Add(stack);

                _save = AddFooterButton("Save User", ButtonKind.Primary, OnSave, 130);
                AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);

                Load += async (_, _) => await LoadLookupsAsync();
            }

            private async Task LoadLookupsAsync()
            {
                try
                {
                    var branches = await _api.GetBranchesAsync();
                    foreach (var b in branches.Where(x => x.IsActive))
                        if (!_cboBranch.Items.Contains(b.BranchName))
                            _cboBranch.Items.Add(b.BranchName);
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
                if (string.IsNullOrWhiteSpace(_name.Text)) { Dialogs.Warn(this, "Full name is required."); return; }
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
                            Dialogs.Warn(this, "Email and password are required.");
                            return;
                        }
                        await _api.CreateUserAsync(_name.Text.Trim(), _email.Text.Trim(), _pw.Text, role, compId, branch);
                    }
                    else
                    {
                        await _api.UpdateUserAsync(_editing.Id, _name.Text.Trim(), role, compId, branch, _active.Checked);
                    }
                    DialogResult = DialogResult.OK;
                }
                catch (Exception ex) { Dialogs.Error(this, "Unable to save user.", ex); }
                finally { _save.Enabled = true; }
            }
        }
    }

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

        private sealed class BranchDialog : DialogBase
        {
            private readonly OperationsApiService _api = new();
            private readonly Branch? _editing;
            private readonly TextBox _code = UiKit.TextBox("e.g. BR-MAIN", 400);
            private readonly TextBox _name = UiKit.TextBox("Branch name", 400);
            private readonly TextBox _addr = UiKit.TextBox("Address", 400);
            private readonly TextBox _phone = UiKit.TextBox("Contact number", 400);
            private readonly CheckBox _active = new() { Text = "Active", Checked = true, ForeColor = Theme.Text, AutoSize = true };
            private readonly Button _save;

            public BranchDialog(Branch? editing = null) : base(editing == null ? "Add Branch" : "Edit Branch", 470, 440)
            {
                _editing = editing;
                var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
                stack.Controls.Add(UiKit.Field("Branch Code *", _code, 400));
                stack.Controls.Add(UiKit.Field("Branch Name *", _name, 400));
                stack.Controls.Add(UiKit.Field("Address", _addr, 400));
                stack.Controls.Add(UiKit.Field("Contact Number", _phone, 400));
                stack.Controls.Add(_active);
                Body.Controls.Add(stack);

                if (editing != null)
                {
                    _code.Text = editing.BranchCode;
                    _name.Text = editing.BranchName;
                    _addr.Text = editing.Address ?? "";
                    _phone.Text = editing.ContactNumber ?? "";
                    _active.Checked = editing.IsActive;
                }

                _save = AddFooterButton("Save", ButtonKind.Primary, OnSave);
                AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);
            }

            private async void OnSave(object? sender, EventArgs e)
            {
                if (string.IsNullOrWhiteSpace(_code.Text) || string.IsNullOrWhiteSpace(_name.Text))
                {
                    Dialogs.Warn(this, "Branch code and name are required.");
                    return;
                }
                _save.Enabled = false;
                try
                {
                    var b = new Branch { BranchCode = _code.Text.Trim(), BranchName = _name.Text.Trim(), Address = _addr.Text.Trim(), ContactNumber = _phone.Text.Trim(), IsActive = _active.Checked };
                    if (_editing == null) await _api.CreateBranchAsync(b);
                    else await _api.UpdateBranchAsync(_editing.BranchId, b);
                    DialogResult = DialogResult.OK;
                }
                catch (Exception ex) { Dialogs.Error(this, "Unable to save branch.", ex); }
                finally { _save.Enabled = true; }
            }
        }
    }
}

