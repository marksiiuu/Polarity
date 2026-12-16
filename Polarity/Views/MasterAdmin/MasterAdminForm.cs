using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.Services;
using Polarity.Ui;

namespace Polarity
{
    /// <summary>
    /// Separate Master Admin (SaaS Control Center) UI for Super Admin to monitor subscription sales,
    /// create/manage companies, manage subscriptions, configure per-tenant modules, and manage platform users.
    /// </summary>
    [System.ComponentModel.DesignerCategory("Code")]
    public class MasterAdminForm : Form
    {
        private readonly Panel _content = new() { Dock = DockStyle.Fill, BackColor = Theme.Navy };
        private readonly Dictionary<string, Button> _navButtons = new();
        private bool _isLoggingOut;

        public MasterAdminForm()
        {
            Text = "Polarity ERP - Master Admin Portal";
            WindowState = FormWindowState.Maximized;
            MinimumSize = new Size(1240, 720);
            BackColor = Theme.Navy;
            ForeColor = Theme.Text;
            Font = Theme.Body;

            BuildLayout();
            Navigate("dashboard");
            FormClosed += (_, _) => { if (!_isLoggingOut) Application.Exit(); };
        }

        private void BuildLayout()
        {
            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = Theme.Navy,
                Margin = Padding.Empty
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 270));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            // Sidebar
            var sidebar = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Sidebar };
            var brand = new Panel { Dock = DockStyle.Top, Height = 84, BackColor = Theme.Sidebar, Padding = new Padding(18, 14, 12, 8) };
            var logo = UiKit.Label("⬡ POLARITY", 18, Theme.Gold, true);
            logo.Location = new Point(16, 14);
            var sub = UiKit.Label("MASTER ADMIN PORTAL", 8.5f, Theme.Muted, true);
            sub.Location = new Point(42, 52);
            brand.Controls.Add(logo);
            brand.Controls.Add(sub);

            var navStack = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                Padding = new Padding(10, 12, 10, 10),
                BackColor = Theme.Sidebar
            };

            AddNav(navStack, "dashboard", "▦ Dashboard");
            AddNav(navStack, "companies", "◈ Companies");
            AddNav(navStack, "subscriptions", "₱ Subscriptions");
            AddNav(navStack, "modules", "❖ Tenant Modules");
            AddNav(navStack, "users", "⚙ Platform Users");
            AddNav(navStack, "audit", "⏱ Master Audit Trail");
            AddNav(navStack, "terms", "§ Terms & Conditions");

            var profile = new Panel { Dock = DockStyle.Bottom, Height = 72, BackColor = Color.FromArgb(9, 21, 39) };
            profile.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Theme.Border });
            var lblUser = UiKit.Label(Session.IsSignedIn ? Session.Current.FullName : "Super Admin", 10, Theme.Text, true);
            lblUser.Location = new Point(16, 14);
            var lblRole = UiKit.Label("Super Admin", 8.5f, Theme.Gold);
            lblRole.Location = new Point(16, 38);
            profile.Controls.Add(lblUser);
            profile.Controls.Add(lblRole);

            sidebar.Controls.Add(navStack);
            sidebar.Controls.Add(profile);
            sidebar.Controls.Add(brand);

            // Right section
            var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Navy };
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var topbar = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Sidebar };
            var lblCtx = UiKit.Label($"Master Control Center • {DateTime.Now:dddd, MMM dd, yyyy}", 9.5f, Theme.Muted);
            lblCtx.Location = new Point(28, 22);

            var btnCloudBackup = UiKit.Button("Cloud Backup", ButtonKind.Secondary, 126, OnCloudBackupMasterAsync);
            btnCloudBackup.Height = 34;
            btnCloudBackup.ForeColor = Theme.Gold;
            btnCloudBackup.FlatAppearance.BorderColor = Theme.Gold;

            var btnLogout = UiKit.Button("Logout", ButtonKind.Secondary, 100, (_, _) =>
            {
                if (Dialogs.Confirm(this, "Log out of Master Admin Portal?", "Logout"))
                {
                    _isLoggingOut = true;
                    Close();
                    Application.Restart();
                }
            });
            btnLogout.Height = 34;

            topbar.Controls.Add(lblCtx);
            topbar.Controls.Add(btnCloudBackup);
            topbar.Controls.Add(btnLogout);
            topbar.Resize += (_, _) =>
            {
                btnLogout.Location = new Point(topbar.Width - btnLogout.Width - 28, 15);
                btnCloudBackup.Location = new Point(btnLogout.Left - btnCloudBackup.Width - 10, 15);
            };

            right.Controls.Add(topbar, 0, 0);
            right.Controls.Add(_content, 0, 1);

            root.Controls.Add(sidebar, 0, 0);
            root.Controls.Add(right, 1, 0);
            Controls.Add(root);
        }

        private async void OnCloudBackupMasterAsync(object? sender, EventArgs e)
        {
            if (sender is Control btn) btn.Enabled = false;
            try
            {
                var api = new MasterAdminApiService();
                var st = await api.GetMasterCloudBackupStatusAsync(checkConnection: true);
                if (!st.IsLocalPrimary)
                {
                    Dialogs.Info(this, $"Master DB is currently running on remote host {st.PrimaryServer} ({st.PrimaryDatabase}).");
                    return;
                }
                if (!st.HasCloudTarget || st.CloudReachable == false)
                {
                    Dialogs.Warn(this, "Cloud Master backup server is unreachable right now. Local data is unaffected.");
                    return;
                }
                string autoLine = st.AutoSyncEnabled
                    ? $"\nAuto-Backup: Active (Every {st.AutoSyncIntervalMinutes} min)" + (!string.IsNullOrWhiteSpace(st.AutoSyncStatusMessage) ? $" — {st.AutoSyncStatusMessage}" : "")
                    : "\nAuto-Backup: Disabled";
                if (!Dialogs.Confirm(
                        this,
                        $"Back up local Master DB ({st.PrimaryDatabase}) to cloud ({st.CloudDatabase} on {st.CloudServer})?\nCloud tenant connection mappings will be preserved.{autoLine}",
                        "Sync Master DB to Cloud"))
                {
                    return;
                }
                var res = await api.SyncMasterToCloudAsync();
                Dialogs.Info(this, res.Message);
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Unable to sync Master DB to cloud backup.", ex);
            }
            finally
            {
                if (sender is Control btn2) btn2.Enabled = true;
            }
        }

        private void AddNav(FlowLayoutPanel stack, string key, string label)
        {
            var btn = new Button
            {
                Text = " " + label,
                Width = 246,
                Height = 42,
                FlatStyle = FlatStyle.Flat,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = Theme.Body,
                ForeColor = Theme.Muted,
                BackColor = Theme.Sidebar,
                Margin = new Padding(0, 2, 0, 2),
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.FlatAppearance.MouseOverBackColor = Theme.Hover;
            btn.Click += (_, _) => Navigate(key);
            _navButtons[key] = btn;
            stack.Controls.Add(btn);
        }

        private void Navigate(string key)
        {
            foreach (var (k, btn) in _navButtons)
            {
                bool active = k == key;
                btn.ForeColor = active ? Theme.Gold : Theme.Muted;
                btn.BackColor = active ? Theme.Hover : Theme.Sidebar;
                btn.Font = active ? Theme.BodyBold : Theme.Body;
            }

            PageBase page = key switch
            {
                "dashboard" => new MasterDashboardPage(),
                "companies" => new TenantsAdminPage(),
                "subscriptions" => new SubscriptionsAdminPage(),
                "modules" => new ModuleManagementPage(),
                "users" => new PlatformUsersAdminPage(),
                "audit" => new MasterAuditAdminPage(),
                "terms" => new TermsAdminPage(),
                _ => new MasterDashboardPage()
            };

            var old = _content.Controls.Cast<Control>().ToList();
            _content.Controls.Clear();
            foreach (var c in old) c.Dispose();
            _content.Controls.Add(page);
            _ = page.LoadAsync();
        }
    }

    public class MasterDashboardPage : PageBase
    {
        private readonly MasterAdminApiService _api = new();
        private Label _lblMrr = null!, _lblArr = null!, _lblActiveSubs = null!, _lblSeats = null!;
        private readonly Panel _chartPanel = new();
        private readonly DataGridView _grid = UiKit.Grid();
        private List<(string Plan, decimal Revenue, int Count)> _planBreakdown = new();

        public MasterDashboardPage()
            : base("Master Business Intelligence & Subscriptions", "Real-time MRR/ARR analytics, seat utilization, tenant subscription health, and DB diagnostics.")
        {
            AddActions(UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync()));

            SetCards(
                UiKit.SummaryCard("Monthly Recurring Revenue", out _lblMrr, out _, Theme.Gold),
                UiKit.SummaryCard("Annualized Run Rate", out _lblArr, out _, Theme.Success),
                UiKit.SummaryCard("Active / Trial Tenants", out _lblActiveSubs, out _, Theme.Info),
                UiKit.SummaryCard("Seat Utilization", out _lblSeats, out _, Theme.Muted)
            );

            var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Theme.Navy };
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44));
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56));
            split.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var chartSec = UiKit.Section("Subscription Revenue by Plan", "Billable MRR across Micro, Small, and Medium Enterprise", out var chartBody);
            chartSec.Margin = new Padding(0, 0, 12, 0);
            _chartPanel.Dock = DockStyle.Fill;
            _chartPanel.BackColor = Theme.Card;
            _chartPanel.Paint += DrawPlanChart;
            _chartPanel.Resize += (_, _) => _chartPanel.Invalidate();
            chartBody.Controls.Add(_chartPanel);

            var listSec = UiKit.Section("Tenant Health & Subscriptions", "Seat capacity, module adoption, and live tenant DB check", out var listBody);
            listSec.Margin = Padding.Empty;
            _grid.Columns.Add("Company", "Company");
            _grid.Columns.Add("Plan", "Plan");
            _grid.Columns.Add("Cycle", "Cycle");
            _grid.Columns.Add("Seats", "Seats");
            _grid.Columns.Add("Mods", "Modules");
            _grid.Columns.Add("Price", "Monthly Fee");
            _grid.Columns.Add("Status", "Status");
            UiKit.ColorStatusColumn(_grid, "Status");
            _grid.Columns.Add(UiKit.GridButton("Health", "Test DB", 85));
            _grid.CellContentClick += OnGridClick;
            listBody.Controls.Add(_grid);

            split.Controls.Add(chartSec, 0, 0);
            split.Controls.Add(listSec, 1, 0);
            SetContent(split);
        }

        public override async Task LoadAsync()
        {
            ShowLoading("Loading Master Business Intelligence metrics…");
            try
            {
                var bi = await _api.GetMasterBiAsync();

                _lblMrr.Text = Theme.Money(bi.MonthlyRecurringRevenue);
                _lblArr.Text = Theme.Money(bi.AnnualRunRate);
                _lblActiveSubs.Text = $"{bi.ActiveTenants + bi.TrialTenants} / {bi.TotalTenants} ({bi.SuspendedOrCancelledTenants} Susp)";
                _lblSeats.Text = $"{bi.TotalUsers}/{bi.TotalSeatCapacity} ({bi.SeatUtilizationPercent:0.#}%)";

                _planBreakdown = SubscriptionPlans.All.Select(p =>
                {
                    var match = bi.PlanBreakdown.FirstOrDefault(x => x.PlanName == p);
                    return (p, match?.Mrr ?? 0m, match?.TenantCount ?? 0);
                }).ToList();

                _grid.Rows.Clear();
                foreach (var t in bi.TenantMetrics)
                {
                    int idx = _grid.Rows.Add(
                        t.CompanyName,
                        t.PlanName.Replace(" Enterprise", ""),
                        t.BillingCycle,
                        $"{t.UserCount}/{t.MaxUsers}",
                        t.EnabledModuleCount,
                        Theme.Money(t.MonthlyPrice),
                        t.Status,
                        "Test DB");
                    _grid.Rows[idx].Tag = t;
                }

                _chartPanel.Invalidate();
                HideState();
            }
            catch (Exception ex) { ShowError("Unable to load Master BI: " + ex.Message, LoadAsync); }
        }

        private async void OnGridClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Columns[e.ColumnIndex].Name != "Health") return;
            if (_grid.Rows[e.RowIndex].Tag is not MasterTenantHealthDto t) return;
            try
            {
                var health = await _api.TestTenantDbAsync(t.CompanyId);
                Dialogs.Info(this,
                    $"Company: {t.CompanyName} (#{t.CompanyId})\n" +
                    $"Database Status: {(health.Healthy ? "Healthy & Reachable" : "Unavailable")}\n" +
                    $"Products: {health.ProductCount:#,##0}\n" +
                    $"Branches: {health.BranchCount:#,##0}\n" +
                    $"Sales Records: {health.SalesCount:#,##0}",
                    "Tenant Database Health Check");
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, $"Tenant DB health check failed for {t.CompanyName}.", ex);
            }
        }

        private void DrawPlanChart(object? sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int w = _chartPanel.ClientSize.Width, h = _chartPanel.ClientSize.Height;
            if (w < 120 || h < 100 || _planBreakdown.Count == 0) return;

            int left = 64, right = 20, top = 24, bottom = 44;
            int plotW = w - left - right, plotH = h - top - bottom;
            decimal max = _planBreakdown.Max(x => x.Revenue);
            if (max <= 0) max = 5000m;

            using var gridPen = new Pen(Theme.Border, 1);
            using var lblBrush = new SolidBrush(Theme.Muted);
            using var valBrush = new SolidBrush(Theme.Text);
            using var barBrush = new SolidBrush(Theme.Gold);
            using var lblFont = Theme.Font(8.5f);

            for (int i = 0; i <= 4; i++)
            {
                int y = top + i * plotH / 4;
                g.DrawLine(gridPen, left, y, w - right, y);
                decimal v = max * (4 - i) / 4m;
                g.DrawString(v >= 1000 ? $"₱{v / 1000m:0.#}k" : $"₱{v:0}", lblFont, lblBrush, 4, y - 7);
            }

            float slot = (float)plotW / _planBreakdown.Count;
            float bw = Math.Max(24, Math.Min(64, slot * 0.45f));

            for (int i = 0; i < _planBreakdown.Count; i++)
            {
                var (plan, rev, count) = _planBreakdown[i];
                float bh = (float)(rev / max) * plotH;
                float cx = left + i * slot + slot / 2f;
                float x = cx - bw / 2f;
                float y = top + plotH - bh;

                if (bh > 0) g.FillRectangle(barBrush, x, y, bw, bh);

                string topTxt = $"{Theme.Money(rev)} ({count})";
                var tsz = g.MeasureString(topTxt, lblFont);
                g.DrawString(topTxt, lblFont, valBrush, cx - tsz.Width / 2f, Math.Max(4, y - 18));

                string shortName = plan.Replace(" Enterprise", "");
                var lsz = g.MeasureString(shortName, lblFont);
                g.DrawString(shortName, lblFont, lblBrush, cx - lsz.Width / 2f, top + plotH + 10);
            }
        }
    }

    public class TenantsAdminPage : PageBase
    {
        private readonly MasterAdminApiService _api = new();
        private Label _lblTotal = null!, _lblActive = null!, _lblMrr = null!, _lblUsers = null!;
        private readonly DataGridView _grid = UiKit.Grid();
        private readonly GridPager _pager;

        public TenantsAdminPage()
            : base("Companies", "Create and manage tenant companies, database bindings, and plans.")
        {
            AddActions(
                UiKit.Button("+ Create Company", ButtonKind.Primary, 160, OnCreateTenant),
                UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync())
            );

            SetCards(
                UiKit.SummaryCard("Total Companies", out _lblTotal, out _, Theme.Info),
                UiKit.SummaryCard("Active Companies", out _lblActive, out _, Theme.Success),
                UiKit.SummaryCard("Monthly Recurring Revenue", out _lblMrr, out _, Theme.Gold),
                UiKit.SummaryCard("Total Users", out _lblUsers, out _, Theme.Muted)
            );

            _grid.Columns.Add("Id", "ID");
            _grid.Columns.Add("Code", "Code");
            _grid.Columns.Add("Name", "Company Name");
            _grid.Columns.Add("Tier", "Plan");
            _grid.Columns.Add("Db", "Database");
            _grid.Columns.Add("Users", "Users");
            _grid.Columns.Add("Price", "Monthly Fee");
            _grid.Columns.Add("SubStatus", "Subscription");
            _grid.Columns.Add("Status", "Company Status");
            UiKit.ColorStatusColumn(_grid, "Status");
            UiKit.ColorStatusColumn(_grid, "SubStatus");
            _grid.Columns.Add(UiKit.GridButton("Edit", "Edit", 75));
            _grid.CellContentClick += OnGridClick;

            SetContent(_grid);
            _pager = new GridPager(_grid);
            SetFooter(_pager);
        }

        public override async Task LoadAsync()
        {
            ShowLoading("Loading companies…");
            try
            {
                var list = await _api.GetTenantsAsync();
                _lblTotal.Text = list.Count.ToString("#,##0");
                _lblActive.Text = list.Count(t => t.IsActive).ToString("#,##0");
                _lblMrr.Text = Theme.Money(list.Where(t => t.IsActive).Sum(t => t.MonthlyPrice));
                _lblUsers.Text = list.Sum(t => t.UserCount).ToString("#,##0");

                _pager.SetRows(list.Select(t => new object[]
                {
                    t.CompanyId, t.CompanyCode, t.CompanyName, t.EnterpriseTier,
                    t.DatabaseName, t.UserCount, Theme.Money(t.MonthlyPrice),
                    t.SubscriptionStatus, t.IsActive ? "Active" : "Inactive", "Edit"
                }).ToList(), list.Select(t => (object?)t).ToList());
                HideState();
            }
            catch (Exception ex) { ShowError("Unable to load companies: " + ex.Message, LoadAsync); }
        }

        private async void OnCreateTenant(object? sender, EventArgs e)
        {
            using var dlg = new CreateTenantDialog();
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }

        private async void OnGridClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Columns[e.ColumnIndex].Name != "Edit") return;
            if (_grid.Rows[e.RowIndex].Tag is not TenantOverviewDto t) return;
            using var dlg = new EditTenantDialog(t);
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }

        private sealed class CreateTenantDialog : DialogBase
        {
            private readonly MasterAdminApiService _api = new();
            private readonly TextBox _code = UiKit.TextBox("e.g. TENANTD", 190);
            private readonly TextBox _name = UiKit.TextBox("Company Name *", 260);
            private readonly ComboBox _tier = UiKit.Combo(220);
            private readonly NumericUpDown _price = UiKit.Number(0, 1000000m, 2, 140);
            private readonly NumericUpDown _maxUsers = UiKit.Number(1, 5000, 0, 100);
            private readonly TextBox _server = UiKit.TextBox("SQL Server host", 230);
            private readonly TextBox _db = UiKit.TextBox("Database name", 230);
            private readonly TextBox _credKey = UiKit.TextBox("CredentialKey in appsettings", 230);
            private readonly TextBox _adminName = UiKit.TextBox("Initial Admin Name", 230);
            private readonly TextBox _adminEmail = UiKit.TextBox("admin@company.com", 230);
            private readonly TextBox _adminPw = UiKit.TextBox("Initial Password (Aa1!)", 230);
            private readonly Button _save;

            public CreateTenantDialog() : base("Create New Company", 540, 560)
            {
                _tier.Items.AddRange(SubscriptionPlans.All);
                _price.Enabled = false;
                _tier.SelectedIndexChanged += (_, _) =>
                {
                    string p = _tier.SelectedItem?.ToString() ?? SubscriptionPlans.MicroEnterprise;
                    _price.Value = SubscriptionPlans.GetMonthlyPrice(p);
                    _maxUsers.Value = SubscriptionPlans.GetDefaultMaxUsers(p);
                };
                _tier.SelectedIndex = 0;
                _adminPw.UseSystemPasswordChar = true;

                var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };

                var r1 = new FlowLayoutPanel { Width = 490, Height = 66, Margin = Padding.Empty, WrapContents = false };
                r1.Controls.Add(UiKit.Field("Company Code *", _code, 190));
                r1.Controls.Add(UiKit.Field("Company Name *", _name, 260));

                var r2 = new FlowLayoutPanel { Width = 490, Height = 66, Margin = Padding.Empty, WrapContents = false };
                r2.Controls.Add(UiKit.Field("Subscription Plan *", _tier, 220));
                r2.Controls.Add(UiKit.Field("Fixed Price (₱)", _price, 140));
                r2.Controls.Add(UiKit.Field("Max Users", _maxUsers, 100));

                var r3 = new FlowLayoutPanel { Width = 490, Height = 66, Margin = Padding.Empty, WrapContents = false };
                r3.Controls.Add(UiKit.Field("SQL Server Name", _server, 230));
                r3.Controls.Add(UiKit.Field("Database Name", _db, 230));

                var r4 = new FlowLayoutPanel { Width = 490, Height = 66, Margin = Padding.Empty, WrapContents = false };
                r4.Controls.Add(UiKit.Field("Credential Key", _credKey, 230));
                r4.Controls.Add(UiKit.Field("Admin Full Name", _adminName, 230));

                var r5 = new FlowLayoutPanel { Width = 490, Height = 66, Margin = Padding.Empty, WrapContents = false };
                r5.Controls.Add(UiKit.Field("Admin Email", _adminEmail, 230));
                r5.Controls.Add(UiKit.Field("Admin Password", _adminPw, 230));

                stack.Controls.AddRange(new Control[] { r1, r2, r3, r4, r5 });
                Body.Controls.Add(stack);

                _save = AddFooterButton("Create Company", ButtonKind.Primary, OnSave, 150);
                AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);
            }

            private async void OnSave(object? sender, EventArgs e)
            {
                if (string.IsNullOrWhiteSpace(_code.Text) || string.IsNullOrWhiteSpace(_name.Text))
                {
                    Dialogs.Warn(this, "Company code and name are required.");
                    return;
                }
                _save.Enabled = false;
                try
                {
                    string tier = _tier.SelectedItem?.ToString() ?? SubscriptionPlans.MicroEnterprise;
                    await _api.CreateTenantAsync(new
                    {
                        CompanyCode = _code.Text.Trim(),
                        CompanyName = _name.Text.Trim(),
                        EnterpriseTier = tier,
                        ServerName = _server.Text.Trim(),
                        DatabaseName = _db.Text.Trim(),
                        CredentialKey = _credKey.Text.Trim(),
                        PlanName = tier,
                        BillingCycle = "Monthly",
                        MonthlyPrice = SubscriptionPlans.GetMonthlyPrice(tier),
                        MaxUsers = (int)_maxUsers.Value,
                        AdminFullName = _adminName.Text.Trim(),
                        AdminEmail = _adminEmail.Text.Trim(),
                        AdminPassword = _adminPw.Text
                    });
                    Dialogs.Info(this, "Company created successfully!");
                    DialogResult = DialogResult.OK;
                }
                catch (Exception ex) { Dialogs.Error(this, "Unable to create company.", ex); }
                finally { _save.Enabled = true; }
            }
        }

        private sealed class EditTenantDialog : DialogBase
        {
            private readonly MasterAdminApiService _api = new();
            private readonly TenantOverviewDto _t;
            private readonly TextBox _name = UiKit.TextBox("", 400);
            private readonly ComboBox _tier = UiKit.Combo(400);
            private readonly CheckBox _active = new() { Text = "Company Active", ForeColor = Theme.Text, AutoSize = true };
            private readonly Button _save;

            public EditTenantDialog(TenantOverviewDto t) : base($"Edit Company - {t.CompanyCode}", 470, 340)
            {
                _t = t;
                _name.Text = t.CompanyName;
                _tier.Items.AddRange(SubscriptionPlans.All);
                _tier.SelectedItem = t.EnterpriseTier;
                if (_tier.SelectedIndex < 0) _tier.SelectedIndex = 0;
                _active.Checked = t.IsActive;

                var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
                stack.Controls.Add(UiKit.Field("Company Name *", _name, 400));
                stack.Controls.Add(UiKit.Field("Plan", _tier, 400));
                stack.Controls.Add(_active);
                Body.Controls.Add(stack);

                _save = AddFooterButton("Save Changes", ButtonKind.Primary, OnSave, 140);
                AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);
            }

            private async void OnSave(object? sender, EventArgs e)
            {
                _save.Enabled = false;
                try
                {
                    await _api.UpdateTenantAsync(_t.CompanyId, _name.Text.Trim(),
                        _tier.SelectedItem?.ToString() ?? SubscriptionPlans.MicroEnterprise, _active.Checked);
                    DialogResult = DialogResult.OK;
                }
                catch (Exception ex) { Dialogs.Error(this, "Unable to update company.", ex); }
                finally { _save.Enabled = true; }
            }
        }
    }

    public class SubscriptionsAdminPage : PageBase
    {
        private readonly MasterAdminApiService _api = new();
        private readonly DataGridView _grid = UiKit.Grid();
        private readonly GridPager _pager;

        public SubscriptionsAdminPage()
            : base("Subscriptions", "Manage company subscription plans, fixed pricing, billing cycles, and renewal dates.")
        {
            AddActions(UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync()));

            _grid.Columns.Add("Code", "Code");
            _grid.Columns.Add("Company", "Company");
            _grid.Columns.Add("Plan", "Plan");
            _grid.Columns.Add("Cycle", "Billing Cycle");
            _grid.Columns.Add("Price", "Monthly Price");
            _grid.Columns.Add("MaxUsers", "Max Users");
            _grid.Columns.Add("Renewal", "Renewal Date");
            _grid.Columns.Add("Status", "Status");
            UiKit.ColorStatusColumn(_grid, "Status");
            _grid.Columns.Add(UiKit.GridButton("Manage", "Manage", 90));
            _grid.CellContentClick += OnGridClick;

            SetContent(_grid);
            _pager = new GridPager(_grid);
            SetFooter(_pager);
        }

        public override async Task LoadAsync()
        {
            ShowLoading("Loading subscriptions…");
            try
            {
                var list = await _api.GetSubscriptionsAsync();
                _pager.SetRows(list.Select(s => new object[]
                {
                    s.CompanyCode, s.CompanyName, s.PlanName, s.BillingCycle,
                    Theme.Money(s.MonthlyPrice), s.MaxUsers,
                    s.RenewalDate.ToLocalTime().ToString("yyyy-MM-dd"), s.Status, "Manage"
                }).ToList(), list.Select(s => (object?)s).ToList());
                HideState();
            }
            catch (Exception ex) { ShowError("Unable to load subscriptions: " + ex.Message, LoadAsync); }
        }

        private async void OnGridClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Columns[e.ColumnIndex].Name != "Manage") return;
            if (_grid.Rows[e.RowIndex].Tag is not TenantSubscriptionDto sub) return;
            using var dlg = new ManageSubDialog(sub);
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }

        private sealed class ManageSubDialog : DialogBase
        {
            private readonly MasterAdminApiService _api = new();
            private readonly TenantSubscriptionDto _sub;
            private readonly ComboBox _plan = UiKit.Combo(190);
            private readonly ComboBox _cycle = UiKit.Combo(190);
            private readonly NumericUpDown _price = UiKit.Number(0, 1000000m, 2, 190);
            private readonly ComboBox _status = UiKit.Combo(190);
            private readonly DateTimePicker _renewal = UiKit.DatePicker(190);
            private readonly NumericUpDown _maxUsers = UiKit.Number(1, 5000, 0, 190);
            private readonly TextBox _notes = UiKit.TextBox("Optional billing notes", 400);
            private readonly Button _save;

            public ManageSubDialog(TenantSubscriptionDto sub) : base($"Manage Subscription - {sub.CompanyName}", 470, 460)
            {
                _sub = sub;
                _plan.Items.AddRange(SubscriptionPlans.All);
                _price.Enabled = true;
                _plan.SelectedIndexChanged += (_, _) =>
                {
                    string p = _plan.SelectedItem?.ToString() ?? SubscriptionPlans.MicroEnterprise;
                    _price.Value = SubscriptionPlans.GetMonthlyPrice(p);
                    _maxUsers.Value = SubscriptionPlans.GetDefaultMaxUsers(p);
                };
                _plan.SelectedItem = sub.PlanName;
                if (_plan.SelectedIndex < 0) _plan.SelectedIndex = 0;
                if (sub.MonthlyPrice > 0) _price.Value = sub.MonthlyPrice;
                if (sub.MaxUsers > 0) _maxUsers.Value = sub.MaxUsers;

                _cycle.Items.AddRange(new object[] { "Monthly", "Annual" });
                _cycle.SelectedItem = sub.BillingCycle; if (_cycle.SelectedIndex < 0) _cycle.SelectedIndex = 0;

                _status.Items.AddRange(new object[] { "Active", "Trial", "Past Due", "Suspended", "Cancelled" });
                _status.SelectedItem = sub.Status; if (_status.SelectedIndex < 0) _status.SelectedIndex = 0;

                _renewal.Value = sub.RenewalDate.ToLocalTime();
                _notes.Text = sub.Notes ?? "";

                var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
                var r1 = new FlowLayoutPanel { Width = 420, Height = 66, Margin = Padding.Empty, WrapContents = false };
                r1.Controls.Add(UiKit.Field("Plan", _plan, 190));
                r1.Controls.Add(UiKit.Field("Billing Cycle", _cycle, 190));

                var r2 = new FlowLayoutPanel { Width = 420, Height = 66, Margin = Padding.Empty, WrapContents = false };
                r2.Controls.Add(UiKit.Field("Fixed Price (₱)", _price, 190));
                r2.Controls.Add(UiKit.Field("Status", _status, 190));

                var r3 = new FlowLayoutPanel { Width = 420, Height = 66, Margin = Padding.Empty, WrapContents = false };
                r3.Controls.Add(UiKit.Field("Renewal Date", _renewal, 190));
                r3.Controls.Add(UiKit.Field("Max Users", _maxUsers, 190));

                stack.Controls.AddRange(new Control[] { r1, r2, r3, UiKit.Field("Notes", _notes, 400) });
                Body.Controls.Add(stack);

                _save = AddFooterButton("Save Subscription", ButtonKind.Primary, OnSave, 160);
                AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);
            }

            private async void OnSave(object? sender, EventArgs e)
            {
                _save.Enabled = false;
                try
                {
                    string plan = _plan.SelectedItem?.ToString() ?? SubscriptionPlans.MicroEnterprise;
                    await _api.UpdateSubscriptionAsync(
                        _sub.CompanyId,
                        plan,
                        _cycle.SelectedItem?.ToString() ?? "Monthly",
                        _price.Value,
                        _status.SelectedItem?.ToString() ?? "Active",
                        _renewal.Value,
                        (int)_maxUsers.Value,
                        _notes.Text.Trim());
                    DialogResult = DialogResult.OK;
                }
                catch (Exception ex) { Dialogs.Error(this, "Unable to update subscription.", ex); }
                finally { _save.Enabled = true; }
            }
        }
    }

    public class PlatformUsersAdminPage : PageBase
    {
        private readonly OperationsApiService _api = new();
        private readonly DataGridView _grid = UiKit.Grid();
        private readonly GridPager _pager;

        public PlatformUsersAdminPage()
            : base("Platform Users", "Manage company Administrators and platform Super Admins across organizations (Managers and Staff are managed inside each tenant).")
        {
            AddActions(
                UiKit.Button("+ Create User", ButtonKind.Primary, 140, OnCreateUser),
                UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync())
            );

            _grid.Columns.Add("Name", "Full Name");
            _grid.Columns.Add("Email", "Email");
            _grid.Columns.Add("Role", "Role");
            _grid.Columns.Add("Company", "Company ID");
            _grid.Columns.Add("Status", "Status");
            UiKit.ColorStatusColumn(_grid, "Status");
            _grid.Columns.Add(UiKit.GridButton("Edit", "Edit", 75));
            _grid.Columns.Add(UiKit.GridButton("ResetPw", "Reset PW", 95));
            _grid.CellContentClick += OnGridClick;

            SetContent(_grid);
            _pager = new GridPager(_grid);
            SetFooter(_pager);
        }

        public override async Task LoadAsync()
        {
            ShowLoading("Loading platform users…");
            try
            {
                var users = await _api.GetUsersAsync();
                _pager.SetRows(users.Select(u => new object[]
                {
                    u.FullName, u.Email, string.Join(", ", u.Roles),
                    u.CompanyId?.ToString() ?? "Master (Global)",
                    u.IsActive ? "Active" : "Inactive", "Edit", "Reset PW"
                }).ToList(), users.Select(u => (object?)u).ToList());
                HideState();
            }
            catch (Exception ex) { ShowError("Unable to load platform users: " + ex.Message, LoadAsync); }
        }

        private async void OnCreateUser(object? sender, EventArgs e)
        {
            using var dlg = new PlatformUserDialog();
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }

        private async void OnGridClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].Tag is not UserAccountDto u) return;
            var col = _grid.Columns[e.ColumnIndex].Name;
            if (col == "Edit")
            {
                using var dlg = new PlatformUserDialog(u);
                if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
            }
            else if (col == "ResetPw")
            {
                var pw = Dialogs.Prompt(this, $"Reset Password - {u.FullName}", "New temporary password (8+ chars, Aa1!):");
                if (pw == null) return;
                try
                {
                    await _api.ResetPasswordAsync(u.Id, pw);
                    Dialogs.Info(this, $"Temporary password set for {u.Email}.\nThe user will be prompted to set a new password on next login.");
                    await LoadAsync();
                }
                catch (Exception ex) { Dialogs.Error(this, "Unable to reset password.", ex); }
            }
        }

        private sealed class PlatformUserDialog : DialogBase
        {
            private readonly OperationsApiService _api = new();
            private readonly UserAccountDto? _editing;
            private readonly TextBox _name = UiKit.TextBox("Full name *", 400);
            private readonly TextBox _email = UiKit.TextBox("Email *", 400);
            private readonly TextBox _pw = UiKit.TextBox("Temporary password *", 400);
            private readonly ComboBox _role = UiKit.Combo(190);
            private readonly ComboBox _company = UiKit.Combo(190);
            private readonly CheckBox _active = new() { Text = "Account Active", Checked = true, ForeColor = Theme.Text, AutoSize = true };
            private readonly Button _save;

            private record CompOpt(int? Id, string Name) { public override string ToString() => Name; }

            public PlatformUserDialog(UserAccountDto? editing = null)
                : base(editing == null ? "Create Platform User" : $"Edit User - {editing.FullName}", 470, editing == null ? 440 : 390)
            {
                _editing = editing;
                _pw.UseSystemPasswordChar = true;
                _role.Items.AddRange(new object[] { AppRoles.Administrator, AppRoles.SuperAdmin });
                string initialRole = editing?.Roles.FirstOrDefault() ?? AppRoles.Administrator;
                _role.SelectedItem = initialRole is AppRoles.Administrator or AppRoles.SuperAdmin ? initialRole : AppRoles.Administrator;
                _role.SelectedIndexChanged += (_, _) =>
                {
                    if (_company.Items.Count == 0) return;
                    bool isSa = string.Equals(_role.SelectedItem?.ToString(), AppRoles.SuperAdmin, StringComparison.OrdinalIgnoreCase);
                    if (isSa)
                    {
                        _company.SelectedIndex = 0;
                    }
                    else if ((_company.SelectedItem as CompOpt)?.Id == null && _company.Items.Count > 1)
                    {
                        _company.SelectedIndex = 1;
                    }
                };

                var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
                stack.Controls.Add(UiKit.Field("Full Name *", _name, 400));
                if (editing == null)
                {
                    stack.Controls.Add(UiKit.Field("Email *", _email, 400));
                    stack.Controls.Add(UiKit.Field("Password * (8+ chars, Aa1!)", _pw, 400));
                }

                var row = new FlowLayoutPanel { Width = 420, Height = 66, Margin = Padding.Empty, WrapContents = false };
                row.Controls.Add(UiKit.Field("Role *", _role, 190));
                row.Controls.Add(UiKit.Field("Company *", _company, 190));
                stack.Controls.Add(row);

                if (editing != null)
                {
                    _name.Text = editing.FullName;
                    _active.Checked = editing.IsActive;
                    stack.Controls.Add(_active);
                }

                Body.Controls.Add(stack);

                _save = AddFooterButton("Save User", ButtonKind.Primary, OnSave, 130);
                AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);

                Load += async (_, _) =>
                {
                    try
                    {
                        _company.Items.Add(new CompOpt(null, "Master (Global / SuperAdmin)"));
                        var comps = await _api.GetCompaniesAsync();
                        foreach (var c in comps)
                            _company.Items.Add(new CompOpt(c.CompanyId, $"{c.CompanyName} ({c.CompanyId})"));
                        int? target = _editing == null ? comps.FirstOrDefault()?.CompanyId : _editing.CompanyId;
                        for (int i = 0; i < _company.Items.Count; i++)
                            if (((CompOpt)_company.Items[i]!).Id == target) _company.SelectedIndex = i;
                        if (_company.SelectedIndex < 0 && _company.Items.Count > 0) _company.SelectedIndex = 0;
                    }
                    catch (Exception ex)
                    {
                        Dialogs.Error(this, "Unable to load company list.", ex);
                    }
                };
            }

            private async void OnSave(object? sender, EventArgs e)
            {
                if (string.IsNullOrWhiteSpace(_name.Text)) { Dialogs.Warn(this, "Full name is required."); return; }
                _save.Enabled = false;
                try
                {
                    string role = _role.SelectedItem?.ToString() ?? AppRoles.Administrator;
                    int? compId = (_company.SelectedItem as CompOpt)?.Id;
                    if (_editing == null)
                    {
                        if (string.IsNullOrWhiteSpace(_email.Text) || string.IsNullOrWhiteSpace(_pw.Text))
                        {
                            Dialogs.Warn(this, "Email and password are required.");
                            return;
                        }
                        await _api.CreateUserAsync(_name.Text.Trim(), _email.Text.Trim(), _pw.Text, role, compId, "Main Branch");
                    }
                    else
                    {
                        await _api.UpdateUserAsync(_editing.Id, _name.Text.Trim(), role, compId, _editing.Branch ?? "Main Branch", _active.Checked);
                    }
                    DialogResult = DialogResult.OK;
                }
                catch (Exception ex) { Dialogs.Error(this, "Unable to save user.", ex); }
                finally { _save.Enabled = true; }
            }
        }
    }

    public class TermsAdminPage : PageBase
    {
        private readonly MasterAdminApiService _api = new();
        private readonly TextBox _txtTitle;
        private readonly TextBox _txtContent;
        private readonly Label _lblMeta;
        private readonly Button _btnSave;

        public TermsAdminPage()
            : base("Terms & Conditions", "Edit the platform Terms & Conditions displayed to every tenant organization.")
        {
            _btnSave = UiKit.Button("Save Terms & Conditions", ButtonKind.Primary, 195, OnSave);
            AddActions(
                _btnSave,
                UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync())
            );

            var card = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Card,
                Padding = new Padding(24)
            };

            _lblMeta = UiKit.Label("Loading...", 8.5f, Theme.Muted);
            _lblMeta.Dock = DockStyle.Top;
            _lblMeta.Height = 24;

            var lblTitle = UiKit.Label("Document Title", 9f, Theme.Muted, true);
            lblTitle.Dock = DockStyle.Top;
            lblTitle.Height = 24;

            _txtTitle = UiKit.TextBox("Terms & Conditions", 420);
            _txtTitle.Dock = DockStyle.Top;

            var spacer = new Panel { Dock = DockStyle.Top, Height = 14, BackColor = Theme.Card };

            var lblContent = UiKit.Label("Terms & Conditions Content", 9f, Theme.Muted, true);
            lblContent.Dock = DockStyle.Top;
            lblContent.Height = 24;

            _txtContent = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Theme.Input,
                ForeColor = Theme.Text,
                BorderStyle = BorderStyle.FixedSingle,
                Font = Theme.Font(10f)
            };

            card.Controls.Add(_txtContent);
            card.Controls.Add(lblContent);
            card.Controls.Add(spacer);
            card.Controls.Add(_txtTitle);
            card.Controls.Add(lblTitle);
            card.Controls.Add(_lblMeta);

            SetContent(card);
        }

        public override async Task LoadAsync()
        {
            ShowLoading("Loading Terms & Conditions…");
            try
            {
                var terms = await _api.GetTermsAsync();
                _txtTitle.Text = terms.Title;
                _txtContent.Text = terms.Content;
                _lblMeta.Text = $"Last updated: {terms.UpdatedAt.ToLocalTime():MMM dd, yyyy HH:mm} • By {terms.UpdatedBy ?? "Super Admin"}";
                HideState();
            }
            catch (Exception ex)
            {
                ShowError("Failed to load Terms & Conditions: " + ex.Message, LoadAsync);
            }
        }

        private async void OnSave(object? sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_txtContent.Text))
            {
                Dialogs.Warn(this, "Terms & Conditions content cannot be empty.");
                return;
            }
            _btnSave.Enabled = false;
            try
            {
                var updated = await _api.SaveTermsAsync(_txtTitle.Text.Trim(), _txtContent.Text.Trim());
                _lblMeta.Text = $"Last updated: {updated.UpdatedAt.ToLocalTime():MMM dd, yyyy HH:mm} • By {updated.UpdatedBy ?? "Super Admin"}";
                Dialogs.Info(this, "Terms & Conditions updated for all tenants.", "Saved");
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Unable to save Terms & Conditions.", ex);
            }
            finally
            {
                _btnSave.Enabled = true;
            }
        }
    }

    public class MasterAuditAdminPage : PageBase
    {
        private readonly MasterAdminApiService _api = new();
        private readonly DateTimePicker _dtFrom = UiKit.DatePicker(115);
        private readonly DateTimePicker _dtTo = UiKit.DatePicker(115);
        private readonly TextBox _txtSearch = UiKit.SearchBox("Search action, module, user, ref…", 260);
        private readonly DataGridView _grid = UiKit.Grid();
        private readonly GridPager _pager;

        public MasterAuditAdminPage()
            : base("Master Audit Trail", "Immutable platform audit log covering tenant provisioning, subscriptions, modules, and platform users.")
        {
            AddActions(UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync()));

            _dtFrom.Value = DateTime.Today.AddDays(-30);
            _dtTo.Value = DateTime.Today;
            AddFilters(_dtFrom, _dtTo, _txtSearch, UiKit.Button("Apply", ButtonKind.Secondary, 90, async (_, _) => await LoadAsync()));

            _grid.Columns.Add("Time", "Timestamp");
            _grid.Columns.Add("User", "Super Admin / User");
            _grid.Columns.Add("Mod", "Module");
            _grid.Columns.Add("Act", "Action");
            _grid.Columns.Add("Ent", "Entity");
            _grid.Columns.Add("Ref", "Reference");
            _grid.Columns.Add("Old", "Old Values");
            _grid.Columns.Add("New", "New Values");
            _grid.Columns.Add("Reason", "Reason");

            SetContent(_grid);
            _pager = new GridPager(_grid);
            SetFooter(_pager);
        }

        public override async Task LoadAsync()
        {
            ShowLoading("Loading Master audit logs…");
            try
            {
                var logs = await _api.GetMasterAuditLogsAsync(_dtFrom.Value.Date, _dtTo.Value.Date.AddDays(1), _txtSearch.Text.Trim(), 500);
                _pager.SetRows(logs.Select(l => new object[]
                {
                    l.Timestamp.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"),
                    l.UserName ?? "—",
                    l.Module,
                    l.Action,
                    $"{l.EntityType} #{l.EntityId}",
                    l.TransactionReference ?? "—",
                    l.OldValues ?? "—",
                    l.NewValues ?? "—",
                    l.Reason ?? "—"
                }).ToList());
                if (logs.Count == 0) ShowEmpty("No master audit entries recorded in this range.");
                else HideState();
            }
            catch (Exception ex) { ShowError("Unable to load master audit logs: " + ex.Message, LoadAsync); }
        }
    }
}
