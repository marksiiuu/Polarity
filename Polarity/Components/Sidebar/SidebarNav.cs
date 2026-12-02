using System.Drawing;
using System.Windows.Forms;
using Polarity.Services;

namespace Polarity.Ui
{
    public record NavItem(string Key, string Icon, string Label, string[]? AllowedRoles = null);

    public record NavGroup(string Title, List<NavItem> Items, bool Collapsible = true);

    /// <summary>
    /// Collapsible, scrollable sidebar navigation matching the Polarity ERP hierarchy.
    /// </summary>
    public class SidebarNav : Panel
    {
        private readonly Panel _scrollHost;
        private readonly FlowLayoutPanel _stack;
        private readonly Dictionary<string, Button> _buttons = new();
        private string _activeKey = "dashboard";

        public event Action<string>? ItemSelected;

        public SidebarNav()
        {
            Dock = DockStyle.Fill;
            BackColor = Theme.Sidebar;
            Padding = Padding.Empty;

            // Brand header
            var brand = new Panel { Dock = DockStyle.Top, Height = 82, BackColor = Theme.Sidebar, Padding = new Padding(18, 14, 12, 8) };
            var logo = UiKit.Label("⬡ POLARITY", 18, Theme.Gold, true);
            logo.Location = new Point(16, 14);
            var sub = UiKit.Label("IT TRADING ERP", 8, Theme.Muted, true);
            sub.Location = new Point(42, 52);
            brand.Controls.Add(logo);
            brand.Controls.Add(sub);

            // Bottom user profile
            var profile = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 72,
                BackColor = Color.FromArgb(9, 21, 39),
                Padding = new Padding(16, 12, 12, 10)
            };
            var divider = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Theme.Border };
            profile.Controls.Add(divider);

            string userName = Session.IsSignedIn ? Session.Current.FullName : "Guest";
            string userRole = Session.IsSignedIn ? Session.PrimaryRole : "";

            var lblUser = UiKit.Label(userName, 10, Theme.Text, true);
            lblUser.Location = new Point(16, 14);
            var lblRole = UiKit.Label(userRole, 8.5f, Theme.Gold);
            lblRole.Location = new Point(16, 38);
            profile.Controls.Add(lblUser);
            profile.Controls.Add(lblRole);

            // Scrollable nav stack
            _scrollHost = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                BackColor = Theme.Sidebar,
                Padding = new Padding(8, 4, 8, 8)
            };

            _stack = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BackColor = Theme.Sidebar,
                Margin = Padding.Empty,
                Padding = new Padding(0, 0, 0, 12)
            };
            _scrollHost.Controls.Add(_stack);

            // Keep stack width matched to scrollHost client width
            _scrollHost.Layout += (_, _) => UpdateItemWidths();
            _scrollHost.Resize += (_, _) => UpdateItemWidths();

            Controls.Add(_scrollHost);
            Controls.Add(profile);
            Controls.Add(brand);

            BuildGroups();
        }

        private void UpdateItemWidths()
        {
            int w = Math.Max(200, _scrollHost.ClientSize.Width - 18);
            _stack.Width = w;
            foreach (Control c in _stack.Controls)
                c.Width = w;
        }

        private void BuildGroups()
        {
            var groups = new List<NavGroup>
            {
                new("WORKSPACE", new List<NavItem>
                {
                    new("dashboard", "▦", "Dashboard")
                }, Collapsible: false),

                new("SALES", new List<NavItem>
                {
                    new("pos", "⊞", "Point of Sale (POS)"),
                    new("sales", "▥", "Sales Management"),
                    new("customers", "♙", "Customers")
                }),

                new("INVENTORY & OPERATIONS", new List<NavItem>
                {
                    new("inventory", "◇", "Inventory Management"),
                    new("procurement", "▣", "Procurement Management", new[] { AppRoles.SuperAdmin, AppRoles.Administrator, AppRoles.Manager }),
                    new("suppliers", "♧", "Supplier Management"),
                    new("deliveries", "▱", "Deliveries Management")
                }),

                new("FINANCE", new List<NavItem>
                {
                    new("finance", "₱", "Finance Management", new[] { AppRoles.SuperAdmin, AppRoles.Administrator, AppRoles.Manager }),
                    new("payroll", "▤", "Payroll Management", new[] { AppRoles.SuperAdmin, AppRoles.Administrator })
                }),

                new("HUMAN RESOURCES", new List<NavItem>
                {
                    new("employees", "♙", "Employee Management", new[] { AppRoles.SuperAdmin, AppRoles.Administrator, AppRoles.Manager }),
                    new("departments", "◫", "Department Management", new[] { AppRoles.SuperAdmin, AppRoles.Administrator, AppRoles.Manager }),
                    new("leave_attendance", "◷", "Leave & Attendance", new[] { AppRoles.SuperAdmin, AppRoles.Administrator, AppRoles.Manager })
                }),

                new("ADMINISTRATION", new List<NavItem>
                {
                    new("users", "⚙", "User Management", new[] { AppRoles.SuperAdmin, AppRoles.Administrator }),
                    new("branches", "◈", "Branch Management", new[] { AppRoles.SuperAdmin, AppRoles.Administrator }),
                    new("modules", "❖", "Module Management", new[] { AppRoles.SuperAdmin }),
                    new("reports", "◩", "Reports", new[] { AppRoles.SuperAdmin, AppRoles.Administrator, AppRoles.Manager }),
                    new("backup", "◪", "Backup and Restore", new[] { AppRoles.SuperAdmin, AppRoles.Administrator }),
                    new("settings", "☰", "Settings", new[] { AppRoles.SuperAdmin, AppRoles.Administrator })
                })
            };

            foreach (var group in groups)
            {
                var visibleItems = group.Items
                    .Where(i => (i.AllowedRoles == null || !Session.IsSignedIn || Session.IsInRole(i.AllowedRoles))
                             && (i.Key == "modules" || Session.IsModuleEnabled(i.Key)))
                    .ToList();

                if (visibleItems.Count == 0) continue;

                var groupItems = new List<Button>();
                bool expanded = true;

                var headerBtn = new Button
                {
                    Text = group.Collapsible ? $"▾ {group.Title}" : $" {group.Title}",
                    Height = 28,
                    Width = 240,
                    FlatStyle = FlatStyle.Flat,
                    TextAlign = ContentAlignment.MiddleLeft,
                    Font = Theme.Font(8, FontStyle.Bold),
                    ForeColor = Theme.Muted,
                    BackColor = Theme.Sidebar,
                    Margin = new Padding(0, 10, 0, 2),
                    Padding = new Padding(6, 0, 0, 0),
                    Cursor = group.Collapsible ? Cursors.Hand : Cursors.Default
                };
                headerBtn.FlatAppearance.BorderSize = 0;
                headerBtn.FlatAppearance.MouseOverBackColor = group.Collapsible ? Theme.Hover : Theme.Sidebar;
                headerBtn.FlatAppearance.MouseDownBackColor = Theme.Sidebar;

                _stack.Controls.Add(headerBtn);

                foreach (var item in visibleItems)
                {
                    var btn = CreateNavButton(item);
                    _buttons[item.Key] = btn;
                    groupItems.Add(btn);
                    _stack.Controls.Add(btn);
                }

                if (group.Collapsible)
                {
                    headerBtn.Click += (_, _) =>
                    {
                        expanded = !expanded;
                        headerBtn.Text = (expanded ? "▾ " : "▸ ") + group.Title;
                        foreach (var b in groupItems)
                            b.Visible = expanded;
                    };
                }
            }

            SetActive("dashboard");
        }

        private Button CreateNavButton(NavItem item)
        {
            var btn = new Button
            {
                Text = $" {item.Icon} {item.Label}",
                Name = "nav_" + item.Key,
                Height = 38,
                Width = 240,
                FlatStyle = FlatStyle.Flat,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = Theme.Font(9.5f),
                ForeColor = Theme.Muted,
                BackColor = Theme.Sidebar,
                Margin = new Padding(0, 1, 0, 1),
                Padding = new Padding(8, 0, 0, 0),
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderSize = 0;
            btn.FlatAppearance.MouseOverBackColor = Theme.Hover;
            btn.Click += (_, _) =>
            {
                SetActive(item.Key);
                ItemSelected?.Invoke(item.Key);
            };
            return btn;
        }

        public void SetActive(string key)
        {
            _activeKey = key;
            foreach (var (k, btn) in _buttons)
            {
                bool active = k == _activeKey;
                btn.ForeColor = active ? Theme.Gold : Theme.Muted;
                btn.BackColor = active ? Theme.Hover : Theme.Sidebar;
                btn.Font = Theme.Font(9.5f, active ? FontStyle.Bold : FontStyle.Regular);
            }
        }
    }
}

