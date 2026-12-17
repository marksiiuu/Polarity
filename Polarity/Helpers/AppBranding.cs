using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Polarity.Ui
{
    /// <summary>Loads and caches the transparent Polarity emblem, multi-resolution system icon, and dark title bar styling.</summary>
    public static class AppBranding
    {
        private static readonly Lazy<Image?> _logoImage = new(LoadLogoImage);
        private static readonly Lazy<Icon?> _appIcon = new(LoadAppIcon);

        private const int DwmwaUseImmersiveDarkModeBefore20H1 = 19;
        private const int DwmwaUseImmersiveDarkMode = 20;
        private const int DwmwaBorderColor = 34;
        private const int DwmwaCaptionColor = 35;
        private const int DwmwaTextColor = 36;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        public static Image? LogoImage => _logoImage.Value;
        public static Icon? AppIcon => _appIcon.Value;

        public static void ApplyIcon(Form form)
        {
            if (AppIcon != null)
                form.Icon = AppIcon;
            ApplyDarkTitleBar(form);
        }

        public static void ApplyDarkTitleBar(Form form)
        {
            if (form.IsHandleCreated)
                ApplyDarkTitleBarToHandle(form.Handle);
            form.HandleCreated -= OnFormHandleCreated;
            form.HandleCreated += OnFormHandleCreated;
        }

        private static void OnFormHandleCreated(object? sender, EventArgs e)
        {
            if (sender is Form form)
                ApplyDarkTitleBarToHandle(form.Handle);
        }

        private static void ApplyDarkTitleBarToHandle(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int dark = 1;
                if (DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int)) != 0)
                    DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkModeBefore20H1, ref dark, sizeof(int));

                // Windows 11 supports native caption/text/border colors matching Polarity's dark navy chrome.
                int captionColor = ColorTranslator.ToWin32(Theme.Sidebar);
                int textColor = ColorTranslator.ToWin32(Theme.Text);
                int borderColor = ColorTranslator.ToWin32(Theme.Border);
                DwmSetWindowAttribute(hwnd, DwmwaCaptionColor, ref captionColor, sizeof(int));
                DwmSetWindowAttribute(hwnd, DwmwaTextColor, ref textColor, sizeof(int));
                DwmSetWindowAttribute(hwnd, DwmwaBorderColor, ref borderColor, sizeof(int));
            }
            catch
            {
                // Ignore cleanly on Windows environments without DWM dark title bar support
            }
        }

        /// <summary>Creates the uniform sidebar header with transparent emblem, wordmark, and subtitle.</summary>
        public static Panel CreateSidebarHeader(string subtitle, int height = 82)
        {
            var brand = new Panel
            {
                Dock = DockStyle.Top,
                Height = height,
                BackColor = Theme.Sidebar,
                Padding = new Padding(16, 12, 12, 8)
            };

            var pb = new PictureBox
            {
                Image = LogoImage,
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.Transparent,
                Location = new Point(16, 17),
                Size = new Size(42, 42)
            };

            var logo = UiKit.Label("POLARITY", 18, Theme.Gold, true);
            logo.Location = new Point(64, 14);
            logo.AutoSize = true;

            var sub = UiKit.Label(subtitle, 8.2f, Theme.Muted, true);
            sub.Location = new Point(66, 50);
            sub.AutoSize = true;

            brand.Controls.Add(pb);
            brand.Controls.Add(logo);
            brand.Controls.Add(sub);
            return brand;
        }

        private static Image? LoadLogoImage()
        {
            try
            {
                using var stream = OpenAssetStream("Polarity.Assets.polarity-logo.png", "polarity-logo.png");
                if (stream == null) return null;
                using var img = Image.FromStream(stream);
                return new Bitmap(img);
            }
            catch
            {
                return null;
            }
        }

        private static Icon? LoadAppIcon()
        {
            try
            {
                using var stream = OpenAssetStream("Polarity.Assets.polarity.ico", "polarity.ico");
                if (stream != null)
                    return new Icon(stream);

                string exePath = Application.ExecutablePath;
                return File.Exists(exePath) ? Icon.ExtractAssociatedIcon(exePath) : null;
            }
            catch
            {
                return null;
            }
        }

        private static Stream? OpenAssetStream(string resourceName, string fileName)
        {
            var asm = typeof(AppBranding).Assembly;
            var res = asm.GetManifestResourceStream(resourceName);
            if (res != null)
                return res;

            string diskPath = Path.Combine(AppContext.BaseDirectory, "Assets", fileName);
            return File.Exists(diskPath) ? File.OpenRead(diskPath) : null;
        }
    }
}

