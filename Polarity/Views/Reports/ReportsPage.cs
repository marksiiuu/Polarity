using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Polarity.domain.entities;
using Polarity.Services;

namespace Polarity.Ui
{
    [System.ComponentModel.DesignerCategory("Code")]
    public class ReportsPage : PageBase
    {
        private readonly ReportApiService _api = new();
        private readonly ComboBox _cboType = UiKit.Combo(200);
        private readonly ComboBox _cboPreset = UiKit.Combo(120);
        private readonly DateTimePicker _dtFrom = UiKit.DatePicker(112);
        private readonly DateTimePicker _dtTo = UiKit.DatePicker(112);
        private readonly TextBox _txtSearch = UiKit.SearchBox("Filter results…", 165);

        private readonly Label[] _cardTitles = new Label[4];
        private readonly Label[] _cardValues = new Label[4];
        private readonly Panel _chartPanel = new();
        private readonly DataGridView _grid = UiKit.Grid();
        private readonly GridPager _pager;

        private ReportDataDto? _current;

        private record ReportTypeOpt(string Key, string Label) { public override string ToString() => Label; }

        public ReportsPage()
            : base("Reports", "Generate real-time business reports with charts, date filters, and PDF / Excel / Print export.")
        {
            AddActions(
                UiKit.Button("Export PDF", ButtonKind.Primary, 115, OnExportPdf),
                UiKit.Button("Export Excel (CSV)", ButtonKind.Secondary, 155, OnExportExcel),
                UiKit.Button("Print", ButtonKind.Secondary, 85, OnPrint),
                UiKit.Button("↻ Generate", ButtonKind.Secondary, 110, async (_, _) => await LoadAsync())
            );

            var cards = new Panel[4];
            for (int i = 0; i < 4; i++)
            {
                cards[i] = UiKit.SummaryCard("Metric", out _cardValues[i], out _cardTitles[i], Theme.Gold);
            }
            SetCards(cards);

            _cboType.DropDownWidth = 245;
            _cboType.Items.Add(new ReportTypeOpt("sales", "Sales Report"));
            _cboType.Items.Add(new ReportTypeOpt("inventory", "Inventory Report"));
            if (Session.IsModuleEnabled(ErpModules.Inventory))
                _cboType.Items.Add(new ReportTypeOpt("stock_movements", "Stock Movements Report"));
            _cboType.Items.Add(new ReportTypeOpt("movements", "All Movements & Audit Trail"));
            if (Session.IsModuleEnabled(ErpModules.Procurement))
                _cboType.Items.Add(new ReportTypeOpt("procurement", "Procurement Report"));
            if (Session.IsModuleEnabled(ErpModules.Deliveries))
                _cboType.Items.Add(new ReportTypeOpt("deliveries", "Delivery Report"));
            if (Session.IsModuleEnabled(ErpModules.Finance))
            {
                _cboType.Items.Add(new ReportTypeOpt("finance", "Financial Report"));
                _cboType.Items.Add(new ReportTypeOpt("vat", "VAT & Tax Summary Report"));
            }
            if (Session.IsModuleEnabled(ErpModules.Payroll))
                _cboType.Items.Add(new ReportTypeOpt("payroll", "Payroll Report"));
            _cboType.Items.Add(new ReportTypeOpt("employees", "Employee Report"));
            _cboType.SelectedIndex = 0;
            _cboType.SelectedIndexChanged += async (_, _) => await LoadAsync();

            _cboPreset.Items.AddRange(new object[] { "Daily (Today)", "Weekly (7d)", "Monthly (30d)", "Yearly (1y)", "Custom" });
            _cboPreset.SelectedIndex = 2;
            _cboPreset.SelectedIndexChanged += OnPresetChanged;

            _dtFrom.Value = DateTime.Today.AddDays(-30);
            _dtTo.Value = DateTime.Today;

            var btnApply = UiKit.Button("Apply", ButtonKind.Secondary, 95, async (_, _) => await LoadAsync());
            AddFilters(_cboType, _cboPreset, _dtFrom, _dtTo, _txtSearch, btnApply);

            var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Navy };
            split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            split.RowStyles.Add(new RowStyle(SizeType.Absolute, 175));
            split.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var chartSec = UiKit.Section("Report Chart", null, out var chartBody);
            chartSec.Margin = new Padding(0, 0, 0, 12);
            _chartPanel.Dock = DockStyle.Fill;
            _chartPanel.BackColor = Theme.Card;
            _chartPanel.Paint += DrawChart;
            _chartPanel.Resize += (_, _) => _chartPanel.Invalidate();
            chartBody.Controls.Add(_chartPanel);

            split.Controls.Add(chartSec, 0, 0);
            split.Controls.Add(_grid, 0, 1);

            SetContent(split);
            _pager = new GridPager(_grid);
            SetFooter(_pager);
        }

        private void OnPresetChanged(object? sender, EventArgs e)
        {
            switch (_cboPreset.SelectedIndex)
            {
                case 0: _dtFrom.Value = DateTime.Today; _dtTo.Value = DateTime.Today; break;
                case 1: _dtFrom.Value = DateTime.Today.AddDays(-7); _dtTo.Value = DateTime.Today; break;
                case 2: _dtFrom.Value = DateTime.Today.AddDays(-30); _dtTo.Value = DateTime.Today; break;
                case 3: _dtFrom.Value = DateTime.Today.AddYears(-1); _dtTo.Value = DateTime.Today; break;
            }
        }

        public override async Task LoadAsync()
        {
            var opt = _cboType.SelectedItem as ReportTypeOpt ?? new ReportTypeOpt("sales", "Sales Report");
            ShowLoading($"Generating {opt.Label}…");
            try
            {
                _current = await _api.GetReportAsync(opt.Key, _dtFrom.Value, _dtTo.Value, _txtSearch.Text.Trim());

                for (int i = 0; i < 4; i++)
                {
                    if (i < _current.Cards.Count)
                    {
                        _cardValues[i].Text = _current.Cards[i].Value;
                        _cardTitles[i].Text = _current.Cards[i].Label;
                    }
                    else
                    {
                        _cardValues[i].Text = "—";
                        _cardTitles[i].Text = "";
                    }
                }

                _grid.Columns.Clear();
                _grid.ScrollBars = ScrollBars.Both;
                _grid.ShowCellToolTips = true;
                _grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCells;
                foreach (var c in _current.Columns)
                {
                    int idx = _grid.Columns.Add(c.Key, c.Header);
                    var col = _grid.Columns[idx];
                    if (c.Key is "items" or "details" or "notes")
                    {
                        col.MinimumWidth = 230;
                        col.FillWeight = 220f;
                        col.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
                        col.DefaultCellStyle.Padding = new Padding(4, 4, 4, 4);
                    }
                    else if (c.Key is "cls" or "tax" or "act" or "by" or "cby" or "rby" or "sup" or "cust" or "party")
                    {
                        col.MinimumWidth = 135;
                        col.FillWeight = 125f;
                    }
                    else
                    {
                        col.MinimumWidth = 95;
                        col.FillWeight = 90f;
                    }
                }

                var rows = _current.Rows.Select(r =>
                    _current.Columns.Select(c => (object)(r.TryGetValue(c.Key, out var v) ? v : "")).ToArray()
                ).ToList();
                _pager.SetRows(rows);
                _chartPanel.Invalidate();

                if (_current.Rows.Count == 0) ShowEmpty("No records match the selected report criteria.");
                else HideState();
            }
            catch (Exception ex) { ShowError("Unable to generate report: " + ex.Message, LoadAsync); }
        }

        private string DateRangeLabel => $"{_dtFrom.Value:yyyy-MM-dd} to {_dtTo.Value:yyyy-MM-dd}";

        private void OnExportPdf(object? sender, EventArgs e)
        {
            if (_current == null) return;
            using var sfd = new SaveFileDialog { Filter = "PDF Files (*.pdf)|*.pdf", FileName = $"{_current.Title.Replace(" ", "_")}_{DateTime.Now:yyyyMMdd}.pdf" };
            if (sfd.ShowDialog(this) != DialogResult.OK) return;
            ReportExport.ExportPdf(sfd.FileName, _current, DateRangeLabel);
            Dialogs.Info(this, "PDF report exported successfully.");
        }

        private void OnExportExcel(object? sender, EventArgs e)
        {
            if (_current == null) return;
            using var sfd = new SaveFileDialog { Filter = "Excel CSV (*.csv)|*.csv", FileName = $"{_current.Title.Replace(" ", "_")}_{DateTime.Now:yyyyMMdd}.csv" };
            if (sfd.ShowDialog(this) != DialogResult.OK) return;
            ReportExport.ExportCsv(sfd.FileName, _current);
            Dialogs.Info(this, "Excel CSV report exported successfully.");
        }

        private void OnPrint(object? sender, EventArgs e)
        {
            if (_current != null)
                ReportExport.PrintReport(this, _current, DateRangeLabel);
        }

        private void DrawChart(object? sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int w = _chartPanel.ClientSize.Width, h = _chartPanel.ClientSize.Height;
            if (_current == null || _current.Chart.Count == 0 || w < 100 || h < 60) return;

            int left = 64, right = 18, top = 10, bottom = 26;
            int plotW = w - left - right, plotH = h - top - bottom;
            decimal max = _current.Chart.Max(x => x.Value);
            if (max <= 0) max = 100;

            using var gridPen = new Pen(Theme.Border, 1);
            using var lblBrush = new SolidBrush(Theme.Muted);
            using var barBrush = new SolidBrush(Theme.Gold);
            using var lblFont = Theme.Font(8);

            for (int i = 0; i <= 2; i++)
            {
                int y = top + i * plotH / 2;
                g.DrawLine(gridPen, left, y, w - right, y);
                decimal v = max * (2 - i) / 2m;
                g.DrawString(v >= 1000 ? $"{v / 1000m:0.#}k" : $"{v:0.#}", lblFont, lblBrush, 4, y - 7);
            }

            int n = _current.Chart.Count;
            float slot = (float)plotW / n;
            float bw = Math.Max(10, Math.Min(38, slot * 0.55f));
            for (int i = 0; i < n; i++)
            {
                var b = _current.Chart[i];
                float bh = (float)(b.Value / max) * plotH;
                float x = left + i * slot + (slot - bw) / 2f;
                if (bh > 0) g.FillRectangle(barBrush, x, top + plotH - bh, bw, bh);

                string lbl = b.Label.Length > 10 ? b.Label[..9] + "…" : b.Label;
                g.DrawString(lbl, lblFont, lblBrush, x, top + plotH + 6);
            }
        }
    }
}

 