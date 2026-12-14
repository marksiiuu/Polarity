using System.Drawing;
using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    [System.ComponentModel.DesignerCategory("Code")]
    public class UserManagementPage : PageBase
    {
        private readonly OperationsApiService _api = new();
        private enum ViewMode { EmployeeAccounts, AllUsers, ActivityLogs }
        private ViewMode _mode = ViewMode.EmployeeAccounts;

        private ComboBox _cboView = null!;
        private TextBox _txtSearch = null!;
        private DataGridView _grid = null!;
        private GridPager _pager = null!;
        private List<EmployeeAccountStatusDto> _empAccounts = new();
        private List<UserAccountDto> _users = new();

        public UserManagementPage()
            : base("User Management", "Manage employee system accounts, roles, password resets, and activity logs.")
        {
            AddActions(
                UiKit.Button("+ Create User", ButtonKind.Primary, 140, OnCreateUser),
                UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync())
            );

            _cboView = UiKit.Combo(210);
            _cboView.Items.AddRange(new object[] { "Employee Accounts", "All System Accounts", "User Activity Logs" });
            _cboView.SelectedIndex = 0;
            _cboView.SelectedIndexChanged += async (_, _) =>
            {
                _mode = (ViewMode)_cboView.SelectedIndex;
                await LoadAsync();
            };

            _txtSearch = UiKit.SearchBox("Search employee, email, role, department…", 300);
            _txtSearch.TextChanged += (_, _) => ApplyFilter();
            AddFilters(_cboView, _txtSearch);

            _grid = UiKit.Grid();
            _grid.CellContentClick += OnGridClick;
            SetContent(_grid);

            _pager = new GridPager(_grid);
            SetFooter(_pager);
        }

        public override async Task LoadAsync()
        {
            ShowLoading("Loading user management data…");
            try
            {
                if (_mode == ViewMode.ActivityLogs)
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
                else if (_mode == ViewMode.EmployeeAccounts)
                {
                    _grid.Columns.Clear();
                    _grid.Columns.Add("Code", "Emp ID");
                    _grid.Columns.Add("Name", "Employee Name");
                    _grid.Columns.Add("Dept", "Department");
                    _grid.Columns.Add("Email", "Username / Email");
                    _grid.Columns.Add("Role", "Role");
                    _grid.Columns.Add("Status", "Account Status");
                    UiKit.ColorStatusColumn(_grid, "Status");
                    _grid.Columns.Add(UiKit.GridButton("Primary", "", 160));
                    _grid.Columns.Add(UiKit.GridButton("ResetPw", "Reset PW", 115));

                    _empAccounts = await _api.GetEmployeeAccountsStatusAsync();
                    _users = await _api.GetUsersAsync();
                    ApplyFilter();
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
                    _grid.Columns.Add(UiKit.GridButton("Edit", "Edit", 85));
                    _grid.Columns.Add(UiKit.GridButton("ResetPw", "Reset PW", 115));

                    _users = await _api.GetUsersAsync();
                    ApplyFilter();
                }
            }
            catch (Exception ex) { ShowError("Unable to load data: " + ex.Message, LoadAsync); }
        }

        private void ApplyFilter()
        {
            var term = _txtSearch.Text.Trim();
            if (_mode == ViewMode.EmployeeAccounts)
            {
                var filtered = _empAccounts.Where(e => string.IsNullOrEmpty(term) ||
                    e.FullName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    e.EmployeeCode.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    (e.AccountEmail?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    (e.DepartmentName?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();

                _pager.SetRows(filtered.Select(e => new object[]
                {
                    e.EmployeeCode,
                    e.FullName,
                    e.DepartmentName ?? "—",
                    e.AccountEmail ?? e.EmailAddress ?? "—",
                    e.Role ?? "—",
                    !e.HasAccount ? "No Account" : e.AccountIsActive ? (e.MustChangePassword ? "Reset Pending" : "Active") : "Inactive",
                    e.HasAccount ? "Edit Account" : "Create Account",
                    e.HasAccount ? "Reset PW" : "—"
                }).ToList(), filtered.Select(e => (object?)e).ToList());

                if (_empAccounts.Count == 0) ShowEmpty("No employees found. Register employees first in Employee Management."); else HideState();
            }
            else if (_mode == ViewMode.AllUsers)
            {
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
        }

        private async void OnCreateUser(object? sender, EventArgs e)
        {
            using var dlg = new UserFormDialog();
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }

        private async void OnGridClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0) return;
            var col = _grid.Columns[e.ColumnIndex].Name;
            var tag = _grid.Rows[e.RowIndex].Tag;

            if (tag is EmployeeAccountStatusDto emp)
            {
                if (col == "Primary")
                {
                    if (!emp.HasAccount)
                    {
                        using var dlg = new UserFormDialog(forEmployee: emp);
                        if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
                    }
                    else
                    {
                        var userObj = _users.FirstOrDefault(u => u.Id == emp.UserId);
                        if (userObj != null)
                        {
                            using var dlg = new UserFormDialog(editing: userObj);
                            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
                        }
                    }
                }
                else if (col == "ResetPw" && emp.HasAccount && emp.UserId != null)
                {
                    await DoResetPassword(emp.UserId, emp.FullName, emp.AccountEmail ?? "");
                }
            }
            else if (tag is UserAccountDto u)
            {
                if (col == "Edit")
                {
                    using var dlg = new UserFormDialog(editing: u);
                    if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
                }
                else if (col == "ResetPw")
                {
                    await DoResetPassword(u.Id, u.FullName, u.Email);
                }
            }
        }

        private async Task DoResetPassword(string userId, string fullName, string email)
        {
            var pw = Dialogs.Prompt(this, $"Reset Password — {fullName}",
                "Temporary password (min 8 chars, upper, lower, digit, symbol).\nThe employee will be required to change it on next login:");
            if (pw == null) return;
            try
            {
                await _api.ResetPasswordAsync(userId, pw);
                Dialogs.Info(this, $"Temporary password set for {email}.\nThey will be prompted to set a new password upon next login.");
                await LoadAsync();
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to reset password.", ex); }
        }
    }
}

