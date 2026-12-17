using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.Services;
using Polarity.Ui;

namespace Polarity
{
    public partial class DashboardForm : Form
    {
        private readonly InventoryApiService _inventoryApi = new();
        private readonly OperationsApiService _opsApi = new();
        private readonly MasterAdminApiService _termsApi = new();
        private SidebarNav _sidebar = null!;
        private bool _isLoggingOut;
        private bool _loadingBranches;
        private bool _termsDialogOpen;
        private string? _dismissedTermsStamp;
        private string _currentNavKey = "dashboard";
        private System.Windows.Forms.Timer? _termsCheckTimer;

        private sealed record TopBranchOpt(int? BranchId, string Label)
        {
            public override string ToString() => Label;
        }

        public DashboardForm()
        {
            InitializeComponent();
            AppBranding.ApplyIcon(this);
            Session.ResetBranchContext();
            BuildShell();
            _ = LoadTopBranchesAsync();
            Navigate(Session.IsSubscriptionCancelled ? "subscription" : "dashboard");
            Shown += async (_, _) =>
            {
                await CheckUpdatedTermsAsync();
                StartTermsWatcher();
            };
            FormClosed += (_, _) =>
            {
                _termsCheckTimer?.Stop();
                _termsCheckTimer?.Dispose();
                if (!_isLoggingOut) Application.Exit();
            };
        }

        private void BuildShell()
        {
            Font = Theme.Body;

            pnlSidebarHost.Controls.Clear();
            _sidebar = new SidebarNav { Dock = DockStyle.Fill };
            _sidebar.ItemSelected += Navigate;
            pnlSidebarHost.Controls.Add(_sidebar);

            lblContext.Text = Session.IsSignedIn
                ? $"Company #{Session.CompanyId} • {DateTime.Now:dddd, MMM dd, yyyy}"
                : DateTime.Now.ToString("dddd, MMM dd, yyyy");

            UiKit.AttachButtonAutoFit(btnTerms, 88);
            UiKit.AttachButtonAutoFit(btnSignOut, 100);
            _cboBranch.Width = 290;
            _cboBranch.DropDownWidth = 340;
            void PositionTopbarControls()
            {
                if (pnlTopbar.ClientSize.Width > 0)
                {
                    btnSignOut.Left = pnlTopbar.ClientSize.Width - btnSignOut.Width - 28;
                    btnTerms.Left = btnSignOut.Left - btnTerms.Width - 10;
                }
                int rightAnchor = btnTerms.Left - 14;
                int minLeft = lblContext.Right + 16;
                int targetWidth = Math.Max(180, Math.Min(290, rightAnchor - minLeft));
                _cboBranch.Width = targetWidth;
                _cboBranch.Left = Math.Max(minLeft, rightAnchor - _cboBranch.Width);
            }
            PositionTopbarControls();
            pnlTopbar.Resize += (_, _) => PositionTopbarControls();
            lblContext.SizeChanged += (_, _) => PositionTopbarControls();
            btnTerms.SizeChanged += (_, _) => PositionTopbarControls();
            btnSignOut.SizeChanged += (_, _) => PositionTopbarControls();
            _cboBranch.SelectedIndexChanged += OnTopBranchChanged;
            if (_cboBranch.Items.Count > 0)
                _cboBranch.SelectedIndex = 0;
            _cboBranch.Visible = !Session.IsSubscriptionCancelled && Session.IsModuleEnabled(ErpModules.Branches);
            btnTerms.Visible = !Session.IsSubscriptionCancelled;
        }

        private async Task LoadTopBranchesAsync()
        {
            if (!Session.IsSignedIn || Session.IsSubscriptionCancelled || !Session.IsModuleEnabled(ErpModules.Branches)) return;
            _loadingBranches = true;
            int? previousBranchId = Session.ActiveBranchId;
            try
            {
                var branches = await _opsApi.GetBranchesAsync();
                _cboBranch.Items.Clear();
                _cboBranch.Items.Add(new TopBranchOpt(null, "All Branches (Consolidated)"));
                int selectIdx = 0;
                Branch? matchedUserBranch = null;
                foreach (var b in branches.Where(x => x.IsActive).OrderByDescending(x => x.IsHeadOffice).ThenBy(x => x.BranchId))
                {
                    string label = b.IsHeadOffice ? $"{b.BranchCode} — {b.BranchName} (Main Branch)" : $"{b.BranchCode} — {b.BranchName}";
                    int idx = _cboBranch.Items.Add(new TopBranchOpt(b.BranchId, label));
                    if ((Session.Current.BranchId.HasValue && Session.Current.BranchId.Value == b.BranchId) ||
                        (!string.IsNullOrWhiteSpace(Session.Current.Branch) &&
                         (string.Equals(Session.Current.Branch, b.BranchName, StringComparison.OrdinalIgnoreCase) ||
                          (b.IsHeadOffice && Session.Current.Branch.Contains("Main", StringComparison.OrdinalIgnoreCase)))))
                    {
                        matchedUserBranch = b;
                        selectIdx = idx;
                    }
                }

                // Main Branch (Branch 1 / IsHeadOffice) & Admins default/can switch across Consolidated + any branch.
                // Sub-branch non-Manager staff remain scoped to their assigned branch.
                bool isMainBranchOrAdmin = Session.IsAdminOrAbove
                    || matchedUserBranch == null
                    || matchedUserBranch.IsHeadOffice;
                if (Session.IsAdminOrAbove || matchedUserBranch == null)
                    selectIdx = 0;

                if (isMainBranchOrAdmin && previousBranchId.HasValue)
                {
                    for (int i = 0; i < _cboBranch.Items.Count; i++)
                    {
                        if (_cboBranch.Items[i] is TopBranchOpt opt && opt.BranchId == previousBranchId.Value)
                        {
                            selectIdx = i;
                            break;
                        }
                    }
                }

                _cboBranch.Enabled = isMainBranchOrAdmin || Session.IsManagerOrAbove;
                _cboBranch.SelectedIndex = selectIdx;
                if (_cboBranch.SelectedItem is TopBranchOpt sel)
                {
                    Session.ActiveBranchId = sel.BranchId;
                    Session.ActiveBranchName = sel.BranchId.HasValue ? sel.Label : null;
                    if (Session.ActiveBranchId != previousBranchId && _pnlContent.Controls.Count > 0 && _pnlContent.Controls[0] is PageBase activePage)
                        _ = activePage.LoadAsync();
                }
            }
            catch { }
            finally { _loadingBranches = false; }
        }

        private void OnTopBranchChanged(object? sender, EventArgs e)
        {
            if (_loadingBranches) return;
            if (_cboBranch.SelectedItem is TopBranchOpt sel)
            {
                Session.ActiveBranchId = sel.BranchId;
                Session.ActiveBranchName = sel.BranchId.HasValue ? sel.Label : null;
                if (_pnlContent.Controls.Count > 0 && _pnlContent.Controls[0] is PageBase pb)
                    _ = pb.LoadAsync();
            }
        }

        private void StartTermsWatcher()
        {
            if (!Session.IsSignedIn || !Session.IsInRole(AppRoles.Administrator)) return;
            _termsCheckTimer?.Dispose();
            _termsCheckTimer = new System.Windows.Forms.Timer { Interval = 30_000 };
            _termsCheckTimer.Tick += async (_, _) => await CheckUpdatedTermsAsync();
            _termsCheckTimer.Start();
        }

        private async Task CheckUpdatedTermsAsync()
        {
            if (_isLoggingOut || _termsDialogOpen || !Session.IsSignedIn || Session.IsSubscriptionCancelled || !Session.IsInRole(AppRoles.Administrator) || IsDisposed)
                return;

            try
            {
                var terms = await _termsApi.GetTermsAsync();
                UpdateTermsButtonHighlight(terms.RequiresAcknowledgment);
                if (!terms.RequiresAcknowledgment)
                {
                    _dismissedTermsStamp = null;
                    return;
                }
                if (string.Equals(_dismissedTermsStamp, terms.VersionStamp, StringComparison.Ordinal))
                    return;

                ShowTermsDialog(terms, isUpdateNotification: true);
            }
            catch { }
        }

        private void UpdateTermsButtonHighlight(bool hasNewTerms)
        {
            if (btnTerms.IsDisposed) return;
            btnTerms.Text = hasNewTerms ? "Terms (New)" : "Terms";
            btnTerms.ForeColor = hasNewTerms ? Theme.Gold : Color.White;
            btnTerms.FlatAppearance.BorderColor = hasNewTerms ? Theme.Gold : Color.FromArgb(39, 55, 76);
        }

        private void ShowTermsDialog(TermsDto terms, bool isUpdateNotification)
        {
            if (_termsDialogOpen || IsDisposed) return;
            _termsDialogOpen = true;
            try
            {
                using var dlg = new TermsViewerDialog(terms, isUpdateNotification);
                dlg.ShowDialog(this);
                if (dlg.Acknowledged)
                {
                    _dismissedTermsStamp = null;
                    UpdateTermsButtonHighlight(false);
                }
                else if (terms.RequiresAcknowledgment)
                {
                    _dismissedTermsStamp = terms.VersionStamp;
                    UpdateTermsButtonHighlight(true);
                }
            }
            finally
            {
                _termsDialogOpen = false;
            }
        }

        private async void btnTerms_Click(object? sender, EventArgs e)
        {
            try
            {
                var terms = await _termsApi.GetTermsAsync();
                ShowTermsDialog(terms, isUpdateNotification: terms.RequiresAcknowledgment);
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Unable to open Terms & Conditions.", ex);
            }
        }

        private void btnSignOut_Click(object? sender, EventArgs e)
        {
            if (Dialogs.Confirm(this, "Log out of Polarity ERP?", "Logout"))
            {
                _isLoggingOut = true;
                Session.ResetBranchContext();
                Close();
                Application.Restart();
            }
        }

        private void Navigate(string key)
        {
            if (key != "modules" && !Session.IsModuleEnabled(key))
            {
                Dialogs.Warn(this, "This module is not enabled for your organization.");
                return;
            }
            _currentNavKey = key;
            _sidebar.SetActive(key);

            PageBase page = key switch
            {
                "dashboard" => new DashboardPage(Navigate),
                "my_attendance" => new MyAttendancePage(),
                "pos" => new PosPage(() => Navigate("sales")),
                "sales" => new SalesManagementPage(() => Navigate("pos")),
                "customers" => new CustomersPage(),
                "inventory" => new InventoryPage(_inventoryApi, ShowAddProduct, OpenEditProduct),
                "suppliers" => new SuppliersPage(),
                "procurement" => new ProcurementPage(),
                "deliveries" => new DeliveriesPage(),
                "finance" => new FinancePage(),
                "payroll" => new PayrollPage(),
                "employees" => new EmployeePage(),
                "departments" => new DepartmentPage(),
                "leave_attendance" => new LeaveAttendancePage(),
                "users" => new UserManagementPage(),
                "branches" => new BranchManagementPage(RefreshTopBranchesAsync),
                "modules" => new ModuleManagementPage(),
                "reports" => new ReportsPage(),
                "backup" => new BackupRestorePage(),
                "subscription" => new SubscriptionPage(RefreshSubscriptionSessionAsync),
                "settings" => new SettingsPage(RefreshAfterSubscriptionUpgradeAsync),
                _ => new DashboardPage(Navigate)
            };

            ShowPage(page);
        }

        public Task RefreshTopBranchesAsync() => LoadTopBranchesAsync();

        public Task RefreshAfterSubscriptionUpgradeAsync(string[] enabledModules) =>
            RefreshSubscriptionSessionAsync(enabledModules, null);

        public async Task RefreshSubscriptionSessionAsync(string[] enabledModules, string? subscriptionStatus)
        {
            if (Session.IsSignedIn)
            {
                Session.Current.EnabledModules = enabledModules ?? Array.Empty<string>();
                if (!string.IsNullOrWhiteSpace(subscriptionStatus))
                    Session.Current.SubscriptionStatus = subscriptionStatus;
            }

            var oldSidebar = _sidebar;
            pnlSidebarHost.Controls.Clear();
            _sidebar = new SidebarNav { Dock = DockStyle.Fill };
            _sidebar.ItemSelected += Navigate;
            pnlSidebarHost.Controls.Add(_sidebar);
            _sidebar.SetActive(_currentNavKey);
            oldSidebar?.Dispose();

            _cboBranch.Visible = !Session.IsSubscriptionCancelled && Session.IsModuleEnabled(ErpModules.Branches);
            btnTerms.Visible = !Session.IsSubscriptionCancelled;
            if (_cboBranch.Visible)
                await LoadTopBranchesAsync();
        }

        private void ShowPage(PageBase page)
        {
            var old = _pnlContent.Controls.Cast<Control>().ToList();
            _pnlContent.SuspendLayout();
            _pnlContent.Controls.Clear();
            _pnlContent.Controls.Add(page);
            _pnlContent.ResumeLayout();
            foreach (var c in old) c.Dispose();
            _ = page.LoadAsync();
        }

        private void ShowAddProduct()
        {
            var old = _pnlContent.Controls.Cast<Control>().ToList();
            _pnlContent.Controls.Clear();
            foreach (var c in old) c.Dispose();
            var addProduct = new AddProductControl(
                _inventoryApi,
                onSaved: () => Navigate("inventory"),
                onCancel: () => Navigate("inventory"));
            _pnlContent.Controls.Add(addProduct);
        }

        private void OpenEditProduct(Product product)
        {
            var old = _pnlContent.Controls.Cast<Control>().ToList();
            _pnlContent.Controls.Clear();
            foreach (var c in old) c.Dispose();
            var editControl = new EditProductControl(
                _inventoryApi,
                product,
                onSaved: () => Navigate("inventory"),
                onCancel: () => Navigate("inventory"));
            _pnlContent.Controls.Add(editControl);
        }
    }

    internal sealed class TermsViewerDialog : Form
    {
        private readonly MasterAdminApiService _api = new();
        private readonly TermsDto _terms;
        private readonly Label _lblTitle, _lblMeta;
        private readonly TextBox _txtContent;
        private readonly Button _btnAccept;
        private readonly Button _btnClose;
        private readonly CheckBox _chkDontShowAgain;

        public bool Acknowledged { get; private set; }

        public TermsViewerDialog(TermsDto terms, bool isUpdateNotification = false)
        {
            _terms = terms;
            Text = isUpdateNotification ? "Updated Terms & Conditions" : "Terms & Conditions";
            ClientSize = new Size(700, 530);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = Theme.Card;
            ForeColor = Theme.Text;
            AppBranding.ApplyIcon(this);

            int contentW = ClientSize.Width - 48;
            _lblTitle = UiKit.Label(
                isUpdateNotification ? $"New Terms & Conditions Published ({terms.VersionLabel}) — {terms.Title}" : terms.Title,
                12.5f, Theme.Gold, true);
            _lblTitle.UseMnemonic = false;
            _lblTitle.MaximumSize = new Size(contentW, 0);
            _lblTitle.Location = new Point(24, 18);
            int titleH = _lblTitle.GetPreferredSize(new Size(contentW, 0)).Height;

            _lblMeta = UiKit.Label(
                $"{terms.VersionLabel}  •  Effective: {terms.UpdatedAt.ToLocalTime():MMM dd, yyyy hh:mm tt}  •  By {terms.UpdatedBy ?? "Super Admin"}",
                8.5f, isUpdateNotification ? Theme.Gold : Theme.Muted, false);
            _lblMeta.UseMnemonic = false;
            _lblMeta.MaximumSize = new Size(contentW, 0);
            _lblMeta.Location = new Point(24, 18 + titleH + 6);
            int metaH = _lblMeta.GetPreferredSize(new Size(contentW, 0)).Height;

            int topY = 18 + titleH + 6 + metaH + 10;
            if (isUpdateNotification)
            {
                var lblBanner = UiKit.Label(
                    "The Platform Administrator updated the Terms & Conditions. Please review and click Accept to acknowledge.",
                    9f, Theme.Info, true);
                lblBanner.UseMnemonic = false;
                lblBanner.MaximumSize = new Size(contentW, 0);
                lblBanner.Location = new Point(24, topY);
                int bannerH = lblBanner.GetPreferredSize(new Size(contentW, 0)).Height;
                Controls.Add(lblBanner);
                topY += bannerH + 10;
            }

            _chkDontShowAgain = new CheckBox
            {
                Text = "Don't show again",
                Checked = false,
                Visible = terms.RequiresAcknowledgment,
                AutoSize = true,
                ForeColor = Theme.Text,
                BackColor = Color.Transparent,
                Font = Theme.Font(9f),
                Cursor = Cursors.Hand
            };

            _btnAccept = UiKit.Button("I Acknowledge & Accept", ButtonKind.Primary, 195, OnAcceptAsync);
            _btnAccept.Visible = terms.RequiresAcknowledgment;

            _btnClose = UiKit.Button(terms.RequiresAcknowledgment ? "Close" : "Close", ButtonKind.Secondary, 120, OnCloseAsync);

            int btnY = ClientSize.Height - 54;
            _txtContent = new TextBox
            {
                Location = new Point(24, topY),
                Size = new Size(contentW, Math.Max(220, btnY - topY - 14)),
                Multiline = true,
                ReadOnly = true,
                ShortcutsEnabled = false,
                ContextMenuStrip = new ContextMenuStrip(),
                TabStop = false,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Theme.Navy,
                ForeColor = Theme.Text,
                BorderStyle = BorderStyle.FixedSingle,
                Font = Theme.Font(10f),
                Text = terms.Content
            };
            _txtContent.SelectionStart = 0;
            _txtContent.SelectionLength = 0;

            void PositionButtons()
            {
                int right = ClientSize.Width - 24;
                int y = ClientSize.Height - 52;
                _chkDontShowAgain.Location = new Point(24, y + 8);
                if (_btnAccept.Visible)
                {
                    _btnAccept.Location = new Point(right - _btnAccept.Width, y);
                    _btnClose.Location = new Point(_btnAccept.Left - _btnClose.Width - 10, y);
                }
                else
                {
                    _btnClose.Location = new Point(right - _btnClose.Width, y);
                }
            }
            PositionButtons();
            _btnAccept.SizeChanged += (_, _) => PositionButtons();
            _btnClose.SizeChanged += (_, _) => PositionButtons();
            Shown += (_, _) => PositionButtons();

            Controls.Add(_lblTitle);
            Controls.Add(_lblMeta);
            Controls.Add(_txtContent);
            Controls.Add(_chkDontShowAgain);
            Controls.Add(_btnAccept);
            Controls.Add(_btnClose);
        }

        private async void OnCloseAsync(object? sender, EventArgs e)
        {
            if (_chkDontShowAgain.Checked && _terms.RequiresAcknowledgment && !Acknowledged)
            {
                _btnClose.Enabled = false;
                _btnAccept.Enabled = false;
                try
                {
                    await _api.AcknowledgeTermsAsync(_terms.VersionStamp);
                    Acknowledged = true;
                }
                catch { }
            }
            Close();
        }

        private async void OnAcceptAsync(object? sender, EventArgs e)
        {
            _btnAccept.Enabled = false;
            try
            {
                await _api.AcknowledgeTermsAsync(_terms.VersionStamp);
                Acknowledged = true;
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Unable to record Terms & Conditions acknowledgment.", ex);
                _btnAccept.Enabled = true;
            }
        }
    }
}
