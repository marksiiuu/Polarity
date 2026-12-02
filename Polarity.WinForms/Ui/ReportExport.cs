using System.Drawing;
using System.Drawing.Printing;
using System.IO;
using System.Text;
using System.Windows.Forms;
using Polarity.WinForms.Services;

namespace Polarity.WinForms.Ui
{
    public static class ReportExport
    {
        public static void ExportCsv(string path, ReportDataDto report)
        {
            var sb = new StringBuilder();
            sb.AppendLine(string.Join(",", report.Columns.Select(c => CsvEscape(c.Header))));
            foreach (var row in report.Rows)
            {
                sb.AppendLine(string.Join(",", report.Columns.Select(c =>
                    CsvEscape(row.TryGetValue(c.Key, out var v) ? v : ""))));
            }
            // UTF-8 with BOM so Excel opens currency symbols (₱) cleanly
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }

        private static string CsvEscape(string val)
        {
            val = val.Replace("\"", "\"\"");
            return val.Contains(',') || val.Contains('"') || val.Contains('\n') ? $"\"{val}\"" : val;
        }

        /// <summary>
        /// Writes a valid, clean multi-line PDF report with zero external dependencies.
        /// </summary>
        public static void ExportPdf(string path, ReportDataDto report, string dateRangeLabel)
        {
            var lines = new List<string>
            {
                $"POLARITY ERP - {report.Title}",
                $"Generated: {DateTime.Now:yyyy-MM-dd HH:mm}   |   Period: {dateRangeLabel}",
                new string('-', 95)
            };

            if (report.Cards.Count > 0)
            {
                lines.Add(string.Join("   |   ", report.Cards.Select(c => $"{c.Label}: {c.Value.Replace("₱", "PHP ")}")));
                lines.Add(new string('-', 95));
            }

            int colW = Math.Max(10, 95 / Math.Max(1, report.Columns.Count));
            string Fit(string s, int w)
            {
                s = s.Replace("₱", "PHP ");
                return s.Length > w - 1 ? s[..(w - 2)] + ".." : s.PadRight(w);
            }

            lines.Add(string.Concat(report.Columns.Select(c => Fit(c.Header, colW))));
            lines.Add(new string('-', 95));
            foreach (var r in report.Rows)
            {
                lines.Add(string.Concat(report.Columns.Select(c =>
                    Fit(r.TryGetValue(c.Key, out var v) ? v : "", colW))));
            }

            WriteSimplePdf(path, lines);
        }

        private static void WriteSimplePdf(string path, List<string> allLines)
        {
            const int linesPerPage = 52;
            var pages = new List<List<string>>();
            for (int i = 0; i < allLines.Count; i += linesPerPage)
                pages.Add(allLines.Skip(i).Take(linesPerPage).ToList());
            if (pages.Count == 0) pages.Add(new List<string> { "No data." });

            static string PdfEsc(string s) => s.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");

            var objects = new List<string>();
            // 1: Catalog, 2: Pages, 3: Font
            objects.Add("<< /Type /Catalog /Pages 2 0 R >>");
            int pageStartId = 4;
            var kids = string.Join(" ", Enumerable.Range(0, pages.Count).Select(i => $"{pageStartId + i * 2} 0 R"));
            objects.Add($"<< /Type /Pages /Kids [ {kids} ] /Count {pages.Count} >>");
            objects.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Courier >>");

            for (int i = 0; i < pages.Count; i++)
            {
                int pageObjId = pageStartId + i * 2;
                int contentObjId = pageObjId + 1;
                objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 3 0 R >> >> /Contents {contentObjId} 0 R >>");

                var stream = new StringBuilder();
                stream.AppendLine("BT");
                stream.AppendLine("/F1 8 Tf");
                stream.AppendLine("36 756 Td");
                stream.AppendLine("13 TL");
                foreach (var line in pages[i])
                    stream.AppendLine($"({PdfEsc(line)}) Tj T*");
                stream.AppendLine("ET");
                var body = stream.ToString();
                objects.Add($"<< /Length {Encoding.ASCII.GetByteCount(body)} >>\nstream\n{body}endstream");
            }

            using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
            using var bw = new BinaryWriter(fs, Encoding.ASCII);
            void WriteStr(string s) => bw.Write(Encoding.ASCII.GetBytes(s));

            WriteStr("%PDF-1.4\n");
            var offsets = new List<long>();
            for (int i = 0; i < objects.Count; i++)
            {
                offsets.Add(fs.Position);
                WriteStr($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
            }
            long xrefPos = fs.Position;
            WriteStr($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
            foreach (var off in offsets)
                WriteStr($"{off:D10} 00000 n \n");
            WriteStr($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xrefPos}\n%%EOF");
        }

        public static void PrintReport(IWin32Window owner, ReportDataDto report, string dateRangeLabel)
        {
            int rowIdx = 0;
            using var doc = new PrintDocument { DocumentName = report.Title };
            doc.DefaultPageSettings.Landscape = true;
            doc.PrintPage += (_, e) =>
            {
                var g = e.Graphics!;
                float x = e.MarginBounds.Left, y = e.MarginBounds.Top, w = e.MarginBounds.Width;
                using var fTitle = new Font("Segoe UI", 14, FontStyle.Bold);
                using var fBold = new Font("Segoe UI", 8.5f, FontStyle.Bold);
                using var fReg = new Font("Segoe UI", 8.5f);
                using var brush = new SolidBrush(Color.Black);
                using var pen = new Pen(Color.Gray, 1);

                g.DrawString($"POLARITY ERP — {report.Title}", fTitle, brush, x, y); y += 26;
                g.DrawString($"Period: {dateRangeLabel}   |   Printed: {DateTime.Now:yyyy-MM-dd HH:mm}", fReg, brush, x, y); y += 22;

                float colW = w / Math.Max(1, report.Columns.Count);
                for (int c = 0; c < report.Columns.Count; c++)
                    g.DrawString(report.Columns[c].Header, fBold, brush, new RectangleF(x + c * colW, y, colW - 4, 18));
                y += 20;
                g.DrawLine(pen, x, y, x + w, y); y += 6;

                while (rowIdx < report.Rows.Count && y + 20 < e.MarginBounds.Bottom)
                {
                    var row = report.Rows[rowIdx++];
                    for (int c = 0; c < report.Columns.Count; c++)
                    {
                        row.TryGetValue(report.Columns[c].Key, out var val);
                        g.DrawString(val ?? "", fReg, brush, new RectangleF(x + c * colW, y, colW - 4, 18));
                    }
                    y += 18;
                }
                e.HasMorePages = rowIdx < report.Rows.Count;
            };

            using var dlg = new PrintPreviewDialog { Document = doc, Width = 900, Height = 640, StartPosition = FormStartPosition.CenterParent };
            dlg.ShowDialog(owner);
        }
    }
}

