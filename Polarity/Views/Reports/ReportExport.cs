using System.Drawing;
using System.Drawing.Printing;
using System.IO;
using System.Text;
using System.Windows.Forms;
using Polarity.Services;

namespace Polarity.Ui
{
    public static class ReportExport
    {
        public static ReportDataDto FromGrid(
            DataGridView grid, string reportTitle, params (string Label, string Value)[] summaryCards)
        {
            var report = new ReportDataDto { Title = reportTitle };
            foreach (var (lbl, val) in summaryCards)
                report.Cards.Add(new ReportSummaryCardDto { Label = lbl, Value = val });

            var visibleCols = grid.Columns.Cast<DataGridViewColumn>()
                .Where(c => c.Visible && c is not DataGridViewButtonColumn)
                .ToList();

            foreach (var c in visibleCols)
                report.Columns.Add(new ReportColumnDto { Key = c.Name, Header = c.HeaderText });

            foreach (DataGridViewRow row in grid.Rows)
            {
                if (row.IsNewRow) continue;
                var dict = new Dictionary<string, string>();
                foreach (var c in visibleCols)
                    dict[c.Name] = row.Cells[c.Index].Value?.ToString() ?? "";
                report.Rows.Add(dict);
            }
            return report;
        }

        private static string NormalizePdfText(string? value)
        {
            if (string.IsNullOrEmpty(value)) return "";
            var sb = new StringBuilder(value.Length);
            string s = value
                .Replace("₱", "PHP ")
                .Replace("\r", " ")
                .Replace("\n", " ")
                .Replace('—', '-')
                .Replace('–', '-')
                .Replace('•', '*')
                .Replace('→', '>')
                .Replace('’', '\'')
                .Replace('‘', '\'')
                .Replace('“', '"')
                .Replace('”', '"');
            foreach (char ch in s)
                sb.Append(ch >= 32 && ch <= 126 ? ch : '?');
            return sb.ToString();
        }

        private static IEnumerable<string> WrapLine(string text, int maxWidth, string indent = "")
        {
            text = NormalizePdfText(text);
            if (text.Length <= maxWidth)
            {
                yield return text;
                yield break;
            }
            int pos = 0;
            bool first = true;
            while (pos < text.Length)
            {
                int limit = first ? maxWidth : Math.Max(20, maxWidth - indent.Length);
                int len = Math.Min(limit, text.Length - pos);
                yield return (first ? "" : indent) + text.Substring(pos, len);
                pos += len;
                first = false;
            }
        }

        /// <summary>
        /// Writes a Landscape Letter PDF report containing Company Name, Branch, Title, Period, Prepared By,
        /// Financial Summary KPIs, Tabular Data, Totals, and optional Approval info.
        /// </summary>
        public static void ExportPdf(
            string path, ReportDataDto report, string dateRangeLabel, string? approvalInfo = null)
        {
            string companyName = Session.IsSignedIn
                ? (!string.IsNullOrWhiteSpace(Session.Current.CompanyName)
                    ? Session.Current.CompanyName!
                    : (Session.Current.CompanyId.HasValue ? $"Company #{Session.Current.CompanyId}" : "Master Admin Portal"))
                : "Polarity ERP";
            string branchLabel = Session.IsSignedIn
                ? (Session.ActiveBranchName ?? Session.Current.Branch ?? "All Branches (Consolidated)")
                : "Main";
            string preparedBy = Session.IsSignedIn
                ? $"{Session.Current.FullName} ({Session.PrimaryRole})"
                : "System";

            int colCount = Math.Max(1, report.Columns.Count);
            int maxLineChars = colCount >= 10 ? 156 : 132;
            var lines = new List<string>
            {
                NormalizePdfText($"POLARITY ERP   |   {companyName.ToUpperInvariant()}   |   Branch: {branchLabel}"),
                NormalizePdfText($"REPORT: {report.Title}"),
                NormalizePdfText($"Period: {dateRangeLabel}   |   Generated: {DateTime.Now:yyyy-MM-dd HH:mm}   |   Prepared By: {preparedBy}"),
                new string('=', maxLineChars)
            };

            if (report.ExecutiveSummary is { } ex)
            {
                lines.Add("EXECUTIVE SUMMARY (INCOME -> EXPENSES -> SUMMARY -> PROFIT)");
                lines.Add($"  INCOME        : PHP {ex.Income:#,##0.00}");
                if (ex.IncludeFinancials)
                    lines.Add($"  EXPENSES      : PHP {ex.Expenses:#,##0.00}");
                foreach (var w in WrapLine($"  DATA SUMMARY  : {ex.QuickSummaryText}", maxLineChars, "                  "))
                    lines.Add(w);
                if (ex.IncludeFinancials)
                    lines.Add($"  PROFIT        : PHP {ex.Profit:#,##0.00}");
                lines.Add(new string('-', maxLineChars));
            }

            if (report.Cards.Count > 0)
            {
                string metrics = "REPORT METRICS: " + string.Join("   |   ", report.Cards.Select(c => $"{c.Label}: {c.Value}"));
                foreach (var w in WrapLine(metrics, maxLineChars, "                "))
                    lines.Add(w);
                lines.Add(new string('-', maxLineChars));
            }

            if (report.SummaryLines.Count > 0)
            {
                lines.Add(NormalizePdfText(string.IsNullOrWhiteSpace(report.SummarySectionTitle) ? "REVENUE SUMMARY" : report.SummarySectionTitle));
                foreach (var item in report.SummaryLines)
                {
                    foreach (var w in WrapLine($"  {item}", maxLineChars, "    "))
                        lines.Add(w);
                }
                lines.Add(new string('-', maxLineChars));
            }

            if (!string.IsNullOrWhiteSpace(approvalInfo))
            {
                foreach (var w in WrapLine($"APPROVAL / WORKFLOW: {approvalInfo}", maxLineChars, "                     "))
                    lines.Add(w);
                lines.Add(new string('-', maxLineChars));
            }

            int colW = Math.Max(10, maxLineChars / colCount);
            string Fit(string s, int w)
            {
                s = NormalizePdfText(s);
                return s.Length > w - 1 ? s[..(w - 2)] + ".." : s.PadRight(w);
            }

            lines.Add(string.Concat(report.Columns.Select(c => Fit(c.Header, colW))));
            lines.Add(new string('-', maxLineChars));
            foreach (var r in report.Rows)
            {
                lines.Add(string.Concat(report.Columns.Select(c =>
                    Fit(r.TryGetValue(c.Key, out var v) ? v : "", colW))));
            }
            lines.Add(new string('=', maxLineChars));
            lines.Add($"Total Records Exported: {report.Rows.Count:#,##0}   |   Prepared By: {NormalizePdfText(preparedBy)}   |   Polarity ERP");

            WriteSimplePdf(path, lines, landscape: true, fontSize: colCount >= 10 ? 6.4f : 7.5f);
        }

        public static void ExportGridPdf(
            IWin32Window owner, DataGridView grid, string reportTitle, string periodLabel,
            string? approvalInfo = null, params (string Label, string Value)[] summaryCards)
        {
            if (grid.Columns.Count == 0)
            {
                Dialogs.Warn(owner, "No data table loaded to export.");
                return;
            }

            var report = FromGrid(grid, reportTitle, summaryCards);
            SavePdfWithDialog(owner, report, periodLabel, approvalInfo);
        }

        public static void SavePdfWithDialog(
            IWin32Window owner, ReportDataDto report, string periodLabel, string? approvalInfo = null)
        {
            using var sfd = new SaveFileDialog
            {
                Filter = "PDF Document (*.pdf)|*.pdf",
                FileName = $"{SanitizeFileName(report.Title)}_{DateTime.Now:yyyyMMdd}.pdf"
            };
            if (sfd.ShowDialog(owner) != DialogResult.OK) return;

            ExportPdf(sfd.FileName, report, periodLabel, approvalInfo);
            Dialogs.Info(owner, $"PDF exported cleanly to:\n{sfd.FileName}");
        }

        internal static string SanitizeFileName(string name)
        {
            var safe = string.IsNullOrWhiteSpace(name) ? "Report" : name;
            foreach (char ch in Path.GetInvalidFileNameChars()) safe = safe.Replace(ch, '_');
            safe = safe.Replace(" ", "_").Replace("/", "_").Replace("\\", "_");
            while (safe.Contains("__")) safe = safe.Replace("__", "_");
            return safe.Trim('_');
        }

        private static void WriteSimplePdf(string path, List<string> allLines, bool landscape = true, float fontSize = 7.5f)
        {
            int linesPerPage = landscape ? (fontSize < 7f ? 48 : 44) : 54;
            var pages = new List<List<string>>();
            for (int i = 0; i < allLines.Count; i += linesPerPage)
                pages.Add(allLines.Skip(i).Take(linesPerPage).ToList());
            if (pages.Count == 0) pages.Add(new List<string> { "No data." });

            static string PdfEsc(string s) => s.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");

            string mediaBox = landscape ? "[0 0 792 612]" : "[0 0 612 792]";
            int topY = landscape ? 576 : 756;

            var objects = new List<string>
            {
                "<< /Type /Catalog /Pages 2 0 R >>"
            };
            int pageStartId = 4;
            var kids = string.Join(" ", Enumerable.Range(0, pages.Count).Select(i => $"{pageStartId + i * 2} 0 R"));
            objects.Add($"<< /Type /Pages /Kids [ {kids} ] /Count {pages.Count} >>");
            objects.Add("<< /Type /Font /Subtype /Type1 /BaseFont /Courier >>");

            for (int i = 0; i < pages.Count; i++)
            {
                int pageObjId = pageStartId + i * 2;
                int contentObjId = pageObjId + 1;
                objects.Add($"<< /Type /Page /Parent 2 0 R /MediaBox {mediaBox} /Resources << /Font << /F1 3 0 R >> >> /Contents {contentObjId} 0 R >>");

                var stream = new StringBuilder();
                stream.AppendLine("BT");
                stream.AppendLine($"/F1 {fontSize:0.#} Tf");
                stream.AppendLine($"30 {topY} Td");
                stream.AppendLine($"{(fontSize < 7f ? 10 : 12)} TL");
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

                string companyName = Session.IsSignedIn
                    ? (!string.IsNullOrWhiteSpace(Session.Current.CompanyName)
                        ? Session.Current.CompanyName!
                        : (Session.Current.CompanyId.HasValue ? $"Company #{Session.Current.CompanyId}" : "Master Admin Portal"))
                    : "Polarity ERP";
                string preparedBy = Session.IsSignedIn
                    ? $"{Session.Current.FullName} ({Session.PrimaryRole})"
                    : "System";

                g.DrawString($"POLARITY ERP — {companyName} — {report.Title}", fTitle, brush, x, y); y += 26;
                g.DrawString($"Period: {dateRangeLabel}   |   Printed: {DateTime.Now:yyyy-MM-dd HH:mm}   |   Prepared By: {preparedBy}", fReg, brush, x, y); y += 20;

                if (rowIdx == 0 && (report.ExecutiveSummary != null || report.SummaryLines.Count > 0))
                {
                    g.DrawLine(pen, x, y, x + w, y); y += 5;
                    if (report.ExecutiveSummary is { } ex)
                    {
                        string finRow = ex.IncludeFinancials
                            ? $"Income: ₱{ex.Income:#,##0.00}    |    Expenses: ₱{ex.Expenses:#,##0.00}    |    Profit: ₱{ex.Profit:#,##0.00}"
                            : $"Sales Income: ₱{ex.Income:#,##0.00}";
                        g.DrawString(finRow, fBold, brush, x, y); y += 18;
                        g.DrawString($"Summary: {ex.QuickSummaryText}", fReg, brush, new RectangleF(x, y, w, 28)); y += 24;
                    }
                    if (report.SummaryLines.Count > 0)
                    {
                        g.DrawString(string.IsNullOrWhiteSpace(report.SummarySectionTitle) ? "REVENUE SUMMARY" : report.SummarySectionTitle, fBold, brush, x, y); y += 16;
                        foreach (var line in report.SummaryLines)
                        {
                            var measured = g.MeasureString(line, fReg, (int)w);
                            g.DrawString(line, fReg, brush, new RectangleF(x, y, w, measured.Height + 2));
                            y += (float)Math.Ceiling(measured.Height) + 2;
                        }
                    }
                    if (report.Cards.Count > 0)
                    {
                        g.DrawString(string.Join("  |  ", report.Cards.Select(c => $"{c.Label}: {c.Value}")), fReg, brush, new RectangleF(x, y, w, 18));
                        y += 18;
                    }
                    g.DrawLine(pen, x, y, x + w, y); y += 8;
                }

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
