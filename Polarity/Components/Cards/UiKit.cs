using System.Drawing;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Polarity.Ui
{
    public enum ButtonKind { Primary, Secondary, Danger, Ghost }

    /// <summary>Factory for consistently styled controls.</summary>
    public static class UiKit
    {
        public static Label Label(string text, float size = 10, Color? color = null,
            bool bold = false, bool autoSize = true)
        {
            return new Label
            {
                Text = text,
                AutoSize = autoSize,
                ForeColor = color ?? Theme.Text,
                BackColor = Color.Transparent,
                Font = Theme.Font(size, bold ? FontStyle.Bold : FontStyle.Regular),
                Margin = new Padding(0)
            };
        }

        /// <summary>
        /// Ensures a button expands horizontally to keep its full caption on a single line across DPI/font/text changes.
        /// </summary>
        public static void AttachButtonAutoFit(Button button, int minWidth = 0)
        {
            if (button == null) return;
            button.UseMnemonic = false;

            bool fitting = false;
            int lastAutoWidth = button.Width;
            void Fit(bool allowShrink = false)
            {
                if (fitting || button.IsDisposed || string.IsNullOrEmpty(button.Text)) return;
                if (button.Dock is DockStyle.Fill or DockStyle.Top or DockStyle.Bottom) return;
                fitting = true;
                try
                {
                    int scaledMin = minWidth > 0 && button.IsHandleCreated
                        ? (int)Math.Ceiling(minWidth * (button.DeviceDpi / 96f))
                        : minWidth;

                    int textWidth;
                    if (button.IsHandleCreated)
                    {
                        using var g = button.CreateGraphics();
                        textWidth = TextRenderer.MeasureText(
                            g,
                            button.Text,
                            button.Font,
                            new Size(int.MaxValue, Math.Max(24, button.Height)),
                            TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
                    }
                    else
                    {
                        textWidth = TextRenderer.MeasureText(
                            button.Text,
                            button.Font,
                            new Size(int.MaxValue, Math.Max(24, button.Height)),
                            TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
                    }

                    // Deterministic single-line width (no GetPreferredSize feedback loop on AutoSize=false buttons):
                    // FlatStyle.Flat internal borders/focus inset takes ~12px beyond Padding.Horizontal; +24 guarantees 1-line headroom.
                    int requiredWidth = Math.Max(scaledMin, textWidth + button.Padding.Horizontal + 24);

                    int minH = Math.Min(24, Math.Max(16, button.Height));
                    button.MinimumSize = new Size(requiredWidth, minH);

                    if (button.Width < requiredWidth || (allowShrink && button.Width == lastAutoWidth))
                    {
                        button.Width = requiredWidth;
                    }
                    lastAutoWidth = requiredWidth;
                }
                finally
                {
                    fitting = false;
                }
            }

            button.HandleCreated += (_, _) => Fit();
            button.DpiChangedAfterParent += (_, _) => Fit();
            button.FontChanged += (_, _) => Fit(allowShrink: true);
            button.TextChanged += (_, _) => Fit(allowShrink: true);
            Fit(allowShrink: true);
        }

        public static Button Button(string text, ButtonKind kind = ButtonKind.Primary,
            int width = 0, EventHandler? onClick = null)
        {
            var font = kind == ButtonKind.Primary ? Theme.BodyBold : Theme.Body;
            int minWidth = width > 0 ? width : 110;
            var b = new Button
            {
                Text = text,
                UseMnemonic = false,
                FlatStyle = FlatStyle.Flat,
                Font = font,
                Cursor = Cursors.Hand,
                Height = 38,
                Width = minWidth,
                AutoSize = false,
                MinimumSize = new Size(minWidth, 24),
                Padding = new Padding(10, 0, 10, 0),
                Margin = new Padding(8, 0, 0, 0),
                UseVisualStyleBackColor = false
            };
            AttachButtonAutoFit(b, minWidth);

            switch (kind)
            {
                case ButtonKind.Primary:
                    b.BackColor = Theme.Gold;
                    b.ForeColor = Theme.Navy;
                    b.FlatAppearance.BorderSize = 0;
                    b.FlatAppearance.MouseOverBackColor = Theme.GoldDark;
                    break;
                case ButtonKind.Danger:
                    b.BackColor = Color.FromArgb(70, 30, 38);
                    b.ForeColor = Color.FromArgb(255, 170, 170);
                    b.FlatAppearance.BorderColor = Theme.Danger;
                    b.FlatAppearance.MouseOverBackColor = Color.FromArgb(95, 38, 48);
                    break;
                case ButtonKind.Ghost:
                    b.BackColor = Color.Transparent;
                    b.ForeColor = Theme.Gold;
                    b.FlatAppearance.BorderSize = 0;
                    b.FlatAppearance.MouseOverBackColor = Theme.Hover;
                    break;
                default:
                    b.BackColor = Theme.Card;
                    b.ForeColor = Theme.Text;
                    b.FlatAppearance.BorderColor = Theme.Border;
                    b.FlatAppearance.MouseOverBackColor = Theme.Hover;
                    break;
            }

            if (onClick != null) b.Click += onClick;
            return b;
        }

        public static TextBox TextBox(string placeholder = "", int width = 260)
        {
            return new TextBox
            {
                PlaceholderText = placeholder,
                Font = Theme.Body,
                Width = width,
                BackColor = Theme.Input,
                ForeColor = Theme.Text,
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(0, 0, 10, 0)
            };
        }

        public static TextBox SearchBox(string placeholder, int width = 340) =>
            TextBox("⌕  " + placeholder, width);

        public static TextBox ContactBox(string placeholder = "09XXXXXXXXX (11 digits)", int width = 260)
        {
            var tb = TextBox(placeholder, width);
            tb.MaxLength = 11;
            tb.KeyPress += (_, e) =>
            {
                if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar))
                    e.Handled = true;
            };
            tb.TextChanged += (_, _) =>
            {
                string digits = new(tb.Text.Where(char.IsDigit).Take(11).ToArray());
                if (tb.Text != digits)
                {
                    int pos = Math.Min(tb.SelectionStart, digits.Length);
                    tb.Text = digits;
                    tb.SelectionStart = pos;
                }
            };
            return tb;
        }

        public static bool IsValidContact(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return true;
            string t = value.Trim();
            return t.Length == 11 && t.All(char.IsDigit);
        }

        public static TextBox NameBox(string placeholder = "Full name *", int width = 260)
        {
            var tb = TextBox(placeholder, width);
            tb.KeyPress += (_, e) =>
            {
                if (!char.IsControl(e.KeyChar) && !IsAllowedNameChar(e.KeyChar))
                    e.Handled = true;
            };
            tb.TextChanged += (_, _) =>
            {
                string filtered = new(tb.Text.Where(IsAllowedNameChar).ToArray());
                if (tb.Text != filtered)
                {
                    int pos = Math.Min(tb.SelectionStart, filtered.Length);
                    tb.Text = filtered;
                    tb.SelectionStart = pos;
                }
            };
            return tb;
        }

        private static bool IsAllowedNameChar(char c) =>
            char.IsLetter(c) || c is ' ' or '.' or '-' or '\'';

        public static bool IsValidPersonName(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            string t = value.Trim();
            return t.Any(char.IsLetter) && t.All(IsAllowedNameChar);
        }

        public static Label FilterLabel(string caption, Control target)
        {
            var lbl = Label(caption, 9f, Theme.Muted, true);
            lbl.Margin = new Padding(4, 7, 4, 0);
            lbl.Visible = target.Visible;
            target.VisibleChanged += (_, _) => lbl.Visible = target.Visible;
            return lbl;
        }

        /// <summary>
        /// Ensures a ComboBox dropdown and (outside fixed UiKit.Field wrappers) control width fit its items at the active DPI.
        /// </summary>
        public static void AttachComboAutoFit(ComboBox combo, int minWidth = 0, int maxWidth = 440)
        {
            if (combo == null) return;
            int resolvedMin = minWidth > 0 ? minWidth : combo.Width;
            void Fit()
            {
                if (combo.IsDisposed || combo.Items.Count == 0) return;
                float scale = combo.IsHandleCreated ? combo.DeviceDpi / 96f : 1f;
                int maxItemW = 0;
                using (var g = combo.IsHandleCreated ? combo.CreateGraphics() : null)
                {
                    foreach (var item in combo.Items)
                    {
                        if (item == null) continue;
                        string text = combo.GetItemText(item) ?? string.Empty;
                        if (string.IsNullOrEmpty(text)) continue;
                        int w = g != null
                            ? TextRenderer.MeasureText(g, text, combo.Font, new Size(int.MaxValue, combo.Height), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width
                            : TextRenderer.MeasureText(text, combo.Font, new Size(int.MaxValue, combo.Height), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
                        if (w > maxItemW) maxItemW = w;
                    }
                }
                int neededDropdown = maxItemW + 30;
                if (combo.DropDownWidth < neededDropdown)
                    combo.DropDownWidth = neededDropdown;

                if (combo.Parent?.Tag as string == "UiKitField") return;
                if (combo.Dock is DockStyle.Fill or DockStyle.Top or DockStyle.Bottom) return;

                int scaledMin = (int)Math.Ceiling(resolvedMin * scale);
                int scaledMax = (int)Math.Ceiling(maxWidth * scale);
                int targetW = Math.Min(scaledMax, Math.Max(scaledMin, maxItemW + 36));
                if (combo.Width < targetW)
                    combo.Width = targetW;
            }
            combo.HandleCreated += (_, _) => Fit();
            combo.DpiChangedAfterParent += (_, _) => Fit();
            Fit();
        }

        /// <summary>
        /// Ensures a DateTimePicker outside fixed UiKit.Field wrappers widens cleanly for its date format at scaled DPIs.
        /// </summary>
        public static void AttachDatePickerAutoFit(DateTimePicker dt, int minWidth = 0)
        {
            if (dt == null) return;
            int resolvedMin = minWidth > 0 ? minWidth : dt.Width;
            void Fit()
            {
                if (dt.IsDisposed) return;
                if (dt.Parent?.Tag as string == "UiKitField") return;
                if (dt.Dock is DockStyle.Fill or DockStyle.Top or DockStyle.Bottom) return;
                float scale = dt.IsHandleCreated ? dt.DeviceDpi / 96f : 1f;
                string sample = dt.Format == DateTimePickerFormat.Custom && !string.IsNullOrEmpty(dt.CustomFormat) && dt.CustomFormat.Contains("MMMM")
                    ? "September 2026"
                    : dt.Format == DateTimePickerFormat.Long
                        ? "Wednesday, September 30, 2026"
                        : "12/30/2026";
                int textW;
                if (dt.IsHandleCreated)
                {
                    using var g = dt.CreateGraphics();
                    textW = TextRenderer.MeasureText(g, sample, dt.Font, new Size(int.MaxValue, dt.Height), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
                }
                else
                {
                    textW = TextRenderer.MeasureText(sample, dt.Font, new Size(int.MaxValue, dt.Height), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
                }
                int iconAllowance = dt.ShowUpDown ? 40 : 44;
                int targetW = Math.Max((int)Math.Ceiling(resolvedMin * scale), textW + iconAllowance);
                if (dt.Width < targetW)
                    dt.Width = targetW;
            }
            dt.HandleCreated += (_, _) => Fit();
            dt.DpiChangedAfterParent += (_, _) => Fit();
            dt.FormatChanged += (_, _) => Fit();
            Fit();
        }

        public static ComboBox Combo(int width = 180)
        {
            var c = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = Theme.Body,
                Width = width,
                BackColor = Theme.Input,
                ForeColor = Theme.Text,
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(0, 0, 10, 0)
            };
            AttachComboAutoFit(c, width);
            return c;
        }

        public static NumericUpDown Number(decimal min = 0, decimal max = 100_000_000m,
            int decimals = 2, int width = 160, decimal? defaultValue = null)
        {
            var n = new NumericUpDown
            {
                Minimum = min,
                Maximum = max,
                DecimalPlaces = decimals,
                ThousandsSeparator = true,
                Font = Theme.Body,
                Width = width,
                BackColor = Theme.Input,
                ForeColor = Theme.Text,
                BorderStyle = BorderStyle.FixedSingle,
                Margin = new Padding(0, 0, 10, 0)
            };
            if (defaultValue.HasValue)
                n.Value = Math.Clamp(defaultValue.Value, min, max);
            EnableEasyEdit(n);
            return n;
        }

        public static void EnableEasyEdit(NumericUpDown n)
        {
            bool selectOnMouseUp = false;
            n.Enter += (_, _) =>
            {
                n.Select(0, n.Text.Length);
                selectOnMouseUp = Control.MouseButtons == MouseButtons.Left;
            };
            n.MouseUp += (_, _) =>
            {
                if (!selectOnMouseUp) return;
                selectOnMouseUp = false;
                n.Select(0, n.Text.Length);
            };
        }

        /// <summary>
        /// Ensures a NumericUpDown has valid non-empty text committed before reading <see cref="NumericUpDown.Value"/>.
        /// Traps blank or unparseable user edits instead of silently reusing an old cached number.
        /// </summary>
        public static bool TryCommitNumber(NumericUpDown n, string fieldName, out decimal value, IWin32Window? owner = null)
        {
            string raw = (n.Text ?? "").Replace(",", "").Trim();
            if (string.IsNullOrWhiteSpace(raw))
            {
                Dialogs.Warn(owner ?? n.FindForm(), $"{fieldName} cannot be empty. Enter a number between {n.Minimum:0.##} and {n.Maximum:0.##}.");
                n.Focus();
                value = 0m;
                return false;
            }
            if (!decimal.TryParse(raw, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.CurrentCulture, out decimal parsed)
                && !decimal.TryParse(raw, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out parsed))
            {
                Dialogs.Warn(owner ?? n.FindForm(), $"{fieldName} must be a valid number.");
                n.Focus();
                value = 0m;
                return false;
            }
            if (parsed < n.Minimum || parsed > n.Maximum)
            {
                Dialogs.Warn(owner ?? n.FindForm(), $"{fieldName} must be between {n.Minimum:0.##} and {n.Maximum:0.##}.");
                n.Focus();
                value = 0m;
                return false;
            }
            n.Value = parsed;
            value = n.Value;
            return true;
        }

        public static DateTimePicker DatePicker(int width = 140)
        {
            var dt = new DateTimePicker
            {
                Format = DateTimePickerFormat.Short,
                Font = Theme.Body,
                Width = width,
                CalendarMonthBackground = Theme.Input,
                Margin = new Padding(0, 0, 10, 0)
            };
            AttachDatePickerAutoFit(dt, width);
            return dt;
        }

        /// <summary>Dark themed, read-only, full-row-select grid that fills its parent.</summary>
        public static DataGridView Grid()
        {
            var g = new DataGridView
            {
                Dock = DockStyle.Fill,
                BackgroundColor = Theme.Card,
                ForeColor = Theme.Text,
                GridColor = Theme.Border,
                BorderStyle = BorderStyle.None,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                ReadOnly = true,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                RowHeadersVisible = false,
                EnableHeadersVisualStyles = false,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                ColumnHeadersHeight = 40,
                Font = Theme.Body
            };
            g.RowTemplate.Height = 36;

            g.ColumnHeadersDefaultCellStyle.BackColor = Theme.Hover;
            g.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Muted;
            g.ColumnHeadersDefaultCellStyle.SelectionBackColor = Theme.Hover;
            g.ColumnHeadersDefaultCellStyle.Font = Theme.Font(9, FontStyle.Bold);
            g.ColumnHeadersDefaultCellStyle.Padding = new Padding(8, 0, 0, 0);

            g.DefaultCellStyle.BackColor = Theme.Card;
            g.DefaultCellStyle.ForeColor = Theme.Text;
            g.DefaultCellStyle.SelectionBackColor = Color.FromArgb(52, 66, 84);
            g.DefaultCellStyle.SelectionForeColor = Theme.Gold;
            g.DefaultCellStyle.Padding = new Padding(8, 0, 0, 0);
            g.AlternatingRowsDefaultCellStyle.BackColor = Theme.CardAlt;

            g.Paint += (_, e) => PaintGroupedActionHeaders(g, e.Graphics);
            return g;
        }

        private static void PaintGroupedActionHeaders(DataGridView g, Graphics gfx)
        {
            if (!g.ColumnHeadersVisible || g.Columns.Count == 0) return;

            var orderedCols = g.Columns.Cast<DataGridViewColumn>()
                .Where(c => c.Visible)
                .OrderBy(c => c.DisplayIndex)
                .ToList();

            int i = 0;
            using var bg = new SolidBrush(Theme.Hover);
            using var fg = new SolidBrush(Theme.Muted);
            using var border = new Pen(Theme.Border, 1);
            using var headerFont = Theme.Font(9, FontStyle.Bold);
            using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

            while (i < orderedCols.Count)
            {
                if (orderedCols[i] is not DataGridViewButtonColumn)
                {
                    i++;
                    continue;
                }

                int j = i;
                while (j + 1 < orderedCols.Count && orderedCols[j + 1] is DataGridViewButtonColumn)
                    j++;

                int minLeft = int.MaxValue;
                int maxRight = int.MinValue;
                for (int k = i; k <= j; k++)
                {
                    var rect = g.GetCellDisplayRectangle(orderedCols[k].Index, -1, true);
                    if (rect.Width > 0)
                    {
                        minLeft = Math.Min(minLeft, rect.Left);
                        maxRight = Math.Max(maxRight, rect.Right);
                    }
                }

                if (minLeft < maxRight)
                {
                    var span = new Rectangle(minLeft, 0, maxRight - minLeft, g.ColumnHeadersHeight);
                    gfx.FillRectangle(bg, span);
                    gfx.DrawLine(border, span.Left, span.Bottom - 1, span.Right, span.Bottom - 1);
                    gfx.DrawString("Actions", headerFont, fg, span, fmt);
                }

                i = j + 1;
            }
        }

        public static DataGridViewButtonColumn GridButton(string name, string text, int width = 90)
        {
            var col = new DataGridViewButtonColumn
            {
                Name = name,
                HeaderText = "Actions",
                Text = text,
                UseColumnTextForButtonValue = !string.IsNullOrEmpty(text),
                FlatStyle = FlatStyle.Flat,
                AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                Width = width,
                MinimumWidth = width,
                Resizable = DataGridViewTriState.False
            };
            col.DefaultCellStyle.ForeColor = Theme.Gold;
            col.DefaultCellStyle.BackColor = Theme.Card;
            col.DefaultCellStyle.SelectionForeColor = Theme.Gold;
            col.DefaultCellStyle.SelectionBackColor = Theme.Hover;
            col.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            col.DefaultCellStyle.Padding = new Padding(4, 4, 4, 4);
            return col;
        }

        /// <summary>Colors the cell of the given column by status text.</summary>
        public static void ColorStatusColumn(DataGridView grid, string column)
        {
            grid.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || grid.Columns[e.ColumnIndex].Name != column) return;
                var color = Theme.StatusColor(e.Value?.ToString());
                e.CellStyle!.ForeColor = color;
                e.CellStyle.SelectionForeColor = color;
            };
        }

        /// <summary>Summary card with a title, big value and optional caption.</summary>
        public static Panel SummaryCard(string title, out Label value, out Label caption,
            Color? accent = null)
        {
            var card = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Card,
                Margin = new Padding(0, 0, 14, 0),
                Padding = new Padding(16, 12, 16, 10),
                Height = 100
            };

            var bar = new Panel { Dock = DockStyle.Left, Width = 3, BackColor = accent ?? Theme.Gold };
            var t = Label(title, 9, Theme.Muted);
            t.UseMnemonic = false;
            t.AutoEllipsis = true;
            t.Location = new Point(18, 12);
            value = Label("—", 18, Theme.Text, true);
            value.UseMnemonic = false;
            value.AutoEllipsis = true;
            value.Location = new Point(16, 34);
            caption = Label("", 8.5f, Theme.Muted);
            caption.UseMnemonic = false;
            caption.AutoEllipsis = true;
            caption.Location = new Point(18, 72);

            var vLbl = value;
            var cLbl = caption;
            void SyncCardWidths()
            {
                int maxW = Math.Max(60, card.ClientSize.Width - 26);
                t.MaximumSize = new Size(maxW, 22);
                vLbl.MaximumSize = new Size(maxW, 36);
                cLbl.MaximumSize = new Size(maxW, 24);
            }
            card.SizeChanged += (_, _) => SyncCardWidths();
            card.HandleCreated += (_, _) => SyncCardWidths();

            card.Controls.Add(t);
            card.Controls.Add(value);
            card.Controls.Add(caption);
            card.Controls.Add(bar);
            return card;
        }

        /// <summary>Card container with a header, used for dashboard panels and side panels.</summary>
        public static Panel Section(string title, string? subtitle, out Panel body)
        {
            var section = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Theme.Card,
                Padding = new Padding(16, 12, 16, 12),
                Margin = new Padding(0, 0, 14, 14)
            };

            body = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Card };

            var header = new Panel { Dock = DockStyle.Top, Height = subtitle == null ? 32 : 50, BackColor = Theme.Card };
            var t = Label(title, 12, Theme.Text, true);
            t.UseMnemonic = false;
            t.Location = new Point(0, 0);
            header.Controls.Add(t);
            if (subtitle != null)
            {
                var st = Label(subtitle, 9, Theme.Muted);
                st.UseMnemonic = false;
                st.Location = new Point(1, 26);
                header.Controls.Add(st);
            }

            section.Controls.Add(body);
            section.Controls.Add(header);
            return section;
        }

        /// <summary>Labelled field (label above input) for forms.</summary>
        public static Panel Field(string label, Control input, int width = 300)
        {
            var l = Label(label, 9, Theme.Muted);
            l.UseMnemonic = false;
            l.MaximumSize = new Size(width, 0);
            l.Location = new Point(0, 0);

            // Measure wrapped/multi-line label height so it never overlaps the input below at any DPI
            int labelHeight = Math.Max(18, l.GetPreferredSize(new Size(width, 0)).Height);
            int inputTop = labelHeight + 6;
            input.Location = new Point(0, inputTop);
            input.Width = width;
            input.Margin = Padding.Empty;

            int panelHeight = Math.Max(64, inputTop + input.Height + 6);
            var p = new Panel { Width = width, Height = panelHeight, Margin = new Padding(0, 0, 18, 8), BackColor = Color.Transparent, Tag = "UiKitField" };
            p.Controls.Add(l);
            p.Controls.Add(input);
            return p;
        }

        /// <summary>Dark-themed owner-painted TabControl that blends seamlessly with Theme.Navy and Theme.Card without Win32 white chrome.</summary>
        public static TabControl Tabs(int minItemWidth = 170, int itemHeight = 36)
        {
            var tabs = new DarkTabControl(minItemWidth, itemHeight)
            {
                Dock = DockStyle.Fill,
                Font = Theme.BodyBold
            };
            return tabs;
        }

        private sealed class DarkTabControl : TabControl
        {
            private readonly int _minItemWidth;
            private readonly int _itemHeight;

            public DarkTabControl(int minItemWidth, int itemHeight)
            {
                _minItemWidth = minItemWidth;
                _itemHeight = itemHeight;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.DoubleBuffer | ControlStyles.ResizeRedraw, true);
                DrawMode = TabDrawMode.OwnerDrawFixed;
                SizeMode = TabSizeMode.Fixed;
                Appearance = TabAppearance.Normal;
                Padding = new Point(14, 5);
                ItemSize = new Size(minItemWidth, itemHeight);
                BackColor = Theme.Navy;
                HandleCreated += (_, _) => FitTabSizes();
                DpiChangedAfterParent += (_, _) => FitTabSizes();
                ControlAdded += (_, _) => FitTabSizes();
            }

            public void FitTabSizes()
            {
                if (IsDisposed || TabPages.Count == 0) return;
                float scale = IsHandleCreated ? DeviceDpi / 96f : 1f;
                int maxW = (int)Math.Ceiling(_minItemWidth * scale);
                using var g = IsHandleCreated ? CreateGraphics() : null;
                foreach (TabPage tp in TabPages)
                {
                    int w = (g != null
                        ? TextRenderer.MeasureText(g, tp.Text, Font, new Size(int.MaxValue, _itemHeight), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width
                        : TextRenderer.MeasureText(tp.Text, Font, new Size(int.MaxValue, _itemHeight), TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width) + 32;
                    if (w > maxW) maxW = w;
                }
                int h = Math.Max(34, (int)Math.Ceiling(_itemHeight * scale));
                if (ItemSize.Width != maxW || ItemSize.Height != h)
                    ItemSize = new Size(maxW, h);
            }

            protected override void OnPaintBackground(PaintEventArgs pevent)
            {
                using var bg = new SolidBrush(Theme.Navy);
                pevent.Graphics.FillRectangle(bg, ClientRectangle);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                using var bg = new SolidBrush(Theme.Navy);
                g.FillRectangle(bg, ClientRectangle);

                using var borderPen = new Pen(Theme.Border, 1);
                int dividerY = TabCount > 0 ? GetTabRect(0).Bottom : ItemSize.Height;
                g.DrawLine(borderPen, 0, dividerY, Width, dividerY);

                for (int i = 0; i < TabCount; i++)
                {
                    bool sel = i == SelectedIndex;
                    var rect = GetTabRect(i);
                    var tabRect = new Rectangle(rect.X, rect.Y, Math.Max(1, rect.Width - 2), rect.Height);
                    using var tabBg = new SolidBrush(sel ? Theme.Gold : Theme.Card);
                    g.FillRectangle(tabBg, tabRect);
                    g.DrawRectangle(borderPen, tabRect.X, tabRect.Y, tabRect.Width - 1, tabRect.Height - 1);
                    TextRenderer.DrawText(
                        g,
                        TabPages[i].Text,
                        Font,
                        tabRect,
                        sel ? Theme.Navy : Theme.Text,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                }
            }
        }

        private static readonly Dictionary<string, string> AuditKeyLabels = new(StringComparer.OrdinalIgnoreCase)
        {
            ["ModuleKey"] = "Module",
            ["IsEnabled"] = "Enabled",
            ["IsActive"] = "Active",
            ["CompanyIsActive"] = "Company Active",
            ["CompanyId"] = "Company ID",
            ["BranchId"] = "Branch ID",
            ["PoNumber"] = "PO Number",
            ["PrNumber"] = "PR Number",
            ["TinNumber"] = "TIN",
            ["MaxUsers"] = "Max Users",
            ["ModuleCount"] = "Modules Enabled",
            ["tablesSynced"] = "Tables Synced",
            ["rowsCopied"] = "Rows Copied"
        };

        /// <summary>
        /// Converts a stored JSON audit snapshot into clean, human-readable Key: Value text.
        /// Gracefully handles null/empty markers, plain text, nested values, and truncated JSON.
        /// </summary>
        public static string FormatAuditValues(string? raw, bool multiLine = true)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "—";
            string trimmed = raw.Trim();
            if (trimmed is "—" or "{}" or "[]" or "null") return "—";

            string sep = multiLine ? Environment.NewLine : " • ";

            try
            {
                using var doc = JsonDocument.Parse(trimmed);
                var root = doc.RootElement;
                if (root.ValueKind == JsonValueKind.Object)
                {
                    var lines = new List<string>();
                    foreach (var prop in root.EnumerateObject())
                        lines.Add($"{FormatAuditKey(prop.Name)}: {FormatJsonElement(prop.Value)}");
                    return lines.Count == 0 ? "—" : string.Join(sep, lines);
                }
                if (root.ValueKind == JsonValueKind.Array)
                {
                    var items = root.EnumerateArray().Select(FormatJsonElement).ToList();
                    return items.Count == 0 ? "—" : string.Join(multiLine ? Environment.NewLine : ", ", items);
                }
                return FormatJsonElement(root);
            }
            catch (JsonException)
            {
                if (trimmed.StartsWith('{'))
                {
                    var matches = Regex.Matches(
                        trimmed,
                        "\"(?<k>[^\"\\\\]+)\"\\s*:\\s*(?<v>\"(?:[^\"\\\\]|\\\\.)*\"|true|false|null|-?\\d+(?:\\.\\d+)?)");
                    if (matches.Count > 0)
                    {
                        var lines = new List<string>(matches.Count);
                        foreach (Match m in matches)
                        {
                            string k = FormatAuditKey(m.Groups["k"].Value);
                            string v = FormatRawJsonToken(m.Groups["v"].Value);
                            lines.Add($"{k}: {v}");
                        }
                        return string.Join(sep, lines) + " (truncated)";
                    }
                }
                return trimmed;
            }
        }

        /// <summary>
        /// Configures column widths, multi-line wrapping, tooltips, and dynamic row heights
        /// for grids that display formatted audit values.
        /// </summary>
        public static void ConfigureAuditGrid(
            DataGridView grid,
            params (string ColumnName, float FillWeight, int MinWidth, bool Wrap)[] layout)
        {
            grid.ShowCellToolTips = true;
            grid.AllowUserToResizeColumns = true;
            grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCells;
            grid.DefaultCellStyle.Padding = new Padding(8, 6, 8, 6);
            grid.DefaultCellStyle.Alignment = DataGridViewContentAlignment.TopLeft;

            foreach (var (colName, weight, minWidth, wrap) in layout)
            {
                var col = grid.Columns[colName];
                if (col == null) continue;
                col.FillWeight = weight;
                col.MinimumWidth = minWidth;
                col.DefaultCellStyle.WrapMode = wrap ? DataGridViewTriState.True : DataGridViewTriState.False;
            }
        }

        /// <summary>Opens a clean detail dialog showing full unwrapped cell values when a row is double-clicked.</summary>
        public static void EnableRowDetailPreview(DataGridView grid, string dialogTitle = "Record Details")
        {
            grid.CellDoubleClick += (_, e) =>
            {
                if (e.RowIndex < 0 || e.RowIndex >= grid.Rows.Count) return;
                var row = grid.Rows[e.RowIndex];
                var lines = new List<string>();
                foreach (DataGridViewColumn col in grid.Columns)
                {
                    if (!col.Visible || col is DataGridViewButtonColumn) continue;
                    string val = Convert.ToString(row.Cells[col.Index].Value)?.Trim() ?? "—";
                    lines.Add(val.Contains('\n')
                        ? $"{col.HeaderText}:\n{val}"
                        : $"{col.HeaderText}: {(string.IsNullOrEmpty(val) ? "—" : val)}");
                }
                Dialogs.Info(grid.FindForm(), string.Join("\n\n", lines), dialogTitle);
            };
        }

        private static string FormatJsonElement(JsonElement el) => el.ValueKind switch
        {
            JsonValueKind.True => "Yes",
            JsonValueKind.False => "No",
            JsonValueKind.Null or JsonValueKind.Undefined => "None",
            JsonValueKind.String => string.IsNullOrEmpty(el.GetString()) ? "—" : el.GetString()!,
            JsonValueKind.Number => el.GetRawText(),
            JsonValueKind.Array => el.GetArrayLength() == 0
                ? "None"
                : string.Join(", ", el.EnumerateArray().Select(FormatJsonElement)),
            JsonValueKind.Object => el.EnumerateObject().Any()
                ? string.Join("; ", el.EnumerateObject().Select(p => $"{FormatAuditKey(p.Name)}: {FormatJsonElement(p.Value)}"))
                : "None",
            _ => el.GetRawText()
        };

        private static string FormatRawJsonToken(string token) => token switch
        {
            "true" => "Yes",
            "false" => "No",
            "null" => "None",
            _ when token.StartsWith('"') && token.EndsWith('"') && token.Length >= 2 =>
                Regex.Unescape(token[1..^1]) is var s && string.IsNullOrEmpty(s) ? "—" : s,
            _ => token
        };

        private static string FormatAuditKey(string rawKey)
        {
            if (string.IsNullOrWhiteSpace(rawKey)) return "Value";
            if (AuditKeyLabels.TryGetValue(rawKey, out string? mapped)) return mapped;

            var sb = new StringBuilder(rawKey.Length + 8);
            bool nextUpper = true;
            for (int i = 0; i < rawKey.Length; i++)
            {
                char c = rawKey[i];
                if (c is '_' or '-' or '.')
                {
                    if (sb.Length > 0 && sb[^1] != ' ') sb.Append(' ');
                    nextUpper = true;
                    continue;
                }
                if (i > 0 && char.IsUpper(c) && (char.IsLower(rawKey[i - 1]) || char.IsDigit(rawKey[i - 1])))
                    sb.Append(' ');
                sb.Append(nextUpper ? char.ToUpperInvariant(c) : c);
                nextUpper = false;
            }
            return sb.ToString();
        }
    }
}

