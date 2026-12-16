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
            AddNav(navStack, "subscriptions", "₱ Subscriptions & Modules");
            AddNav(navStack, "users", "⚙ Platform Users");
            AddNav(navStack, "reports", "◩ Reports");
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

            var btnCloudBackup = UiKit.Button("Cloud Backup", ButtonKind.Secondary, 150, OnCloudBackupMasterAsync);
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
            void PositionTopbar()
            {
                btnLogout.Location = new Point(topbar.Width - btnLogout.Width - 28, 15);
                btnCloudBackup.Location = new Point(btnLogout.Left - btnCloudBackup.Width - 10, 15);
            }
            topbar.Resize += (_, _) => PositionTopbar();
            btnLogout.SizeChanged += (_, _) => PositionTopbar();
            btnCloudBackup.SizeChanged += (_, _) => PositionTopbar();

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
                UseMnemonic = false,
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
                "users" => new PlatformUsersAdminPage(),
                "reports" => new MasterReportsAdminPage(),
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
                    string displayStatus = t.IsActive ? t.Status : "Inactive";
                    int idx = _grid.Rows.Add(
                        t.CompanyName,
                        t.PlanName.Replace(" Enterprise", ""),
                        t.BillingCycle,
                        $"{t.UserCount}/{t.MaxUsers}",
                        t.EnabledModuleCount,
                        Theme.Money(t.MonthlyPrice),
                        displayStatus,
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
            _grid.Columns.Add("Status", "Company Status");
            UiKit.ColorStatusColumn(_grid, "Status");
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
                _lblActive.Text = list.Count(t => t.IsActive && t.SubscriptionStatus == "Active").ToString("#,##0");
                _lblMrr.Text = Theme.Money(list.Where(t => t.IsActive && t.SubscriptionStatus is "Active" or "Past Due").Sum(t => t.MonthlyPrice));
                _lblUsers.Text = list.Sum(t => t.UserCount).ToString("#,##0");

                _pager.SetRows(list.Select(t => new object[]
                {
                    t.CompanyId, t.CompanyCode, t.CompanyName, t.EnterpriseTier,
                    t.DatabaseName, t.UserCount, Theme.Money(t.MonthlyPrice),
                    t.IsActive ? "Active" : "Inactive", "Edit"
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
            private readonly TextBox _adminName = UiKit.NameBox("Initial Admin Name", 230);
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
                if (!string.IsNullOrWhiteSpace(_adminName.Text) && !UiKit.IsValidPersonName(_adminName.Text))
                {
                    Dialogs.Warn(this, "Admin full name must contain letters only (no numbers).");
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
        private readonly OperationsApiService _opsApi = new();
        private readonly DataGridView _grid = UiKit.Grid();
        private readonly GridPager _pager;

        private readonly Label _lblModTitle;
        private readonly Label _lblModSub;
        private readonly Button _btnResetMods;
        private readonly FlowLayoutPanel _modulesFlow;
        private readonly Dictionary<string, CheckBox> _moduleChecks = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Panel> _moduleTiles = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _togglingKeys = new(StringComparer.OrdinalIgnoreCase);
        private readonly ToolTip _coreTip = new();

        private TenantSubscriptionDto? _selectedSub;
        private bool _loadingModules;

        private static readonly (string Heading, string[] Keys)[] ModuleTierGroups =
        {
            (
                "Core Modules (Always Required)",
                ErpModules.CoreModules
            ),
            (
                "Small Enterprise Plan Modules",
                new[]
                {
                    ErpModules.Settings,
                    ErpModules.Procurement,
                    ErpModules.Suppliers,
                    ErpModules.Deliveries,
                    ErpModules.Finance,
                    ErpModules.Payroll,
                    ErpModules.Backup
                }
            ),
            (
                "Medium Enterprise Plan Modules",
                new[] { ErpModules.Branches }
            )
        };

        public SubscriptionsAdminPage()
            : base("Subscriptions & Module Entitlements", "Manage company plans and pricing above, and toggle per-tenant ERP modules below.")
        {
            AddActions(UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync()));

            _grid.Columns.Add("Code", "Code");
            _grid.Columns.Add("Company", "Company");
            _grid.Columns.Add("Plan", "Plan");
            _grid.Columns.Add("Cycle", "Billing Cycle");
            _grid.Columns.Add("Price", "Monthly Price");
            _grid.Columns.Add("MaxUsers", "Max Users");
            _grid.Columns.Add("Modules", "Modules");
            _grid.Columns.Add("Renewal", "Renewal Date");
            _grid.Columns.Add("Status", "Status");
            UiKit.ColorStatusColumn(_grid, "Status");
            _grid.Columns.Add(UiKit.GridButton("Manage", "Manage", 95));
            _grid.CellContentClick += OnGridClick;
            _grid.SelectionChanged += OnGridSelectionChanged;

            var modSection = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Card,
                Padding = new Padding(16, 12, 16, 12),
                Margin = new Padding(0, 12, 0, 0)
            };

            var modHeader = new Panel { Dock = DockStyle.Top, Height = 50, BackColor = Theme.Card };
            _lblModTitle = UiKit.Label("Module Entitlements — Select a company above", 12, Theme.Gold, true);
            _lblModTitle.UseMnemonic = false;
            _lblModTitle.Location = new Point(0, 0);
            _lblModTitle.AutoSize = true;

            _lblModSub = UiKit.Label($"Toggle optional ERP modules directly below ({ErpModules.CoreModules.Length} core modules required across all plans).", 9, Theme.Muted);
            _lblModSub.UseMnemonic = false;
            _lblModSub.Location = new Point(1, 26);
            _lblModSub.AutoSize = true;

            _btnResetMods = UiKit.Button("Reset to Plan Defaults", ButtonKind.Secondary, 220, OnResetModulesToDefaultsAsync);
            _btnResetMods.UseMnemonic = false;
            _btnResetMods.Height = 32;
            _btnResetMods.Enabled = false;
            _btnResetMods.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            void PositionResetMods() => _btnResetMods.Location = new Point(Math.Max(220, modHeader.Width - _btnResetMods.Width), 6);
            modHeader.Resize += (_, _) => PositionResetMods();
            _btnResetMods.SizeChanged += (_, _) => PositionResetMods();

            modHeader.Controls.Add(_lblModTitle);
            modHeader.Controls.Add(_lblModSub);
            modHeader.Controls.Add(_btnResetMods);

            _modulesFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                BackColor = Theme.Card,
                Padding = new Padding(0, 6, 0, 4)
            };

            BuildModuleTiles();
            _modulesFlow.Resize += (_, _) => SyncModuleGroupWidths();

            modSection.Controls.Add(_modulesFlow);
            modSection.Controls.Add(modHeader);

            var split = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = Theme.Navy,
                Margin = Padding.Empty
            };
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            split.RowStyles.Add(new RowStyle(SizeType.Percent, 36));
            split.RowStyles.Add(new RowStyle(SizeType.Percent, 64));

            split.Controls.Add(_grid, 0, 0);
            split.Controls.Add(modSection, 0, 1);

            SetContent(split);
            _pager = new GridPager(_grid);
            SetFooter(_pager);
        }

        private void BuildModuleTiles()
        {
            _modulesFlow.Controls.Clear();
            _moduleChecks.Clear();
            _moduleTiles.Clear();

            Color activeBlueBorder = Color.FromArgb(42, 130, 238);

            foreach (var (heading, keys) in ModuleTierGroups)
            {
                var grpHeader = UiKit.Label(heading, 9.5f, Theme.Gold, true);
                grpHeader.UseMnemonic = false;
                grpHeader.AutoSize = true;
                grpHeader.Margin = new Padding(0, _modulesFlow.Controls.Count == 0 ? 0 : 8, 0, 4);
                _modulesFlow.Controls.Add(grpHeader);

                var groupWrap = new FlowLayoutPanel
                {
                    AutoSize = true,
                    AutoSizeMode = AutoSizeMode.GrowAndShrink,
                    WrapContents = true,
                    FlowDirection = FlowDirection.LeftToRight,
                    BackColor = Theme.Card,
                    Margin = new Padding(0, 0, 0, 2),
                    Width = Math.Max(480, _modulesFlow.ClientSize.Width - 26)
                };

                foreach (var modKey in keys)
                {
                    bool isCore = ErpModules.CoreModules.Contains(modKey, StringComparer.OrdinalIgnoreCase);

                    var tile = new Panel
                    {
                        Width = 224,
                        Height = 36,
                        BackColor = Theme.CardAlt,
                        Margin = new Padding(0, 0, 10, 8),
                        Padding = new Padding(10, 5, 10, 5)
                    };

                    var cb = new CheckBox
                    {
                        Dock = DockStyle.Fill,
                        UseMnemonic = false,
                        Text = isCore ? $"{SettingsPage.FormatModuleName(modKey)} (Core)" : SettingsPage.FormatModuleName(modKey),
                        Checked = isCore,
                        Enabled = true,
                        AutoCheck = !isCore,
                        ForeColor = Color.White,
                        Font = Theme.Font(9f, FontStyle.Bold),
                        BackColor = Theme.CardAlt,
                        Cursor = isCore ? Cursors.Default : Cursors.Hand
                    };

                    tile.Paint += (_, e) =>
                    {
                        Color border = cb.Checked ? activeBlueBorder : Theme.Border;
                        using var pen = new Pen(border, 1);
                        e.Graphics.DrawRectangle(pen, 0, 0, tile.Width - 1, tile.Height - 1);
                    };

                    string keyCopy = modKey;
                    if (isCore)
                    {
                        _coreTip.SetToolTip(cb, "Core modules are always required across all subscription plans.");
                        cb.Click += (_, _) => _lblModSub.Text = $"{SettingsPage.FormatModuleName(keyCopy)} is a Core module and is always required across all plans.";
                    }
                    else
                    {
                        cb.CheckedChanged += async (_, _) => await OnModuleToggledAsync(keyCopy, cb, tile);
                    }

                    _moduleChecks[modKey] = cb;
                    _moduleTiles[modKey] = tile;
                    tile.Controls.Add(cb);
                    groupWrap.Controls.Add(tile);
                }

                _modulesFlow.Controls.Add(groupWrap);
            }
        }

        private void SyncModuleGroupWidths()
        {
            int targetW = Math.Max(480, _modulesFlow.ClientSize.Width - 26);
            foreach (Control c in _modulesFlow.Controls)
            {
                if (c is FlowLayoutPanel groupWrap)
                    groupWrap.Width = targetW;
            }
        }

        public override async Task LoadAsync()
        {
            int? prevCompanyId = _selectedSub?.CompanyId;
            ShowLoading("Loading subscriptions and module entitlements…");
            try
            {
                var list = await _api.GetSubscriptionsAsync();
                _pager.SetRows(list.Select(s => new object[]
                {
                    s.CompanyCode,
                    s.CompanyName,
                    s.PlanName,
                    s.BillingCycle,
                    Theme.Money(s.MonthlyPrice),
                    s.MaxUsers,
                    $"{s.EnabledModuleCount} / {ErpModules.AllModules.Length}",
                    s.RenewalDate.ToLocalTime().ToString("yyyy-MM-dd"),
                    s.Status,
                    "Manage"
                }).ToList(), list.Select(s => (object?)s).ToList());

                if (_grid.Rows.Count > 0)
                {
                    int targetRow = 0;
                    if (prevCompanyId.HasValue)
                    {
                        for (int i = 0; i < _grid.Rows.Count; i++)
                        {
                            if (_grid.Rows[i].Tag is TenantSubscriptionDto dto && dto.CompanyId == prevCompanyId.Value)
                            {
                                targetRow = i;
                                break;
                            }
                        }
                    }
                    _grid.ClearSelection();
                    _grid.Rows[targetRow].Selected = true;
                    _grid.CurrentCell = _grid.Rows[targetRow].Cells[0];
                    BindModulesForSelected(_grid.Rows[targetRow].Tag as TenantSubscriptionDto);
                }
                else
                {
                    BindModulesForSelected(null);
                }

                HideState();
            }
            catch (Exception ex) { ShowError("Unable to load subscriptions: " + ex.Message, LoadAsync); }
        }

        private void OnGridSelectionChanged(object? sender, EventArgs e)
        {
            var row = _grid.CurrentRow ?? (_grid.SelectedRows.Count > 0 ? _grid.SelectedRows[0] : null);
            BindModulesForSelected(row?.Tag as TenantSubscriptionDto);
        }

        private void BindModulesForSelected(TenantSubscriptionDto? sub)
        {
            _selectedSub = sub;
            _loadingModules = true;
            try
            {
                if (sub == null)
                {
                    _lblModTitle.Text = "Module Entitlements — Select a company above";
                    _lblModSub.Text = $"Toggle optional ERP modules below ({ErpModules.CoreModules.Length} core modules required across all plans).";
                    _btnResetMods.Enabled = false;
                    foreach (var kv in _moduleChecks)
                    {
                        bool isCore = ErpModules.CoreModules.Contains(kv.Key, StringComparer.OrdinalIgnoreCase);
                        kv.Value.Checked = isCore;
                        kv.Value.AutoCheck = false;
                        kv.Value.ForeColor = Color.White;
                        if (_moduleTiles.TryGetValue(kv.Key, out var t)) t.Invalidate();
                    }
                    return;
                }

                _lblModTitle.Text = $"Module Entitlements — {sub.CompanyName} ({sub.PlanName})";
                _lblModSub.Text = $"Enabled: {sub.EnabledModuleCount} / {ErpModules.AllModules.Length} modules  •  Core modules are required across all plans.";
                _btnResetMods.Enabled = true;

                var enabledSet = new HashSet<string>(sub.EnabledModules ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
                foreach (var kv in _moduleChecks)
                {
                    bool isCore = ErpModules.CoreModules.Contains(kv.Key, StringComparer.OrdinalIgnoreCase);
                    bool enabled = isCore || (enabledSet.Count > 0
                        ? enabledSet.Contains(kv.Key)
                        : SubscriptionPlans.GetDefaultModules(sub.PlanName).Contains(kv.Key, StringComparer.OrdinalIgnoreCase));
                    kv.Value.Checked = enabled;
                    kv.Value.AutoCheck = !isCore;
                    kv.Value.ForeColor = Color.White;
                    if (_moduleTiles.TryGetValue(kv.Key, out var t)) t.Invalidate();
                }
            }
            finally
            {
                _loadingModules = false;
            }
        }

        private async Task OnModuleToggledAsync(string modKey, CheckBox cb, Panel tile)
        {
            if (_loadingModules || _selectedSub == null) return;
            if (ErpModules.CoreModules.Contains(modKey, StringComparer.OrdinalIgnoreCase)) return;
            if (!_togglingKeys.Add(modKey)) return;

            var sub = _selectedSub;
            bool desired = cb.Checked;
            cb.AutoCheck = false;
            tile.Invalidate();

            try
            {
                await _opsApi.SetTenantModuleAsync(sub.CompanyId, modKey, desired);
                var next = new HashSet<string>(sub.EnabledModules ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
                if (desired) next.Add(modKey);
                else next.Remove(modKey);
                foreach (var core in ErpModules.CoreModules) next.Add(core);

                sub.EnabledModules = ErpModules.AllModules.Where(m => next.Contains(m)).ToArray();
                sub.EnabledModuleCount = sub.EnabledModules.Length;
                cb.ForeColor = Color.White;

                UpdateSelectedGridModuleCount(sub);
                _lblModSub.Text = $"Enabled: {sub.EnabledModuleCount} / {ErpModules.AllModules.Length} modules  •  Saved change for {sub.CompanyCode}.";
                tile.Invalidate();
            }
            catch (Exception ex)
            {
                _loadingModules = true;
                cb.Checked = !desired;
                _loadingModules = false;
                tile.Invalidate();
                Dialogs.Error(this, $"Unable to update module '{SettingsPage.FormatModuleName(modKey)}'.", ex);
            }
            finally
            {
                _togglingKeys.Remove(modKey);
                if (_selectedSub == sub)
                    cb.AutoCheck = true;
            }
        }

        private void UpdateSelectedGridModuleCount(TenantSubscriptionDto sub)
        {
            foreach (DataGridViewRow row in _grid.Rows)
            {
                if (row.Tag is TenantSubscriptionDto rowSub && rowSub.CompanyId == sub.CompanyId)
                {
                    row.Cells["Modules"].Value = $"{sub.EnabledModuleCount} / {ErpModules.AllModules.Length}";
                    break;
                }
            }
        }

        private async void OnResetModulesToDefaultsAsync(object? sender, EventArgs e)
        {
            if (_selectedSub == null) return;
            var sub = _selectedSub;
            if (!Dialogs.Confirm(this,
                $"Reset module entitlements for '{sub.CompanyName}' back to {sub.PlanName} defaults?",
                "Reset Module Entitlements"))
                return;

            _btnResetMods.Enabled = false;
            _loadingModules = true;
            try
            {
                var defaults = new HashSet<string>(SubscriptionPlans.GetDefaultModules(sub.PlanName), StringComparer.OrdinalIgnoreCase);
                foreach (var core in ErpModules.CoreModules) defaults.Add(core);

                var currentSet = new HashSet<string>(sub.EnabledModules ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
                foreach (var modKey in ErpModules.AllModules)
                {
                    if (ErpModules.CoreModules.Contains(modKey, StringComparer.OrdinalIgnoreCase)) continue;
                    bool shouldEnable = defaults.Contains(modKey);
                    if (currentSet.Contains(modKey) != shouldEnable)
                        await _opsApi.SetTenantModuleAsync(sub.CompanyId, modKey, shouldEnable);
                }

                sub.EnabledModules = ErpModules.AllModules.Where(m => defaults.Contains(m)).ToArray();
                sub.EnabledModuleCount = sub.EnabledModules.Length;
                _loadingModules = false;
                BindModulesForSelected(sub);
                UpdateSelectedGridModuleCount(sub);
                Dialogs.Info(this, $"Module entitlements for '{sub.CompanyName}' reset to {sub.PlanName} defaults.");
            }
            catch (Exception ex)
            {
                _loadingModules = false;
                Dialogs.Error(this, "Unable to reset module entitlements.", ex);
                BindModulesForSelected(sub);
            }
            finally
            {
                _btnResetMods.Enabled = _selectedSub != null;
            }
        }

        private async void OnGridClick(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0) return;
            if (_grid.Rows[e.RowIndex].Tag is not TenantSubscriptionDto sub) return;
            if (_grid.Columns[e.ColumnIndex].Name != "Manage")
            {
                BindModulesForSelected(sub);
                return;
            }
            using var dlg = new ManageSubDialog(sub);
            if (dlg.ShowDialog(this) == DialogResult.OK) await LoadAsync();
        }

        private sealed class ManageSubDialog : DialogBase
        {
            private readonly MasterAdminApiService _api = new();
            private readonly TenantSubscriptionDto _sub;
            private readonly ComboBox _plan = UiKit.Combo(200);
            private readonly ComboBox _cycle = UiKit.Combo(200);
            private readonly NumericUpDown _price = UiKit.Number(0, 1000000m, 2, 200);
            private readonly ComboBox _status = UiKit.Combo(200);
            private readonly DateTimePicker _renewal = UiKit.DatePicker(200);
            private readonly NumericUpDown _maxUsers = UiKit.Number(1, 5000, 0, 200);
            private readonly TextBox _notes = UiKit.TextBox("Optional billing notes", 420);
            private readonly Button _save;

            public ManageSubDialog(TenantSubscriptionDto sub) : base($"Manage Subscription - {sub.CompanyName}", 500, 440)
            {
                _sub = sub;
                _plan.Items.AddRange(SubscriptionPlans.All);
                _price.Enabled = true;

                _cycle.Items.AddRange(new object[] { "Monthly", "Annual" });
                _cycle.SelectedItem = sub.BillingCycle; if (_cycle.SelectedIndex < 0) _cycle.SelectedIndex = 0;

                _status.Items.AddRange(new object[] { "Active", "Trial", "Past Due", "Suspended", "Cancelled" });
                _status.SelectedItem = sub.Status; if (_status.SelectedIndex < 0) _status.SelectedIndex = 0;

                _renewal.Value = sub.RenewalDate.ToLocalTime();
                _notes.Text = sub.Notes ?? "";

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

                var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
                var r1 = new FlowLayoutPanel { Width = 440, Height = 66, Margin = Padding.Empty, WrapContents = false };
                r1.Controls.Add(UiKit.Field("Plan", _plan, 205));
                r1.Controls.Add(UiKit.Field("Billing Cycle", _cycle, 205));

                var r2 = new FlowLayoutPanel { Width = 440, Height = 66, Margin = Padding.Empty, WrapContents = false };
                r2.Controls.Add(UiKit.Field("Fixed Price (₱)", _price, 205));
                r2.Controls.Add(UiKit.Field("Subscription Status", _status, 205));

                var r3 = new FlowLayoutPanel { Width = 440, Height = 66, Margin = Padding.Empty, WrapContents = false };
                r3.Controls.Add(UiKit.Field("Renewal Date", _renewal, 205));
                r3.Controls.Add(UiKit.Field("Max Users", _maxUsers, 205));

                stack.Controls.AddRange(new Control[] { r1, r2, r3, UiKit.Field("Notes", _notes, 420) });
                Body.Controls.Add(stack);

                _save = AddFooterButton("Save Subscription", ButtonKind.Primary, OnSave, 165);
                AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);
            }

            private async void OnSave(object? sender, EventArgs e)
            {
                _save.Enabled = false;
                try
                {
                    string plan = _plan.SelectedItem?.ToString() ?? SubscriptionPlans.MicroEnterprise;
                    bool planChanged = !string.Equals(plan, _sub.PlanName, StringComparison.OrdinalIgnoreCase);
                    await _api.UpdateSubscriptionAsync(
                        _sub.CompanyId,
                        plan,
                        _cycle.SelectedItem?.ToString() ?? "Monthly",
                        _price.Value,
                        _status.SelectedItem?.ToString() ?? "Active",
                        _renewal.Value,
                        (int)_maxUsers.Value,
                        _notes.Text.Trim(),
                        null,
                        planChanged ? null : _sub.EnabledModules);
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
            private readonly TextBox _name = UiKit.NameBox("Full name *", 400);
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
                if (!UiKit.IsValidPersonName(_name.Text)) { Dialogs.Warn(this, "Full name is required and must contain letters only (no numbers)."); return; }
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
        private readonly DataGridView _versionsGrid = UiKit.Grid();
        private readonly TextBox _txtTitle;
        private readonly TextBox _txtContent;
        private readonly Label _lblMeta;
        private readonly Button _btnSave;
        private readonly Button _btnActivate;
        private List<TermsVersionDto> _versions = new();
        private TermsVersionDto? _selected;

        public TermsAdminPage()
            : base("Terms & Conditions", "Create versioned Terms & Conditions documents, manage historical versions, and control which version is active across all tenants.")
        {
            _btnSave = UiKit.Button("Save Edits", ButtonKind.Secondary, 120, OnSave);
            _btnActivate = UiKit.Button("Publish / Set Active", ButtonKind.Primary, 165, OnActivateSelected);
            AddActions(
                UiKit.Button("+ Add New Terms", ButtonKind.Primary, 155, OnAddNewVersion),
                _btnActivate,
                _btnSave,
                UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync())
            );

            var split = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                BackColor = Theme.Navy
            };
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            split.RowStyles.Add(new RowStyle(SizeType.Absolute, 210));
            split.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var verSec = UiKit.Section("Terms & Conditions Versions", "Select a version to inspect, edit, or publish to all tenants.", out var verBody);
            verSec.Margin = new Padding(0, 0, 0, 12);
            _versionsGrid.Columns.Add("Ver", "Version");
            _versionsGrid.Columns.Add("Title", "Title");
            _versionsGrid.Columns.Add("Status", "Status");
            _versionsGrid.Columns.Add("UpdatedAt", "Updated At");
            _versionsGrid.Columns.Add("UpdatedBy", "Updated By");
            UiKit.ColorStatusColumn(_versionsGrid, "Status");
            _versionsGrid.SelectionChanged += (_, _) => OnSelectVersionRow();
            verBody.Controls.Add(_versionsGrid);

            var card = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Card,
                Padding = new Padding(20)
            };

            _lblMeta = UiKit.Label("Loading...", 8.5f, Theme.Muted);
            _lblMeta.Dock = DockStyle.Top;
            _lblMeta.Height = 24;

            var lblTitle = UiKit.Label("Document Title", 9f, Theme.Muted, true);
            lblTitle.Dock = DockStyle.Top;
            lblTitle.Height = 22;

            _txtTitle = UiKit.TextBox("Terms & Conditions", 420);
            _txtTitle.Dock = DockStyle.Top;

            var spacer = new Panel { Dock = DockStyle.Top, Height = 10, BackColor = Theme.Card };

            var lblContent = UiKit.Label("Terms & Conditions Content", 9f, Theme.Muted, true);
            lblContent.Dock = DockStyle.Top;
            lblContent.Height = 22;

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

            split.Controls.Add(verSec, 0, 0);
            split.Controls.Add(card, 0, 1);
            SetContent(split);
        }

        public override async Task LoadAsync()
        {
            ShowLoading("Loading Terms & Conditions versions…");
            try
            {
                _versions = await _api.GetTermsVersionsAsync();
                _versionsGrid.Rows.Clear();
                foreach (var v in _versions)
                {
                    int idx = _versionsGrid.Rows.Add(
                        v.VersionLabel,
                        v.Title,
                        v.IsActive ? "Active" : "Archived / Draft",
                        v.UpdatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                        v.UpdatedBy ?? "Super Admin");
                    _versionsGrid.Rows[idx].Tag = v;
                }
                if (_versionsGrid.Rows.Count > 0)
                {
                    _versionsGrid.Rows[0].Selected = true;
                    OnSelectVersionRow();
                }
                HideState();
            }
            catch (Exception ex)
            {
                ShowError("Failed to load Terms & Conditions: " + ex.Message, LoadAsync);
            }
        }

        private void OnSelectVersionRow()
        {
            if (_versionsGrid.SelectedRows.Count == 0 || _versionsGrid.SelectedRows[0].Tag is not TermsVersionDto v) return;
            _selected = v;
            _txtTitle.Text = v.Title;
            _txtContent.Text = v.Content;
            _lblMeta.Text = $"{v.VersionLabel} ({(v.IsActive ? "Active for All Tenants" : "Archived / Draft")})  •  Last updated: {v.UpdatedAt.ToLocalTime():MMM dd, yyyy HH:mm}  •  By {v.UpdatedBy ?? "Super Admin"}";
            _btnActivate.Enabled = !v.IsActive;
        }

        private async void OnAddNewVersion(object? sender, EventArgs e)
        {
            using var dlg = new AddTermsVersionDialog(_selected?.Title, _selected?.Content);
            if (dlg.ShowDialog(this) == DialogResult.OK)
                await LoadAsync();
        }

        private async void OnActivateSelected(object? sender, EventArgs e)
        {
            if (_selected == null) return;
            if (!Dialogs.Confirm(this, $"Publish {_selected.VersionLabel} (\"{ _selected.Title }\") as the active Terms & Conditions for all tenants?", "Publish Terms Version"))
                return;
            _btnActivate.Enabled = false;
            try
            {
                await _api.ActivateTermsVersionAsync(_selected.PlatformSettingId);
                Dialogs.Info(this, $"{_selected.VersionLabel} is now active for all tenant organizations.", "Published");
                await LoadAsync();
            }
            catch (Exception ex)
            {
                Dialogs.Error(this, "Unable to publish selected version.", ex);
                _btnActivate.Enabled = true;
            }
        }

        private async void OnSave(object? sender, EventArgs e)
        {
            if (_selected == null) return;
            if (string.IsNullOrWhiteSpace(_txtContent.Text))
            {
                Dialogs.Warn(this, "Terms & Conditions content cannot be empty.");
                return;
            }
            _btnSave.Enabled = false;
            try
            {
                var updated = await _api.SaveTermsAsync(_txtTitle.Text.Trim(), _txtContent.Text.Trim(), _selected.PlatformSettingId);
                Dialogs.Info(this, $"{updated.VersionLabel} saved cleanly.", "Saved");
                await LoadAsync();
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to save Terms & Conditions.", ex); }
            finally { _btnSave.Enabled = true; }
        }

        private sealed class AddTermsVersionDialog : DialogBase
        {
            private readonly MasterAdminApiService _api = new();
            private readonly TextBox _title = UiKit.TextBox("e.g. Terms & Conditions (2027 Update)", 520);
            private readonly TextBox _content;
            private readonly CheckBox _chkActive = new()
            {
                Text = "Publish and set as Active immediately for all tenants",
                Checked = true,
                AutoSize = true,
                ForeColor = Theme.Gold,
                Font = Theme.Font(9f, FontStyle.Bold),
                Margin = new Padding(0, 6, 0, 4)
            };
            private readonly Button _save;

            public AddTermsVersionDialog(string? seedTitle, string? seedContent)
                : base("Add New Terms & Conditions Version", 600, 560)
            {
                _title.Text = string.IsNullOrWhiteSpace(seedTitle) ? "Terms & Conditions" : seedTitle;
                _content = new TextBox
                {
                    Width = 520,
                    Height = 290,
                    Multiline = true,
                    ScrollBars = ScrollBars.Vertical,
                    BackColor = Theme.Input,
                    ForeColor = Theme.Text,
                    BorderStyle = BorderStyle.FixedSingle,
                    Font = Theme.Font(9.5f),
                    Text = seedContent ?? ""
                };

                var stack = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
                stack.Controls.Add(UiKit.Field("Document Title *", _title, 520));
                stack.Controls.Add(UiKit.Label("Terms & Conditions Content *", 9f, Theme.Muted));
                stack.Controls.Add(_content);
                stack.Controls.Add(_chkActive);
                Body.Controls.Add(stack);

                _save = AddFooterButton("Create Version", ButtonKind.Primary, OnCreate, 150);
                AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);
            }

            private async void OnCreate(object? sender, EventArgs e)
            {
                if (string.IsNullOrWhiteSpace(_title.Text) || string.IsNullOrWhiteSpace(_content.Text))
                {
                    Dialogs.Warn(this, "Title and content are required.");
                    return;
                }
                _save.Enabled = false;
                try
                {
                    var created = await _api.CreateTermsVersionAsync(_title.Text.Trim(), _content.Text.Trim(), _chkActive.Checked);
                    Dialogs.Info(this, $"Created {created.VersionLabel}" + (created.IsActive ? " and published as active." : " as draft."));
                    DialogResult = DialogResult.OK;
                }
                catch (Exception ex) { Dialogs.Error(this, "Unable to create new Terms & Conditions version.", ex); }
                finally { _save.Enabled = true; }
            }
        }
    }

    public class MasterReportsAdminPage : PageBase
    {
        private readonly MasterAdminApiService _api = new();
        private readonly OperationsApiService _opsApi = new();
        private readonly ComboBox _cboType = UiKit.Combo(260);
        private readonly DateTimePicker _dtFrom = UiKit.DatePicker(115);
        private readonly DateTimePicker _dtTo = UiKit.DatePicker(115);
        private readonly TextBox _txtSearch = UiKit.SearchBox("Filter results…", 200);
        private Label _lblTotal = null!, _lblActive = null!, _lblMrr = null!, _lblArr = null!;
        private readonly Label _lblQuickSummary = UiKit.Label("Loading platform summary…", 9f, Theme.Gold, true);
        private readonly DataGridView _grid = UiKit.Grid();
        private readonly GridPager _pager;
        private MasterBiDto? _lastBi;

        private sealed record ReportOpt(string Key, string Label) { public override string ToString() => Label; }

        public MasterReportsAdminPage()
            : base("Platform Reports", "Generate and export Master Admin tenant, subscription, revenue, module, user, and audit reports.")
        {
            AddActions(
                UiKit.Button("Export PDF", ButtonKind.Primary, 115, OnExportPdf),
                UiKit.Button("Print", ButtonKind.Secondary, 85, OnPrint),
                UiKit.Button("↻ Generate", ButtonKind.Secondary, 110, async (_, _) => await LoadAsync())
            );

            SetCards(
                UiKit.SummaryCard("Total Tenants", out _lblTotal, out _, Theme.Info),
                UiKit.SummaryCard("Active Tenants", out _lblActive, out _, Theme.Success),
                UiKit.SummaryCard("Monthly Recurring Revenue", out _lblMrr, out _, Theme.Gold),
                UiKit.SummaryCard("Annual Run Rate (ARR)", out _lblArr, out _, Theme.Muted)
            );

            _cboType.Items.AddRange(new object[]
            {
                new ReportOpt("tenants_subs", "Tenants & Subscriptions Summary"),
                new ReportOpt("revenue_plans", "Revenue & Plan Breakdown (MRR / ARR)"),
                new ReportOpt("modules_matrix", "Module Entitlements Matrix"),
                new ReportOpt("platform_users", "Platform User Directory"),
                new ReportOpt("master_audit", "Master Audit & Activity Trail")
            });
            _cboType.SelectedIndex = 0;
            _cboType.SelectedIndexChanged += async (_, _) => await LoadAsync();

            _dtFrom.Value = DateTime.Today.AddDays(-30);
            _dtTo.Value = DateTime.Today;
            AddFilters(
                _cboType,
                UiKit.FilterLabel("From:", _dtFrom), _dtFrom,
                UiKit.FilterLabel("To:", _dtTo), _dtTo,
                _txtSearch,
                UiKit.Button("Apply", ButtonKind.Secondary, 90, async (_, _) => await LoadAsync()));

            var summaryStrip = new Panel
            {
                Dock = DockStyle.Top,
                Height = 36,
                BackColor = Theme.Card,
                Margin = new Padding(0, 0, 0, 8),
                Padding = new Padding(12, 8, 12, 8)
            };
            _lblQuickSummary.Location = new Point(12, 9);
            _lblQuickSummary.AutoSize = true;
            _lblQuickSummary.UseMnemonic = false;
            summaryStrip.Controls.Add(_lblQuickSummary);

            var contentHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Navy };
            contentHost.Controls.Add(_grid);
            contentHost.Controls.Add(summaryStrip);

            SetContent(contentHost);
            _pager = new GridPager(_grid);
            SetFooter(_pager);
        }

        public override async Task LoadAsync()
        {
            if (_dtFrom.Value.Date > _dtTo.Value.Date)
            {
                Dialogs.Warn(this, "'From' date cannot be later than 'To' date.");
                return;
            }
            var opt = _cboType.SelectedItem as ReportOpt ?? new ReportOpt("tenants_subs", "Tenants & Subscriptions Summary");
            ShowLoading($"Generating {opt.Label}…");
            try
            {
                var bi = await _api.GetMasterBiAsync();
                _lastBi = bi;
                _lblTotal.Text = bi.TotalTenants.ToString("#,##0");
                _lblActive.Text = bi.ActiveTenants.ToString("#,##0");
                _lblMrr.Text = Theme.Money(bi.MonthlyRecurringRevenue);
                _lblArr.Text = Theme.Money(bi.AnnualRunRate);
                _lblQuickSummary.Text =
                    $"SUMMARY:  Active: {bi.ActiveTenants}  •  Trial: {bi.TrialTenants}  •  Past Due: {bi.PastDueTenants}  •  Suspended/Cancelled: {bi.SuspendedOrCancelledTenants}  •  Seats: {bi.TotalUsers}/{bi.TotalSeatCapacity} ({bi.SeatUtilizationPercent:0.#}%)";

                string term = _txtSearch.Text.Trim();
                bool hasTerm = !string.IsNullOrEmpty(term);
                _grid.Columns.Clear();

                if (opt.Key == "tenants_subs")
                {
                    var subs = await _api.GetSubscriptionsAsync();
                    _grid.Columns.Add("Code", "Code");
                    _grid.Columns.Add("Company", "Company Name");
                    _grid.Columns.Add("Plan", "Plan");
                    _grid.Columns.Add("Cycle", "Cycle");
                    _grid.Columns.Add("Price", "Monthly Fee");
                    _grid.Columns.Add("MaxUsers", "Seat Cap");
                    _grid.Columns.Add("Mods", "Modules");
                    _grid.Columns.Add("Renewal", "Renewal");
                    _grid.Columns.Add("CompActive", "Company");
                    _grid.Columns.Add("Status", "Sub Status");
                    UiKit.ColorStatusColumn(_grid, "CompActive");
                    UiKit.ColorStatusColumn(_grid, "Status");

                    var filtered = subs.Where(s => !hasTerm ||
                        s.CompanyCode.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                        s.CompanyName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                        s.PlanName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                        s.Status.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();

                    _pager.SetRows(filtered.Select(s => new object[]
                    {
                        s.CompanyCode, s.CompanyName, s.PlanName, s.BillingCycle,
                        Theme.Money(s.MonthlyPrice), s.MaxUsers,
                        $"{s.EnabledModuleCount}/{ErpModules.AllModules.Length}",
                        s.RenewalDate.ToLocalTime().ToString("yyyy-MM-dd"),
                        s.CompanyIsActive ? "Active" : "Inactive", s.Status
                    }).ToList());
                }
                else if (opt.Key == "revenue_plans")
                {
                    _grid.Columns.Add("Plan", "Subscription Plan");
                    _grid.Columns.Add("Tenants", "Tenants");
                    _grid.Columns.Add("Mrr", "Monthly Revenue");
                    _grid.Columns.Add("Arr", "Annual Run Rate");
                    _grid.Columns.Add("Users", "Active Users");

                    var filtered = bi.PlanBreakdown.Where(p => !hasTerm || p.PlanName.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();
                    _pager.SetRows(filtered.Select(p => new object[]
                    {
                        p.PlanName, p.TenantCount, Theme.Money(p.Mrr), Theme.Money(p.Mrr * 12m), p.ActiveUsers
                    }).ToList());
                }
                else if (opt.Key == "modules_matrix")
                {
                    var mods = await _opsApi.GetAllTenantModulesAsync();
                    _grid.Columns.Add("Code", "Code");
                    _grid.Columns.Add("Company", "Company");
                    _grid.Columns.Add("Tier", "Plan Tier");
                    _grid.Columns.Add("Cnt", "Enabled Count");
                    _grid.Columns.Add("Opt", "Optional Modules Active");

                    var filtered = mods.Where(m => !hasTerm || m.CompanyName.Contains(term, StringComparison.OrdinalIgnoreCase) || m.CompanyCode.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();
                    _pager.SetRows(filtered.Select(m =>
                    {
                        var optActive = m.Modules.Where(x => !x.IsCore && x.IsEnabled).Select(x => SettingsPage.FormatModuleName(x.ModuleKey));
                        return new object[]
                        {
                            m.CompanyCode, m.CompanyName, m.EnterpriseTier,
                            $"{m.Modules.Count(x => x.IsEnabled)} / {m.Modules.Count}",
                            string.Join(", ", optActive)
                        };
                    }).ToList());
                }
                else if (opt.Key == "platform_users")
                {
                    var users = await _opsApi.GetUsersAsync();
                    _grid.Columns.Add("Name", "Full Name");
                    _grid.Columns.Add("Email", "Email");
                    _grid.Columns.Add("Role", "Role");
                    _grid.Columns.Add("Company", "Company ID");
                    _grid.Columns.Add("Status", "Status");
                    _grid.Columns.Add("Created", "Created At");
                    UiKit.ColorStatusColumn(_grid, "Status");

                    var filtered = users.Where(u => !hasTerm ||
                        u.FullName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                        u.Email.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();

                    _pager.SetRows(filtered.Select(u => new object[]
                    {
                        u.FullName, u.Email, string.Join(", ", u.Roles),
                        u.CompanyId?.ToString() ?? "Master (Global)",
                        u.IsActive ? "Active" : "Inactive",
                        u.CreatedAt.ToLocalTime().ToString("yyyy-MM-dd")
                    }).ToList());
                }
                else
                {
                    var logs = await _api.GetMasterAuditLogsAsync(_dtFrom.Value.Date, _dtTo.Value.Date.AddDays(1), term, 500);
                    _grid.Columns.Add("Time", "Timestamp");
                    _grid.Columns.Add("User", "User");
                    _grid.Columns.Add("Mod", "Module");
                    _grid.Columns.Add("Act", "Action");
                    _grid.Columns.Add("Ent", "Entity");
                    _grid.Columns.Add("Ref", "Reference");
                    _grid.Columns.Add("Reason", "Reason");

                    _pager.SetRows(logs.Select(l => new object[]
                    {
                        l.Timestamp.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                        l.UserName ?? "—", l.Module, l.Action,
                        $"{l.EntityType} #{l.EntityId}",
                        l.TransactionReference ?? "—", l.Reason ?? "—"
                    }).ToList());
                }

                if (_grid.Rows.Count == 0) ShowEmpty("No records match the selected platform report criteria.");
                else HideState();
            }
            catch (Exception ex) { ShowError("Unable to generate platform report: " + ex.Message, LoadAsync); }
        }

        private string PeriodLabel => $"{_dtFrom.Value:yyyy-MM-dd} to {_dtTo.Value:yyyy-MM-dd} (Master Admin Portal)";

        private ReportDataDto BuildPlatformReportDto(string title)
        {
            var dto = ReportExport.FromGrid(_grid, title,
                ("Total Tenants", _lblTotal.Text),
                ("Active Tenants", _lblActive.Text),
                ("Monthly Recurring Revenue", _lblMrr.Text),
                ("Annual Run Rate", _lblArr.Text));

            if (_lastBi is { } bi)
            {
                int billableCount = bi.TenantMetrics.Count(t => t.IsActive && t.Status is "Active" or "Past Due");
                decimal arpa = billableCount > 0 ? Math.Round(bi.MonthlyRecurringRevenue / billableCount, 2) : 0m;

                dto.SummarySectionTitle = "REVENUE SUMMARY (PLATFORM SUBSCRIPTIONS)";
                dto.SummaryLines.Add($"Monthly Recurring Revenue (MRR): PHP {bi.MonthlyRecurringRevenue:#,##0.00}   |   Annual Run Rate (ARR): PHP {bi.AnnualRunRate:#,##0.00}");
                dto.SummaryLines.Add($"Billable Tenants (Active + Past Due): {billableCount} / {bi.TotalTenants} total   |   Avg Monthly Revenue / Billable Tenant: PHP {arpa:#,##0.00}");
                dto.SummaryLines.Add($"Tenant Status Mix: Active: {bi.ActiveTenants}, Trial: {bi.TrialTenants}, Past Due: {bi.PastDueTenants}, Suspended/Cancelled: {bi.SuspendedOrCancelledTenants}   |   Seats: {bi.TotalUsers}/{bi.TotalSeatCapacity} ({bi.SeatUtilizationPercent:0.#}%)");

                if (bi.PlanBreakdown.Count > 0)
                {
                    string planText = string.Join("   |   ", bi.PlanBreakdown.Select(p =>
                    {
                        decimal share = bi.MonthlyRecurringRevenue > 0m
                            ? Math.Round(p.Mrr * 100m / bi.MonthlyRecurringRevenue, 1)
                            : 0m;
                        return $"{p.PlanName} ({p.TenantCount} tenant{(p.TenantCount == 1 ? "" : "s")}): PHP {p.Mrr:#,##0.00}/mo (PHP {p.Mrr * 12m:#,##0.00}/yr, {share:0.#}%)";
                    }));
                    dto.SummaryLines.Add($"Revenue by Plan Tier: {planText}");
                }
            }
            return dto;
        }

        private void OnExportPdf(object? sender, EventArgs e)
        {
            if (_grid.Columns.Count == 0)
            {
                Dialogs.Warn(this, "No data table loaded to export.");
                return;
            }
            var opt = _cboType.SelectedItem as ReportOpt;
            string title = opt?.Label ?? "Platform Report";
            try
            {
                var dto = BuildPlatformReportDto(title);
                ReportExport.SavePdfWithDialog(this, dto, PeriodLabel);
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to export platform report PDF.", ex); }
        }

        private void OnPrint(object? sender, EventArgs e)
        {
            var opt = _cboType.SelectedItem as ReportOpt;
            string title = opt?.Label ?? "Platform Report";
            try
            {
                var dto = BuildPlatformReportDto(title);
                ReportExport.PrintReport(this, dto, PeriodLabel);
            }
            catch (Exception ex) { Dialogs.Error(this, "Unable to print platform report.", ex); }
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
            : base("Master Audit Trail", "Immutable platform audit log covering tenant provisioning, subscriptions, modules, terms, and platform users.")
        {
            AddActions(
                UiKit.Button("Export PDF", ButtonKind.Primary, 115, (_, _) =>
                {
                    try
                    {
                        ReportExport.ExportGridPdf(this, _grid, "Master Audit Trail Report",
                            $"{_dtFrom.Value:yyyy-MM-dd} to {_dtTo.Value:yyyy-MM-dd} (Master Admin)");
                    }
                    catch (Exception ex) { Dialogs.Error(this, "Unable to export Master Audit PDF.", ex); }
                }),
                UiKit.Button("↻ Refresh", ButtonKind.Secondary, 100, async (_, _) => await LoadAsync())
            );

            _dtFrom.Value = DateTime.Today.AddDays(-30);
            _dtTo.Value = DateTime.Today;
            AddFilters(
                UiKit.FilterLabel("From:", _dtFrom), _dtFrom,
                UiKit.FilterLabel("To:", _dtTo), _dtTo,
                _txtSearch,
                UiKit.Button("Apply", ButtonKind.Secondary, 90, async (_, _) => await LoadAsync()));

            _grid.Columns.Add("Time", "Timestamp");
            _grid.Columns.Add("User", "Super Admin / User");
            _grid.Columns.Add("Mod", "Module");
            _grid.Columns.Add("Act", "Action");
            _grid.Columns.Add("Ent", "Entity");
            _grid.Columns.Add("Ref", "Reference");
            _grid.Columns.Add("Old", "Old Values");
            _grid.Columns.Add("New", "New Values");
            _grid.Columns.Add("Reason", "Reason");
            UiKit.ConfigureAuditGrid(_grid,
                ("Time", 95f, 125, false),
                ("User", 95f, 115, true),
                ("Mod", 72f, 80, false),
                ("Act", 105f, 115, true),
                ("Ent", 105f, 115, true),
                ("Ref", 95f, 100, true),
                ("Old", 190f, 175, true),
                ("New", 190f, 175, true),
                ("Reason", 95f, 95, true));
            UiKit.EnableRowDetailPreview(_grid, "Master Audit Entry");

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
                    UiKit.FormatAuditValues(l.OldValues),
                    UiKit.FormatAuditValues(l.NewValues),
                    l.Reason ?? "—"
                }).ToList());
                if (logs.Count == 0) ShowEmpty("No master audit entries recorded in this range.");
                else HideState();
            }
            catch (Exception ex) { ShowError("Unable to load master audit logs: " + ex.Message, LoadAsync); }
        }
    }
}
