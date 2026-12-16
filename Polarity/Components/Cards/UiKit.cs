using System.Drawing;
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

        public static Button Button(string text, ButtonKind kind = ButtonKind.Primary,
            int width = 0, EventHandler? onClick = null)
        {
            var b = new Button
            {
                Text = text,
                FlatStyle = FlatStyle.Flat,
                Font = kind == ButtonKind.Primary ? Theme.BodyBold : Theme.Body,
                Cursor = Cursors.Hand,
                Height = 38,
                AutoSize = width == 0,
                AutoSizeMode = AutoSizeMode.GrowOnly,
                MinimumSize = new Size(width > 0 ? width : 110, 38),
                Padding = new Padding(10, 0, 10, 0),
                Margin = new Padding(8, 0, 0, 0),
                UseVisualStyleBackColor = false
            };
            if (width > 0) b.Width = width;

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

        public static ComboBox Combo(int width = 180)
        {
            return new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = Theme.Body,
                Width = width,
                BackColor = Theme.Input,
                ForeColor = Theme.Text,
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(0, 0, 10, 0)
            };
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
            return new DateTimePicker
            {
                Format = DateTimePickerFormat.Short,
                Font = Theme.Body,
                Width = width,
                CalendarMonthBackground = Theme.Input,
                Margin = new Padding(0, 0, 10, 0)
            };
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
            return g;
        }

        public static DataGridViewButtonColumn GridButton(string name, string text, int width = 90)
        {
            var col = new DataGridViewButtonColumn
            {
                Name = name,
                HeaderText = "",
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
            t.Location = new Point(18, 12);
            value = Label("—", 18, Theme.Text, true);
            value.Location = new Point(16, 34);
            caption = Label("", 8.5f, Theme.Muted);
            caption.Location = new Point(18, 72);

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
            t.Location = new Point(0, 0);
            header.Controls.Add(t);
            if (subtitle != null)
            {
                var st = Label(subtitle, 9, Theme.Muted);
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
            var p = new Panel { Width = width, Height = 62, Margin = new Padding(0, 0, 18, 8), BackColor = Color.Transparent };
            var l = Label(label, 9, Theme.Muted);
            l.Location = new Point(0, 0);
            input.Location = new Point(0, 22);
            input.Width = width;
            input.Margin = Padding.Empty;
            p.Controls.Add(l);
            p.Controls.Add(input);
            return p;
        }
    }
}

