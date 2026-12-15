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
        public static void ExportCsv(string path, ReportDataDto report)
        {
            var sb = new StringBuilder();
            if (report.ExecutiveSummary is { } ex)
            {
                sb.AppendLine($"Report,{CsvEscape(report.Title)}");
                sb.AppendLine($"Income,{ex.Income:0.00}");
                if (ex.IncludeFinancials)
                {
                    sb.AppendLine($"Expenses,{ex.Expenses:0.00}");
                    sb.AppendLine($"Summary,{CsvEscape(ex.QuickSummaryText)}");
                    sb.AppendLine($"Profit,{ex.Profit:0.00}");
                }
                else
                {
                    sb.AppendLine($"Summary,{CsvEscape(ex.QuickSummaryText)}");
                }
                sb.AppendLine();
            }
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
        /// Writes a Landscape Letter PDF report containing Company Name, Branch, Title, Period, Generated Date/By,
        /// Financial Summary KPIs, Tabular Data, Totals, and optional Approval info.
        /// </summary>
        public static void ExportPdf(
            string path, ReportDataDto report, string dateRangeLabel, string? approvalInfo = null)
        {
            string companyName = Session.IsSignedIn
                ? (!string.IsNullOrWhiteSpace(Session.Current.CompanyName) ? Session.Current.CompanyName! : $"Company #{Session.Current.CompanyId}")
                : "Polarity ERP";
            string branchLabel = Session.IsSignedIn
                ? (Session.ActiveBranchName ?? Session.Current.Branch ?? "All Branches (Consolidated)")
                : "Main";
            string generatedBy = Session.IsSignedIn
                ? $"{Session.Current.FullName} ({Session.PrimaryRole})"
                : "System";

            const int maxLineChars = 132;
            var lines = new List<string>
            {
                $"POLARITY ERP   |   {companyName.ToUpperInvariant()}   |   Branch: {branchLabel}",
                $"REPORT: {report.Title}",
                $"Period: {dateRangeLabel}   |   Generated: {DateTime.Now:yyyy-MM-dd HH:mm}   |   By: {generatedBy}",
                new string('=', maxLineChars)
            };

            if (report.ExecutiveSummary is { } ex)
            {
                lines.Add("EXECUTIVE SUMMARY (INCOME  ->  EXPENSES  ->  SUMMARY  ->  PROFIT)");
                lines.Add($"  INCOME        : PHP {ex.Income:#,##0.00}");
                if (ex.IncludeFinancials)
                    lines.Add($"  EXPENSES      : PHP {ex.Expenses:#,##0.00}");
                string sumClean = ex.QuickSummaryText.Replace("₱", "PHP ");
                if (sumClean.Length <= 112)
                    lines.Add($"  DATA SUMMARY  : {sumClean}");
                else
                {
                    lines.Add($"  DATA SUMMARY  : {sumClean[..112]}");
                    lines.Add($"                  {sumClean[112..]}");
                }
                if (ex.IncludeFinancials)
                    lines.Add($"  PROFIT        : PHP {ex.Profit:#,##0.00}");
                lines.Add(new string('-', maxLineChars));
            }

            if (report.Cards.Count > 0)
            {
                lines.Add("REPORT METRICS: " + string.Join("   |   ", report.Cards.Select(c => $"{c.Label}: {c.Value.Replace("₱", "PHP ")}")));
                lines.Add(new string('-', maxLineChars));
            }

            if (!string.IsNullOrWhiteSpace(approvalInfo))
            {
                lines.Add($"APPROVAL / WORKFLOW: {approvalInfo.Replace("₱", "PHP ")}");
                lines.Add(new string('-', maxLineChars));
            }

            int colCount = Math.Max(1, report.Columns.Count);
            int colW = Math.Max(11, maxLineChars / colCount);
            string Fit(string s, int w)
            {
                s = (s ?? "").Replace("₱", "PHP ").Replace("\r", " ").Replace("\n", " ");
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
            lines.Add($"Total Records Exported: {report.Rows.Count:#,##0}   |   Polarity ERP Verified Export");

            WriteSimplePdf(path, lines, landscape: true);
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

            using var sfd = new SaveFileDialog
            {
                Filter = "PDF Document (*.pdf)|*.pdf",
                FileName = $"{SanitizeFileName(reportTitle)}_{DateTime.Now:yyyyMMdd}.pdf"
            };
            if (sfd.ShowDialog(owner) != DialogResult.OK) return;

            ExportPdf(sfd.FileName, report, periodLabel, approvalInfo);
            Dialogs.Info(owner, $"PDF exported cleanly to:\n{sfd.FileName}");
        }

        private static string SanitizeFileName(string name)
        {
            foreach (char ch in Path.GetInvalidFileNameChars()) name = name.Replace(ch, '_');
            return name.Replace(" ", "_");
        }

        private static void WriteSimplePdf(string path, List<string> allLines, bool landscape = true)
        {
            int linesPerPage = landscape ? 44 : 54;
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
                stream.AppendLine("/F1 7.5 Tf");
                stream.AppendLine($"30 {topY} Td");
                stream.AppendLine("12 TL");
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
                g.DrawString($"Period: {dateRangeLabel}   |   Printed: {DateTime.Now:yyyy-MM-dd HH:mm}", fReg, brush, x, y); y += 20;

                if (rowIdx == 0 && report.ExecutiveSummary is { } ex)
                {
                    g.DrawLine(pen, x, y, x + w, y); y += 5;
                    string finRow = ex.IncludeFinancials
                        ? $"Income: ₱{ex.Income:#,##0.00}    |    Expenses: ₱{ex.Expenses:#,##0.00}    |    Profit: ₱{ex.Profit:#,##0.00}"
                        : $"Sales Income: ₱{ex.Income:#,##0.00}";
                    g.DrawString(finRow, fBold, brush, x, y); y += 18;
                    g.DrawString($"Summary: {ex.QuickSummaryText}", fReg, brush, new RectangleF(x, y, w, 28)); y += 24;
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
