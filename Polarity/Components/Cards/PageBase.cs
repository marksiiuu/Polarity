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
        private readonly FlowLayoutPanel _actions;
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
            var header = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 2,
                RowCount = 1,
                Margin = new Padding(0, 0, 0, 16),
                BackColor = Theme.Navy
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            var titles = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                AutoSize = true,
                WrapContents = false,
                Margin = Padding.Empty,
                BackColor = Theme.Navy
            };
            TitleLabel = UiKit.Label(title, 20, Theme.Text, true);
            DescriptionLabel = UiKit.Label(description, 10, Theme.Muted);
            DescriptionLabel.Margin = new Padding(2, 2, 0, 0);
            titles.Controls.Add(TitleLabel);
            titles.Controls.Add(DescriptionLabel);

            _actions = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.RightToLeft,
                AutoSize = true,
                WrapContents = false,
                Anchor = AnchorStyles.Right | AnchorStyles.Top,
                Margin = new Padding(0, 6, 0, 0),
                BackColor = Theme.Navy
            };

            header.Controls.Add(titles, 0, 0);
            header.Controls.Add(_actions, 1, 0);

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

            _root.Controls.Add(header, 0, 0);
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
            foreach (var b in buttons) _actions.Controls.Add(b);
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

