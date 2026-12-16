using System.Drawing;
using System.Windows.Forms;

namespace Polarity.Ui
{
    /// <summary>
    /// Standard module layout used by every page:
    ///   1. Title + description         (left)  | primary actions (right)
    ///   2. Summary cards (optional)
    ///   3. Search &amp; filters (optional)
    ///   4. Main content (fills remaining space)
    ///   5. Footer / pagination (optional)
    /// Also provides loading, empty and error states for the content area.
    /// </summary>
    [System.ComponentModel.DesignerCategory("Code")]
    public class PageBase : UserControl
    {
        private readonly TableLayoutPanel _root;
        private readonly TableLayoutPanel _header;
        private readonly FlowLayoutPanel _titles;
        private readonly FlowLayoutPanel _actions;
        private readonly int _idealTitleWidth;
        private bool _syncingHeader;
        private readonly TableLayoutPanel _cards;
        private readonly FlowLayoutPanel _filters;
        private readonly Panel _content;
        private readonly Panel _footer;
        private readonly Label _state;
        private readonly Button _retry;
        private Func<Task>? _retryAction;

        protected Label TitleLabel { get; }
        protected Label DescriptionLabel { get; }

        public PageBase(string title, string description)
        {
            Dock = DockStyle.Fill;
            BackColor = Theme.Navy;
            ForeColor = Theme.Text;
            Font = Theme.Body;
            DoubleBuffered = true;

            _root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 5,
                Padding = Theme.PagePadding,
                BackColor = Theme.Navy
            };
            _root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            _root.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // header
            _root.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // cards
            _root.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // filters
            _root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));      // content
            _root.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // footer

            // 1. Header
            _header = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 2,
                RowCount = 2,
                Margin = new Padding(0, 0, 0, 16),
                BackColor = Theme.Navy
            };
            _header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            _header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _header.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _header.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            _titles = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                AutoSize = true,
                WrapContents = false,
                Margin = Padding.Empty,
                BackColor = Theme.Navy
            };
            TitleLabel = UiKit.Label(title, 20, Theme.Text, true);
            TitleLabel.UseMnemonic = false;
            DescriptionLabel = UiKit.Label(description, 10, Theme.Muted);
            DescriptionLabel.UseMnemonic = false;
            DescriptionLabel.Margin = new Padding(2, 2, 0, 0);
            _titles.Controls.Add(TitleLabel);
            _titles.Controls.Add(DescriptionLabel);
            int measuredTitle = TextRenderer.MeasureText(title, TitleLabel.Font).Width;
            int measuredDesc = Math.Min(480, TextRenderer.MeasureText(description, DescriptionLabel.Font).Width);
            _idealTitleWidth = Math.Max(measuredTitle, measuredDesc) + 32;

            _actions = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                AutoSize = true,
                WrapContents = false,
                Anchor = AnchorStyles.Right | AnchorStyles.Top,
                Margin = new Padding(0, 6, 0, 0),
                BackColor = Theme.Navy
            };

            _header.Controls.Add(_titles, 0, 0);
            _header.Controls.Add(_actions, 1, 0);
            SizeChanged += (_, _) => SyncHeaderLayout();
            HandleCreated += (_, _) => BeginInvoke(SyncHeaderLayout);
            VisibleChanged += (_, _) => { if (Visible) SyncHeaderLayout(); };

            // 2. Cards
            _cards = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 100,
                RowCount = 1,
                Margin = new Padding(0, 0, 0, 16),
                Visible = false,
                BackColor = Theme.Navy
            };
            _cards.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            // 3. Filters
            _filters = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                WrapContents = true,
                Margin = new Padding(0, 0, 0, 12),
                Visible = false,
                BackColor = Theme.Navy
            };

            // 4. Content
            _content = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Theme.Navy };

            _state = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Theme.Muted,
                Font = Theme.Font(11),
                BackColor = Theme.Card,
                Visible = false
            };
            _retry = UiKit.Button("Retry", ButtonKind.Secondary, 110);
            _retry.Visible = false;
            _retry.Anchor = AnchorStyles.None;
            _retry.Click += async (_, _) =>
            {
                if (_retryAction == null) return;
                try { await _retryAction(); }
                catch (Exception ex) { ShowError("Unable to complete action: " + ex.Message, _retryAction); }
            };
            _content.Controls.Add(_retry);
            _content.Controls.Add(_state);
            _content.Resize += (_, _) => _retry.Location = new Point(
                (_content.Width - _retry.Width) / 2, _content.Height / 2 + 30);

            // 5. Footer
            _footer = new Panel { Dock = DockStyle.Top, Height = 44, Visible = false, Margin = Padding.Empty, BackColor = Theme.Navy };

            _root.Controls.Add(_header, 0, 0);
            _root.Controls.Add(_cards, 0, 1);
            _root.Controls.Add(_filters, 0, 2);
            _root.Controls.Add(_content, 0, 3);
            _root.Controls.Add(_footer, 0, 4);
            Controls.Add(_root);
        }

        /// <summary>Called by the shell after the page is displayed.</summary>
        public virtual Task LoadAsync() => Task.CompletedTask;

        // ---------------- layout helpers ----------------

        /// <summary>Adds buttons to the header, right-aligned. First = right-most.</summary>
        protected void AddActions(params Control[] buttons)
        {
            foreach (var b in buttons)
            {
                b.SizeChanged += (_, _) => SyncHeaderLayout();
                b.VisibleChanged += (_, _) => SyncHeaderLayout();
                _actions.Controls.Add(b);
            }
            SyncHeaderLayout();
        }

        private void SyncHeaderLayout()
        {
            if (_syncingHeader) return;
            int w = ClientSize.Width > 0
                ? ClientSize.Width - Theme.PagePadding.Horizontal
                : _header.ClientSize.Width;
            if (w <= 120) return;

            _syncingHeader = true;
            SuspendLayout();
            _header.SuspendLayout();
            try
            {
                int buttonsWidth = 0;
                foreach (Control c in _actions.Controls)
                {
                    if (!c.Visible) continue;
                    buttonsWidth += Math.Max(c.Width, c.PreferredSize.Width) + c.Margin.Horizontal;
                }
                int scaledIdeal = DeviceDpi > 0 ? (int)Math.Ceiling(_idealTitleWidth * (DeviceDpi / 96f)) : _idealTitleWidth;
                int titleWidth = Math.Max(scaledIdeal, TitleLabel.PreferredWidth + 24);
                bool stackActionsBelow = buttonsWidth > 0 && buttonsWidth + titleWidth + 16 > w;

                if (stackActionsBelow)
                {
                    DescriptionLabel.MaximumSize = new Size(Math.Max(280, w - 12), 0);
                    _header.SetColumnSpan(_titles, 2);
                    _header.SetCellPosition(_actions, new TableLayoutPanelCellPosition(0, 1));
                    _header.SetColumnSpan(_actions, 2);
                    _actions.Dock = DockStyle.Top;
                    _actions.WrapContents = true;
                    _actions.MinimumSize = new Size(w, 42);
                    _actions.MaximumSize = new Size(w, 0);
                    _actions.Margin = new Padding(0, 10, 0, 0);
                }
                else
                {
                    int descMax = Math.Max(240, w - buttonsWidth - 28);
                    DescriptionLabel.MaximumSize = new Size(descMax, 0);
                    _header.SetColumnSpan(_titles, 1);
                    _header.SetColumnSpan(_actions, 1);
                    _header.SetCellPosition(_actions, new TableLayoutPanelCellPosition(1, 0));
                    _actions.Dock = DockStyle.None;
                    _actions.Anchor = AnchorStyles.Right | AnchorStyles.Top;
                    _actions.WrapContents = false;
                    _actions.MinimumSize = Size.Empty;
                    _actions.MaximumSize = Size.Empty;
                    _actions.Margin = new Padding(0, 6, 0, 0);
                }
            }
            finally
            {
                _header.ResumeLayout(true);
                ResumeLayout(true);
                _syncingHeader = false;
            }
        }

        protected void SetCards(params Panel[] cards)
        {
            _cards.Controls.Clear();
            _cards.ColumnStyles.Clear();
            _cards.ColumnCount = cards.Length;
            for (int i = 0; i < cards.Length; i++)
            {
                _cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / cards.Length));
                cards[i].Margin = new Padding(0, 0, i == cards.Length - 1 ? 0 : 14, 0);
                _cards.Controls.Add(cards[i], i, 0);
            }
            _cards.Visible = cards.Length > 0;
        }

        protected void AddFilters(params Control[] controls)
        {
            foreach (var c in controls)
            {
                c.Margin = new Padding(0, 0, 10, 0);
                _filters.Controls.Add(c);
            }
            _filters.Visible = true;
        }

        protected void SetContent(Control control)
        {
            control.Dock = DockStyle.Fill;
            _content.Controls.Add(control);
            control.SendToBack();
            HideState();
        }

        protected void SetFooter(Control control)
        {
            _footer.Controls.Clear();
            control.Dock = DockStyle.Fill;
            _footer.Controls.Add(control);
            _footer.Visible = true;
        }

        // ---------------- states ----------------

        protected void ShowLoading(string message = "Loading…") => ShowState(message, Theme.Muted, null);

        protected void ShowEmpty(string message) => ShowState("∅\n\n" + message, Theme.Muted, null);

        protected void ShowError(string message, Func<Task>? retry = null) =>
            ShowState("⚠  " + message, Theme.Danger, retry);

        protected void HideState()
        {
            _state.Visible = false;
            _retry.Visible = false;
        }

        private void ShowState(string text, Color color, Func<Task>? retry)
        {
            _state.Text = text;
            _state.ForeColor = color;
            _state.Visible = true;
            _state.BringToFront();
            _retryAction = retry;
            _retry.Visible = retry != null;
            if (retry != null) _retry.BringToFront();
        }
    }
}

