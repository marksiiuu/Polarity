using System.Drawing;
using System.Windows.Forms;

namespace Polarity.Ui
{
    /// <summary>
    /// Client-side pagination for a DataGridView. Give it the full row set
    /// (already filtered) and it renders one page at a time.
    /// </summary>
    public class GridPager : Panel
    {
        private readonly DataGridView _grid;
        private readonly Label _info;
        private readonly Button _prev;
        private readonly Button _next;
        private List<object[]> _rows = new();
        private List<object?> _tags = new();
        private int _page;

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public int PageSize { get; set; } = 25;

        public GridPager(DataGridView grid)
        {
            _grid = grid;
            BackColor = Theme.Navy;
            Height = 46;

            _info = UiKit.Label("", 9, Theme.Muted);
            _info.Location = new Point(0, 14);

            _prev = CreatePagerButton("‹  Previous", (_, _) => Go(_page - 1));
            _next = CreatePagerButton("Next  ›", (_, _) => Go(_page + 1));
            _prev.Anchor = _next.Anchor = AnchorStyles.Right | AnchorStyles.Top;

            Controls.Add(_info);
            Controls.Add(_prev);
            Controls.Add(_next);
            void PositionPagerButtons()
            {
                _next.Location = new Point(Width - _next.Width, 4);
                _prev.Location = new Point(_next.Left - _prev.Width - 10, 4);
            }
            Resize += (_, _) => PositionPagerButtons();
            HandleCreated += (_, _) => PositionPagerButtons();
            _prev.SizeChanged += (_, _) => PositionPagerButtons();
            _next.SizeChanged += (_, _) => PositionPagerButtons();
            PositionPagerButtons();
        }

        private static Button CreatePagerButton(string text, EventHandler onClick)
        {
            var btn = new Button
            {
                Text = text,
                Width = 118,
                Height = 36,
                FlatStyle = FlatStyle.Flat,
                Font = Theme.BodyBold,
                ForeColor = Color.White,
                BackColor = Theme.Card,
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false
            };
            UiKit.AttachButtonAutoFit(btn, 118);
            btn.FlatAppearance.BorderColor = Theme.Border;
            btn.FlatAppearance.BorderSize = 1;
            btn.FlatAppearance.MouseOverBackColor = Theme.Hover;
            btn.FlatAppearance.MouseDownBackColor = Theme.GoldDark;
            btn.Click += onClick;

            // Ensure disabled state still renders readable white/light-silver text instead of dark system gray
            btn.Paint += (s, e) =>
            {
                if (s is not Button b || b.Enabled) return;
                using var bg = new SolidBrush(Color.FromArgb(14, 26, 44));
                e.Graphics.FillRectangle(bg, b.ClientRectangle);
                using var pen = new Pen(Color.FromArgb(30, 44, 64), 1);
                e.Graphics.DrawRectangle(pen, 0, 0, b.Width - 1, b.Height - 1);
                TextRenderer.DrawText(e.Graphics, b.Text, b.Font, b.ClientRectangle,
                    Color.FromArgb(200, 212, 228),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            };
            return btn;
        }

        /// <summary>Sets rows; tags (optional) are attached to DataGridViewRow.Tag.</summary>
        public void SetRows(List<object[]> rows, List<object?>? tags = null)
        {
            _rows = rows;
            _tags = tags ?? rows.Select(_ => (object?)null).ToList();
            Go(0);
        }

        private int PageCount => Math.Max(1, (int)Math.Ceiling(_rows.Count / (double)PageSize));

        private void Go(int page)
        {
            _page = Math.Clamp(page, 0, PageCount - 1);
            _grid.SuspendLayout();
            _grid.Rows.Clear();
            int start = _page * PageSize;
            for (int i = start; i < Math.Min(start + PageSize, _rows.Count); i++)
            {
                int idx = _grid.Rows.Add(_rows[i]);
                _grid.Rows[idx].Tag = _tags[i];
            }
            _grid.ResumeLayout();

            _info.Text = _rows.Count == 0
                ? "No records"
                : $"Showing {start + 1}–{Math.Min(start + PageSize, _rows.Count)} of {_rows.Count}   •   Page {_page + 1} of {PageCount}";
            _prev.Enabled = _page > 0;
            _next.Enabled = _page < PageCount - 1;
            _prev.Invalidate();
            _next.Invalidate();
        }
    }
}
