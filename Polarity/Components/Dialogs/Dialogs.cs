using System.Drawing;
using System.Windows.Forms;

namespace Polarity.Ui
{
    /// <summary>Themed modal dialog base with a content area and Save/Cancel footer.</summary>
    [System.ComponentModel.DesignerCategory("Code")]
    public class DialogBase : Form
    {
        protected Panel Header { get; }
        protected Panel Body { get; }
        protected FlowLayoutPanel Footer { get; }

        public DialogBase(string title, int width = 560, int height = 480)
        {
            Text = title;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(width, height);
            BackColor = Theme.Navy;
            ForeColor = Theme.Text;
            Font = Theme.Body;
            AppBranding.ApplyIcon(this);

            var heading = UiKit.Label(title, 15, Theme.Gold, true);
            heading.UseMnemonic = false;
            heading.MaximumSize = new Size(Math.Max(220, width - 44), 0);
            int headHeight = Math.Max(56, heading.GetPreferredSize(heading.MaximumSize).Height + 24);
            Header = new Panel { Dock = DockStyle.Top, Height = headHeight, Padding = new Padding(22, 16, 22, 0) };
            heading.Location = new Point(22, 16);
            Header.Controls.Add(heading);

            Footer = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size(0, 62),
                WrapContents = true,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(16, 12, 16, 12),
                BackColor = Theme.Sidebar
            };

            Body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(22, 6, 22, 10), AutoScroll = true };

            Controls.Add(Body);
            Controls.Add(Footer);
            Controls.Add(Header);
        }

        protected Button AddFooterButton(string text, ButtonKind kind, EventHandler onClick, int width = 120)
        {
            var b = UiKit.Button(text, kind, width, onClick);
            Footer.Controls.Add(b);
            return b;
        }
    }

    public static class Dialogs
    {
        public static bool Confirm(IWin32Window? owner, string message, string title = "Please confirm",
            bool destructive = false)
        {
            return MessageBox.Show(owner, message, title, MessageBoxButtons.YesNo,
                destructive ? MessageBoxIcon.Warning : MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        public static void Info(IWin32Window? owner, string message, string title = "Polarity ERP") =>
            MessageBox.Show(owner, message, title, MessageBoxButtons.OK, MessageBoxIcon.Information);

        public static void Warn(IWin32Window? owner, string message, string title = "Check your input") =>
            MessageBox.Show(owner, message, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);

        public static void Error(IWin32Window? owner, string message, Exception? ex = null, string title = "Something went wrong")
        {
            var root = UnwrapException(ex);
            var detail = root is Services.ApiException api ? api.Message
                : root is HttpRequestException ? "Unable to reach the Polarity server. Check your connection and that the API is running."
                : root is TaskCanceledException or TimeoutException ? "The request timed out. Make sure the Polarity server and database are running and try again."
                : root?.Message;
            MessageBox.Show(owner, string.IsNullOrWhiteSpace(detail) ? message : message + "\n\n" + detail, title,
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        private static Exception? UnwrapException(Exception? ex)
        {
            while (ex != null && (ex is AggregateException or System.Reflection.TargetInvocationException) && ex.InnerException != null)
                ex = ex.InnerException;
            return ex;
        }

        /// <summary>Asks for a required text value (e.g. a reason). Returns null if cancelled.</summary>
        public static string? Prompt(IWin32Window? owner, string title, string label, bool required = true)
        {
            using var dlg = new PromptDialog(title, label, required);
            return dlg.ShowDialog(owner) == DialogResult.OK ? dlg.Value : null;
        }

        [System.ComponentModel.DesignerCategory("Code")]
        private sealed class PromptDialog : DialogBase
        {
            private readonly TextBox _text;
            public string Value => _text.Text.Trim();

            public PromptDialog(string title, string label, bool required) : base(title, 540, 260)
            {
                _text = UiKit.TextBox("", 496);
                _text.Multiline = true;
                _text.Height = 68;
                var field = UiKit.Field(label, _text, 496);
                field.Location = new Point(22, 8);
                Body.Controls.Add(field);

                int neededHeight = Header.Height + field.Bottom + Footer.Height + 22;
                if (ClientSize.Height < neededHeight)
                    ClientSize = new Size(ClientSize.Width, neededHeight);

                AddFooterButton("OK", ButtonKind.Primary, (_, _) =>
                {
                    if (required && string.IsNullOrWhiteSpace(_text.Text))
                    {
                        Warn(this, "This field is required.");
                        return;
                    }
                    DialogResult = DialogResult.OK;
                });
                AddFooterButton("Cancel", ButtonKind.Secondary, (_, _) => DialogResult = DialogResult.Cancel);
            }
        }
    }
}

