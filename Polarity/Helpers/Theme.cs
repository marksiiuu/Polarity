using System.Drawing;

namespace Polarity.Ui
{
    /// <summary>Polarity ERP visual identity. Use these instead of literal colors.</summary>
    public static class Theme
    {
        public static readonly Color Navy = Color.FromArgb(8, 20, 38);
        public static readonly Color Sidebar = Color.FromArgb(11, 25, 45);
        public static readonly Color Card = Color.FromArgb(16, 31, 52);
        public static readonly Color CardAlt = Color.FromArgb(20, 37, 60);
        public static readonly Color Hover = Color.FromArgb(27, 41, 59);
        public static readonly Color Border = Color.FromArgb(39, 55, 76);
        public static readonly Color Input = Color.FromArgb(17, 33, 53);
        public static readonly Color Gold = Color.FromArgb(214, 173, 88);
        public static readonly Color GoldDark = Color.FromArgb(184, 145, 66);
        public static readonly Color Muted = Color.FromArgb(125, 151, 185);
        public static readonly Color Text = Color.White;
        public static readonly Color Success = Color.FromArgb(76, 190, 145);
        public static readonly Color Danger = Color.FromArgb(226, 96, 96);
        public static readonly Color Warning = Color.FromArgb(240, 180, 70);
        public static readonly Color Info = Color.FromArgb(96, 160, 230);

        public const string FontFamily = "Segoe UI";

        public static Font Font(float size, FontStyle style = FontStyle.Regular) =>
            new(FontFamily, size, style);

        public static readonly Font Body = Font(10);
        public static readonly Font BodyBold = Font(10, FontStyle.Bold);
        public static readonly Font Small = Font(9);
        public static readonly Font PageTitle = Font(20, FontStyle.Bold);
        public static readonly Font SectionTitle = Font(12, FontStyle.Bold);
        public static readonly Font CardValue = Font(18, FontStyle.Bold);

        /// <summary>Uniform outer margin of every module page.</summary>
        public static readonly System.Windows.Forms.Padding PagePadding = new(28, 22, 28, 18);

        public const string Currency = "₱";

        public static string Money(decimal value) => Currency + value.ToString("#,##0.00");

        public static Color StatusColor(string? status) => status switch
        {
            "Completed" or "Active" or "Approved" or "Delivered" or "Paid" or "Clear" => Success,
            "Voided" or "Inactive" or "Cancelled" or "Rejected" or "Terminated" or "Credit Hold" or "Maxed" or "Overdue" or "Suspended" or "Out of Stock" => Danger,
            "Partially Returned" or "Returned" or "Returned for Correction" or "Pending" or "Low Stock" or "On Leave" or "Past Due" or "Reset Pending" => Warning,
            "Archived" or "Archived / Draft" or "Trial" => Info,
            _ => Muted
        };
    }
}

