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
    [System.ComponentModel.DesignerCategory("Code")]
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
        private Label? _lblPendingApprovals;
        private Label? _lblOverdueApprovals;
        private Label? _lblApprovedApprovals;
        private Label? _lblMonthProfit;

        private Panel _chartPanel = null!;
        private Panel _topProductsPanel = null!;
        private Panel _paymentChartPanel = null!;
        private DataGridView _dgvRecentTx = null!;
        private Panel _activitiesHost = null!;
        private Panel _lowStockHost = null!;

        private List<MonthlySalesPoint> _chartData = new();
        private List<TopProductPoint> _topProducts = new();
        private List<PaymentMethodPoint> _paymentBreakdown = new();

        public DashboardPage(Action<string> navigate)
            : base("Dashboard Overview", "Real-time summary of sales, inventory, and operations.")
        {
            _navigate = navigate;

            if (Session.IsManagerOrAbove)
            {
                AddActions(
                    UiKit.Button("+ New POS Sale", ButtonKind.Primary, 145, (_, _) => _navigate("pos")),
                    UiKit.Button("✓ Approvals", ButtonKind.Secondary, 120, (_, _) =>
                    {
                        using var dlg = new ApprovalInboxDialog();
                        if (dlg.ShowDialog(this) == DialogResult.OK) _ = LoadAsync();
                    }),
                    UiKit.Button("↻ Refresh", ButtonKind.Secondary, 110, async (_, _) => await LoadAsync())
                );
            }
            else
            {
                AddActions(
                    UiKit.Button("+ New POS Sale", ButtonKind.Primary, 145, (_, _) => _navigate("pos")),
                    UiKit.Button("↻ Refresh", ButtonKind.Secondary, 110, async (_, _) => await LoadAsync())
                );
            }

            BuildLayout();
        }

        private void BuildLayout()
        {
            var invCard = UiKit.SummaryCard("Inventory Valuation", out _lblInventoryVal, out _, Theme.Gold);
            MakeCardClickable(invCard, () => { if (Session.IsModuleEnabled(ErpModules.Inventory)) _navigate("inventory"); });
            var empCard = UiKit.SummaryCard("Total Employees", out _lblEmployees, out _, Theme.Info);
            MakeCardClickable(empCard, () => { if (Session.IsManagerOrAbove && Session.IsModuleEnabled(ErpModules.Employees)) _navigate("employees"); });
            var presCard = UiKit.SummaryCard("Present Today", out _lblPresentToday, out _, Theme.Success);
            MakeCardClickable(presCard, () => { if (Session.IsManagerOrAbove && Session.IsModuleEnabled(ErpModules.LeaveAttendance)) _navigate("leave_attendance"); else _navigate("my_attendance"); });
            var leaveCard = UiKit.SummaryCard("Pending Leaves", out _lblPendingLeaves, out _, Theme.Warning);
            MakeCardClickable(leaveCard, () => { if (Session.IsManagerOrAbove && Session.IsModuleEnabled(ErpModules.LeaveAttendance)) _navigate("leave_attendance"); else _navigate("my_attendance"); });

            // Build module-aware secondary KPI cards based on the tenant's enabled modules
            var modCards = new List<Control>
            {
                invCard,
                empCard,
                presCard,
                leaveCard
            };

            if (Session.IsModuleEnabled(ErpModules.Procurement))
            {
                var poCard = UiKit.SummaryCard("Pending Orders", out var lblPo, out _, Theme.Warning);
                MakeCardClickable(poCard, () => { if (Session.IsManagerOrAbove) _navigate("procurement"); });
                modCards.Add(poCard);
                _lblPendingOrders = lblPo;
            }
            if (Session.IsModuleEnabled(ErpModules.Deliveries))
            {
                var delCard = UiKit.SummaryCard("Pending Deliveries", out var lblDel, out _, Theme.Muted);
                MakeCardClickable(delCard, () => _navigate("deliveries"));
                modCards.Add(delCard);
                _lblPendingDeliveries = lblDel;
            }
            if (Session.IsModuleEnabled(ErpModules.Finance))
            {
                var expCard = UiKit.SummaryCard("Expenses (This Month)", out var lblExp, out _, Theme.Danger);
                MakeCardClickable(expCard, () => { if (Session.IsManagerOrAbove) _navigate("finance"); });
                modCards.Add(expCard);
                _lblMonthlyExpenses = lblExp;

                if (Session.IsManagerOrAbove)
                {
                    var netCard = UiKit.SummaryCard("Net Profit (This Month)", out var lblNet, out _, Theme.Success);
                    MakeCardClickable(netCard, () => _navigate("finance"));
                    modCards.Add(netCard);
                    _lblMonthProfit = lblNet;
                }
            }
            if (Session.IsModuleEnabled(ErpModules.Payroll))
            {
                var payCard = UiKit.SummaryCard("Latest Payroll", out var lblPay, out _, Theme.Info);
                MakeCardClickable(payCard, () => { if (Session.IsManagerOrAbove) _navigate("payroll"); else _navigate("my_attendance"); });
                modCards.Add(payCard);
                _lblLatestPayroll = lblPay;
            }
            if (Session.IsModuleEnabled(ErpModules.Branches))
            {
                var brCard = UiKit.SummaryCard("Active Branches", out var lblBr, out _, Theme.Success);
                MakeCardClickable(brCard, () => { if (Session.IsAdminOrAbove) _navigate("branches"); });
                modCards.Add(brCard);
                _lblActiveBranches = lblBr;
            }
            if (Session.IsManagerOrAbove)
            {
                var pendAppCard = UiKit.SummaryCard("Pending Approvals", out var lblPa, out _, Theme.Warning);
                MakeCardClickable(pendAppCard, () => OpenApprovalDrillDown("Pending", false));
                modCards.Add(pendAppCard);
                _lblPendingApprovals = lblPa;

                var overAppCard = UiKit.SummaryCard("Overdue Approvals", out var lblOa, out _, Theme.Danger);
                MakeCardClickable(overAppCard, () => OpenApprovalDrillDown(null, true));
                modCards.Add(overAppCard);
                _lblOverdueApprovals = lblOa;

                var appAppCard = UiKit.SummaryCard("Approved Requests", out var lblAa, out _, Theme.Success);
                MakeCardClickable(appAppCard, () => OpenApprovalDrillDown("Approved", false));
                modCards.Add(appAppCard);
                _lblApprovedApprovals = lblAa;
            }

            var chunks = modCards.Chunk(4).ToList();

            // Main scroll container inside PageBase content
            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Navy };
            var stack = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 1,
                RowCount = 1 + chunks.Count + 3,
                BackColor = Theme.Navy
            };
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 112)); // Primary KPI row
            foreach (var _ in chunks)
                stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 96));  // Module KPI rows
            stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 320)); // Monthly Sales + Low stock alerts
            stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 290)); // Top Products + Payment Breakdown
            stack.RowStyles.Add(new RowStyle(SizeType.Absolute, 300)); // Recent Tx + Recent Activities

            // Row 1: Primary 4 KPI cards
            var row1 = MakeKpiRow(4);
            var salesTodayCard = UiKit.SummaryCard("Total Sales (Today)", out _lblSalesToday, out _lblSalesTodayCap, Theme.Gold);
            MakeCardClickable(salesTodayCard, () => _navigate("sales"));
            row1.Controls.Add(salesTodayCard, 0, 0);

            var revCard = UiKit.SummaryCard("Total Revenue (Net)", out _lblRevenue, out _lblRevenueCap, Theme.Success);
            MakeCardClickable(revCard, () => _navigate(Session.IsManagerOrAbove && Session.IsModuleEnabled(ErpModules.Finance) ? "finance" : "sales"));
            row1.Controls.Add(revCard, 1, 0);

            var prodCard = UiKit.SummaryCard("Total Products", out _lblProducts, out _lblProductsCap, Theme.Info);
            MakeCardClickable(prodCard, () => _navigate("inventory"));
            row1.Controls.Add(prodCard, 2, 0);

            var lowCard = UiKit.SummaryCard("Low Stock Items", out _lblLowStock, out _lblLowStockCap, Theme.Warning);
            MakeCardClickable(lowCard, () => _navigate("inventory"));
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

            // Row 3b: Top Selling Products (55%) + Sales by Payment Method (45%)
            var rowCharts2 = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Margin = new Padding(0, 0, 0, 10),
                BackColor = Theme.Navy
            };
            rowCharts2.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
            rowCharts2.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));
            rowCharts2.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var topProdSection = UiKit.Section("Top Selling Products", "Best-performing items by net revenue", out var topProdBody);
            _topProductsPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Card };
            _topProductsPanel.Paint += DrawTopProductsChart;
            _topProductsPanel.Resize += (_, _) => _topProductsPanel.Invalidate();
            topProdBody.Controls.Add(_topProductsPanel);

            var paySection = UiKit.Section("Sales by Payment Method", "Tender breakdown across completed sales", out var payBody);
            paySection.Margin = new Padding(0, 0, 0, 14);
            _paymentChartPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Card };
            _paymentChartPanel.Paint += DrawPaymentDonutChart;
            _paymentChartPanel.Resize += (_, _) => _paymentChartPanel.Invalidate();
            payBody.Controls.Add(_paymentChartPanel);

            rowCharts2.Controls.Add(topProdSection, 0, 0);
            rowCharts2.Controls.Add(paySection, 1, 0);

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
            _dgvRecentTx.CellDoubleClick += (_, _) => _navigate("sales");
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
            stack.Controls.Add(rowCharts2, 0, rowIndex++);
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

        private static void MakeCardClickable(Control card, Action onClick)
        {
            void Attach(Control c)
            {
                c.Cursor = Cursors.Hand;
                c.Click += (_, _) => onClick();
                foreach (Control child in c.Controls)
                    Attach(child);
            }
            Attach(card);
        }

        private async void OpenApprovalDrillDown(string? status, bool overdueOnly)
        {
            if (!Session.IsManagerOrAbove) return;
            using var dlg = new ApprovalInboxDialog(null, status, overdueOnly);
            dlg.ShowDialog(FindForm());
            await LoadAsync();
        }

        public override async Task LoadAsync()
        {
            ShowLoading("Loading dashboard metrics…");
            try
            {
                var d = await _api.GetDashboardAsync(Session.ActiveBranchId);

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
                if (_lblMonthProfit != null)
                    _lblMonthProfit.Text = Theme.Money(d.NetProfitThisMonth ?? 0m);
                if (_lblPendingApprovals != null)
                    _lblPendingApprovals.Text = (d.PendingApprovals ?? 0).ToString("#,##0");
                if (_lblOverdueApprovals != null)
                    _lblOverdueApprovals.Text = (d.OverdueApprovals ?? 0).ToString("#,##0");
                if (_lblApprovedApprovals != null)
                    _lblApprovedApprovals.Text = (d.ApprovedApprovals ?? 0).ToString("#,##0");

                _chartData = d.MonthlySales;
                _chartPanel.Invalidate();
                _topProducts = d.TopProducts;
                _topProductsPanel.Invalidate();
                _paymentBreakdown = d.PaymentBreakdown;
                _paymentChartPanel.Invalidate();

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

        private void DrawTopProductsChart(object? sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Card);

            int w = _topProductsPanel.Width;
            int h = _topProductsPanel.Height;
            if (w < 120 || h < 80) return;

            using var labelFont = Theme.Font(8.5f);
            using var valFont = Theme.Font(8.5f, FontStyle.Bold);
            using var labelBrush = new SolidBrush(Theme.Text);
            using var mutedBrush = new SolidBrush(Theme.Muted);

            if (_topProducts.Count == 0)
            {
                g.DrawString("No product sales recorded yet.", Theme.Font(9.5f), mutedBrush, 12, 16);
                return;
            }

            decimal max = _topProducts.Max(p => p.Revenue);
            if (max <= 0) max = 1;

            int left = 150, right = 95, top = 12, bottom = 12;
            int plotW = Math.Max(40, w - left - right);
            int slotH = Math.Max(26, (h - top - bottom) / _topProducts.Count);
            int barH = Math.Min(18, slotH - 12);

            Color[] palette = { Theme.Gold, Theme.Info, Theme.Success, Theme.Warning, Color.FromArgb(165, 130, 235) };

            for (int i = 0; i < _topProducts.Count; i++)
            {
                var p = _topProducts[i];
                int y = top + i * slotH + (slotH - barH) / 2;

                string name = p.ProductName.Length > 20 ? p.ProductName[..19] + "…" : p.ProductName;
                g.DrawString(name, labelFont, labelBrush, 8, y + 1);

                using var trackBrush = new SolidBrush(Color.FromArgb(24, 42, 68));
                g.FillRectangle(trackBrush, left, y, plotW, barH);

                float fillW = Math.Max(4, (float)(p.Revenue / max) * plotW);
                using var barBrush = new SolidBrush(palette[i % palette.Length]);
                g.FillRectangle(barBrush, left, y, fillW, barH);

                g.DrawString(Theme.Money(p.Revenue), valFont, mutedBrush, left + plotW + 8, y + 1);
            }
        }

        private void DrawPaymentDonutChart(object? sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Card);

            int w = _paymentChartPanel.Width;
            int h = _paymentChartPanel.Height;
            if (w < 140 || h < 100) return;

            using var mutedBrush = new SolidBrush(Theme.Muted);
            if (_paymentBreakdown.Count == 0)
            {
                g.DrawString("No payment records yet.", Theme.Font(9.5f), mutedBrush, 12, 16);
                return;
            }

            decimal total = _paymentBreakdown.Sum(x => x.Total);
            if (total <= 0) total = 1;

            int dia = Math.Max(80, Math.Min(h - 32, w / 2 - 24));
            var rect = new Rectangle(18, (h - dia) / 2, dia, dia);

            Color[] palette = { Theme.Gold, Theme.Success, Theme.Info, Theme.Warning, Theme.Danger };
            float startAngle = -90f;

            for (int i = 0; i < _paymentBreakdown.Count; i++)
            {
                float sweep = (float)(_paymentBreakdown[i].Total / total) * 360f;
                using var b = new SolidBrush(palette[i % palette.Length]);
                g.FillPie(b, rect, startAngle, sweep);
                startAngle += sweep;
            }

            // Donut hole
            int hole = (int)(dia * 0.56f);
            var holeRect = new Rectangle(rect.X + (dia - hole) / 2, rect.Y + (dia - hole) / 2, hole, hole);
            using (var holeBrush = new SolidBrush(Theme.Card))
                g.FillEllipse(holeBrush, holeRect);

            using (var centerFont = Theme.Font(8.5f, FontStyle.Bold))
            using (var centerBrush = new SolidBrush(Theme.Text))
            {
                string centerTxt = Theme.Money(total);
                var sz = g.MeasureString(centerTxt, centerFont);
                g.DrawString(centerTxt, centerFont, centerBrush,
                    holeRect.X + (hole - sz.Width) / 2f,
                    holeRect.Y + (hole - sz.Height) / 2f);
            }

            // Legend on the right
            int lx = rect.Right + 22;
            int ly = Math.Max(16, (h - _paymentBreakdown.Count * 30) / 2);
            using var nameFont = Theme.Font(9f, FontStyle.Bold);
            using var subFont = Theme.Font(8f);
            using var textBrush = new SolidBrush(Theme.Text);

            for (int i = 0; i < _paymentBreakdown.Count; i++)
            {
                var item = _paymentBreakdown[i];
                decimal pct = (item.Total / total) * 100m;
                using var swatch = new SolidBrush(palette[i % palette.Length]);
                g.FillRectangle(swatch, lx, ly + 4, 10, 10);
                g.DrawString($"{item.PaymentMethod} ({pct:0.#}%)", nameFont, textBrush, lx + 16, ly);
                g.DrawString($"{Theme.Money(item.Total)} • {item.Count} tx", subFont, mutedBrush, lx + 16, ly + 15);
                ly += 34;
            }
        }
    }
}

