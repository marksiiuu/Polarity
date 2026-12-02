using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    /// <summary>
    /// Live Dashboard / Overview backed by GET /tenant/{companyId}/dashboard.
    /// </summary>
    public class DashboardPage : PageBase
    {
        private readonly SalesApiService _api = new();
        private readonly Action<string> _navigate;

        private Label _lblSalesToday = null!;
        private Label _lblSalesTodayCap = null!;
        private Label _lblRevenue = null!;
        private Label _lblRevenueCap = null!;
        private Label _lblProducts = null!;
        private Label _lblProductsCap = null!;
        private Label _lblLowStock = null!;
        private Label _lblLowStockCap = null!;

        private Label _lblEmployees = null!;
        private Label _lblPresentToday = null!;
        private Label _lblPendingLeaves = null!;
        private Label _lblInventoryVal = null!;
        private Label? _lblPendingOrders;
        private Label? _lblPendingDeliveries;
        private Label? _lblMonthlyExpenses;
        private Label? _lblLatestPayroll;
        private Label? _lblActiveBranches;

        private Panel _chartPanel = null!;
        private DataGridView _dgvRecentTx = null!;
        private Panel _activitiesHost = null!;
        private Panel _lowStockHost = null!;

        private List<MonthlySalesPoint> _chartData = new();

        public DashboardPage(Action<string> navigate)
            : base("Dashboard Overview", "Real-time summary of sales, inventory, and operations.")
        {
            _navigate = navigate;

            AddActions(
                UiKit.Button("+ New POS Sale", ButtonKind.Primary, 145, (_, _) => _navigate("pos")),
                UiKit.Button("↻ Refresh", ButtonKind.Secondary, 110, async (_, _) => await LoadAsync())
            );

            BuildLayout();
        }

        private void BuildLayout()
        {
            // Build module-aware secondary KPI cards based on the tenant's enabled modules
            var modCards = new List<Control>
            {
                UiKit.SummaryCard("Inventory Valuation", out _lblInventoryVal, out _, Theme.Gold),
                UiKit.SummaryCard("Total Employees", out _lblEmployees, out _, Theme.Info),
                UiKit.SummaryCard("Present Today", out _lblPresentToday, out _, Theme.Success),
                UiKit.SummaryCard("Pending Leaves", out _lblPendingLeaves, out _, Theme.Warning)
            };

            if (Session.IsModuleEnabled(ErpModules.Procurement))
            {
                modCards.Add(UiKit.SummaryCard("Pending Orders", out var lblPo, out _, Theme.Warning));
                _lblPendingOrders = lblPo;
            }
            if (Session.IsModuleEnabled(ErpModules.Deliveries))
            {
                modCards.Add(UiKit.SummaryCard("Pending Deliveries", out var lblDel, out _, Theme.Muted));
                _lblPendingDeliveries = lblDel;
            }
            if (Session.IsModuleEnabled(ErpModules.Finance))
            {
                modCards.Add(UiKit.SummaryCard("Expenses (This Month)", out var lblExp, out _, Theme.Danger));
                _lblMonthlyExpenses = lblExp;
            }
            if (Session.IsModuleEnabled(ErpModules.Payroll))
            {
                modCards.Add(UiKit.SummaryCard("Latest Payroll", out var lblPay, out _, Theme.Info));
                _lblLatestPayroll = lblPay;
            }
            if (Session.IsModuleEnabled(ErpModules.Branches))
            {
                modCards.Add(UiKit.SummaryCard("Active Branches", out var lblBr, out _, Theme.Success));
                _lblActiveBranches = lblBr;
            }

            var chunks = modCards.Chunk(4).ToList();

            // Main scroll container inside PageBase content
            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Navy };
            var stack = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 1,
                RowCount = 1 + chunks.Count + 2,
                BackColor = Theme.Navy
            };
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 112)); // Primary KPI row
            foreach (var _ in chunks)
                stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 96));  // Module KPI rows
            stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 320)); // Chart + Low stock alerts
            stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 300)); // Recent Tx + Recent Activities

            // Row 1: Primary 4 KPI cards
            var row1 = MakeKpiRow(4);
            row1.Controls.Add(UiKit.SummaryCard("Total Sales (Today)", out _lblSalesToday, out _lblSalesTodayCap, Theme.Gold), 0, 0);
            row1.Controls.Add(UiKit.SummaryCard("Total Revenue (Net)", out _lblRevenue, out _lblRevenueCap, Theme.Success), 1, 0);
            row1.Controls.Add(UiKit.SummaryCard("Total Products", out _lblProducts, out _lblProductsCap, Theme.Info), 2, 0);
            var lowCard = UiKit.SummaryCard("Low Stock Items", out _lblLowStock, out _lblLowStockCap, Theme.Warning);
            lowCard.Margin = Padding.Empty;
            row1.Controls.Add(lowCard, 3, 0);

            var modRows = new List<TableLayoutPanel>();
            foreach (var chunk in chunks)
            {
                var r = MakeKpiRow(4);
                for (int i = 0; i < chunk.Length; i++)
                {
                    if (i == 3) chunk[i].Margin = Padding.Empty;
                    r.Controls.Add(chunk[i], i, 0);
                }
                modRows.Add(r);
            }

            // Row 3: Monthly Sales Chart (65%) + Low Stock Notifications (35%)
            var row3 = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Margin = new Padding(0, 4, 0, 10),
                BackColor = Theme.Navy
            };
            row3.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65));
            row3.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35));
            row3.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var chartSection = UiKit.Section("Monthly Sales", "Net sales across the last 12 months", out var chartBody);
            _chartPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Card };
            _chartPanel.Paint += DrawMonthlyChart;
            _chartPanel.Resize += (_, _) => _chartPanel.Invalidate();
            chartBody.Controls.Add(_chartPanel);

            var lowSection = UiKit.Section("Low Stock Notifications", "Products at or below reorder level", out _lowStockHost);
            lowSection.Margin = new Padding(0, 0, 0, 14);
            _lowStockHost.AutoScroll = true;

            row3.Controls.Add(chartSection, 0, 0);
            row3.Controls.Add(lowSection, 1, 0);

            // Row 4: Recent Transactions (65%) + Recent Activities (35%)
            var row4 = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Margin = Padding.Empty,
                BackColor = Theme.Navy
            };
            row4.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65));
            row4.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35));
            row4.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var txSection = UiKit.Section("Recent Transactions", "Latest sales recorded in the database", out var txBody);
            _dgvRecentTx = UiKit.Grid();
            _dgvRecentTx.Columns.Add("SaleNumber", "Invoice #");
            _dgvRecentTx.Columns.Add("Date", "Date");
            _dgvRecentTx.Columns.Add("Customer", "Customer");
            _dgvRecentTx.Columns.Add("Total", "Total");
            _dgvRecentTx.Columns.Add("Status", "Status");
            UiKit.ColorStatusColumn(_dgvRecentTx, "Status");
            txBody.Controls.Add(_dgvRecentTx);

            var actSection = UiKit.Section("Recent Activities", "Audit trail of latest operations", out _activitiesHost);
            actSection.Margin = new Padding(0, 0, 0, 14);
            _activitiesHost.AutoScroll = true;

            row4.Controls.Add(txSection, 0, 0);
            row4.Controls.Add(actSection, 1, 0);

            int rowIndex = 0;
            stack.Controls.Add(row1, 0, rowIndex++);
            foreach (var r in modRows)
                stack.Controls.Add(r, 0, rowIndex++);
            stack.Controls.Add(row3, 0, rowIndex++);
            stack.Controls.Add(row4, 0, rowIndex);
            scroll.Controls.Add(stack);

            SetContent(scroll);
        }

        private static TableLayoutPanel MakeKpiRow(int cols)
        {
            var t = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = cols,
                RowCount = 1,
                Margin = new Padding(0, 0, 0, 12),
                BackColor = Theme.Navy
            };
            for (int i = 0; i < cols; i++)
                t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / cols));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            return t;
        }

        public override async Task LoadAsync()
        {
            ShowLoading("Loading dashboard metrics…");
            try
            {
                var d = await _api.GetDashboardAsync();

                _lblSalesToday.Text = Theme.Money(d.TotalSalesToday);
                _lblSalesTodayCap.Text = $"{d.TransactionsToday} transaction(s) today";

                _lblRevenue.Text = Theme.Money(d.TotalRevenue);
                _lblRevenueCap.Text = $"This month: {Theme.Money(d.RevenueThisMonth)} ({d.TotalSalesCount} total sales)";

                _lblProducts.Text = d.TotalProducts.ToString("#,##0");
                _lblProductsCap.Text = $"{d.ActiveProducts} active in catalogue";

                _lblLowStock.Text = d.LowStockItems.ToString("#,##0");
                _lblLowStockCap.Text = d.LowStockItems > 0 ? "Action needed" : "All stock healthy";
                _lblLowStock.ForeColor = d.LowStockItems > 0 ? Theme.Warning : Theme.Success;

                _lblInventoryVal.Text = Theme.Money(d.InventoryValue);
                _lblEmployees.Text = d.TotalEmployees?.ToString("#,##0") ?? "—";
                _lblPresentToday.Text = d.PresentToday?.ToString("#,##0") ?? "—";
                _lblPendingLeaves.Text = d.PendingLeaves?.ToString("#,##0") ?? "—";
                if (_lblPendingOrders != null)
                    _lblPendingOrders.Text = d.PendingOrders?.ToString("#,##0") ?? "—";
                if (_lblPendingDeliveries != null)
                    _lblPendingDeliveries.Text = d.PendingDeliveries?.ToString("#,##0") ?? "—";
                if (_lblMonthlyExpenses != null)
                    _lblMonthlyExpenses.Text = Theme.Money(d.MonthlyExpenses ?? 0);
                if (_lblLatestPayroll != null)
                    _lblLatestPayroll.Text = Theme.Money(d.LatestPayrollTotal ?? 0);
                if (_lblActiveBranches != null)
                    _lblActiveBranches.Text = d.ActiveBranches?.ToString("#,##0") ?? "—";

                _chartData = d.MonthlySales;
                _chartPanel.Invalidate();

                _dgvRecentTx.Rows.Clear();
                foreach (var tx in d.RecentTransactions)
                {
                    _dgvRecentTx.Rows.Add(
                        tx.SaleNumber,
                        tx.SaleDate.ToLocalTime().ToString("MMM dd, HH:mm"),
                        tx.CustomerName ?? "Walk-in",
                        Theme.Money(tx.Total),
                        tx.Status);
                }

                RenderLowStock(d.LowStock);
                RenderActivities(d.RecentActivities);

                HideState();
            }
            catch (Exception ex)
            {
                ShowError("Unable to load dashboard data: " + ex.Message, LoadAsync);
            }
        }

        private void RenderLowStock(List<LowStockDto> items)
        {
            _lowStockHost.Controls.Clear();
            if (items.Count == 0)
            {
                var ok = UiKit.Label("✓  All active products are above reorder level.", 9.5f, Theme.Success);
                ok.Location = new Point(4, 12);
                _lowStockHost.Controls.Add(ok);
                return;
            }

            int y = 4;
            foreach (var item in items)
            {
                var row = new Panel { Location = new Point(0, y), Width = Math.Max(220, _lowStockHost.ClientSize.Width - 20), Height = 44, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
                var name = UiKit.Label(item.ProductName, 9.5f, Theme.Text, true);
                name.Location = new Point(2, 2);
                var qty = UiKit.Label($"Stock: {item.QuantityOnHand:0.##} (Min: {item.ReorderLevel:0.##})", 8.5f,
                    item.QuantityOnHand <= 0 ? Theme.Danger : Theme.Warning);
                qty.Location = new Point(2, 22);
                row.Controls.Add(name);
                row.Controls.Add(qty);
                _lowStockHost.Controls.Add(row);
                y += 46;
            }
        }

        private void RenderActivities(List<ActivityDto> activities)
        {
            _activitiesHost.Controls.Clear();
            if (activities.Count == 0)
            {
                var empty = UiKit.Label("No activity logged yet.", 9.5f, Theme.Muted);
                empty.Location = new Point(4, 12);
                _activitiesHost.Controls.Add(empty);
                return;
            }

            int y = 4;
            foreach (var a in activities)
            {
                var row = new Panel { Location = new Point(0, y), Width = Math.Max(220, _activitiesHost.ClientSize.Width - 20), Height = 46, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
                var title = UiKit.Label($"{a.Action}  •  {a.Timestamp.ToLocalTime():MMM dd HH:mm}", 9, Theme.Gold, true);
                title.Location = new Point(2, 2);
                var det = UiKit.Label(a.Details ?? a.UserName ?? "", 8.5f, Theme.Muted);
                det.Location = new Point(2, 22);
                row.Controls.Add(title);
                row.Controls.Add(det);
                _activitiesHost.Controls.Add(row);
                y += 48;
            }
        }

        private void DrawMonthlyChart(object? sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int w = _chartPanel.ClientSize.Width;
            int h = _chartPanel.ClientSize.Height;
            if (w < 80 || h < 80) return;

            int left = 64, right = 18, top = 16, bottom = 34;
            int plotW = w - left - right;
            int plotH = h - top - bottom;

            using var gridPen = new Pen(Theme.Border, 1);
            using var labelBrush = new SolidBrush(Theme.Muted);
            using var labelFont = Theme.Font(8);

            decimal max = _chartData.Count > 0 ? _chartData.Max(x => x.Total) : 0;
            if (max <= 0) max = 1000m;

            // Horizontal grid & Y labels
            for (int i = 0; i <= 4; i++)
            {
                int y = top + i * plotH / 4;
                g.DrawLine(gridPen, left, y, w - right, y);
                decimal val = max * (4 - i) / 4m;
                string txt = val >= 1000 ? $"₱{val / 1000m:0.#}k" : $"₱{val:0}";
                g.DrawString(txt, labelFont, labelBrush, 4, y - 7);
            }

            if (_chartData.Count == 0) return;

            int n = _chartData.Count;
            float slot = (float)plotW / n;
            float barW = Math.Max(8, Math.Min(32, slot * 0.58f));
            using var barBrush = new SolidBrush(Theme.Gold);

            for (int i = 0; i < n; i++)
            {
                var pt = _chartData[i];
                float ratio = (float)(pt.Total / max);
                float barH = Math.Max(pt.Total > 0 ? 3 : 0, ratio * plotH);
                float x = left + i * slot + (slot - barW) / 2f;
                float y = top + plotH - barH;

                if (barH > 0)
                    g.FillRectangle(barBrush, x, y, barW, barH);

                string mLabel = CultureInfo.CurrentCulture.DateTimeFormat.GetAbbreviatedMonthName(pt.Month);
                var sz = g.MeasureString(mLabel, labelFont);
                g.DrawString(mLabel, labelFont, labelBrush, left + i * slot + (slot - sz.Width) / 2f, top + plotH + 8);
            }
        }
    }
}

