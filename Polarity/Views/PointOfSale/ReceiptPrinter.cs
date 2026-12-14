using System.Drawing;
using System.Drawing.Printing;
using System.Windows.Forms;
using Polarity.domain.entities;

namespace Polarity.Ui
{
    /// <summary>
    /// Generates and prints a thermal/A4-compatible POS receipt for a completed Sale.
    /// </summary>
    public static class ReceiptPrinter
    {
        public static void ShowPreview(IWin32Window owner, Sale sale)
        {
            using var doc = CreateDocument(sale);
            using var preview = new PrintPreviewDialog
            {
                Document = doc,
                Width = 520,
                Height = 720,
                StartPosition = FormStartPosition.CenterParent
            };
            preview.ShowDialog(owner);
        }

        public static void PrintDirect(Sale sale)
        {
            using var doc = CreateDocument(sale);
            doc.Print();
        }

        private static PrintDocument CreateDocument(Sale sale)
        {
            var doc = new PrintDocument { DocumentName = $"Receipt_{sale.SaleNumber}" };
            doc.DefaultPageSettings.PaperSize = new PaperSize("Receipt", 320, 900);
            doc.DefaultPageSettings.Margins = new Margins(12, 12, 16, 16);

            doc.PrintPage += (_, e) =>
            {
                var g = e.Graphics!;
                float y = 12;
                float w = e.MarginBounds.Width;
                float x = e.MarginBounds.Left;

                using var fTitle = new Font("Segoe UI", 12, FontStyle.Bold);
                using var fBold = new Font("Consolas", 8.5f, FontStyle.Bold);
                using var fReg = new Font("Consolas", 8.5f);
                using var fSmall = new Font("Consolas", 7.5f);
                using var brush = new SolidBrush(Color.Black);
                using var pen = new Pen(Color.Black, 1) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };

                void Center(string text, Font font)
                {
                    var sz = g.MeasureString(text, font);
                    g.DrawString(text, font, brush, x + Math.Max(0, (w - sz.Width) / 2), y);
                    y += sz.Height + 2;
                }

                void Row(string left, string right, Font? font = null)
                {
                    var f = font ?? fReg;
                    g.DrawString(left, f, brush, x, y);
                    var rsz = g.MeasureString(right, f);
                    g.DrawString(right, f, brush, x + w - rsz.Width, y);
                    y += Math.Max(rsz.Height, 14) + 2;
                }

                void Rule()
                {
                    y += 3;
                    g.DrawLine(pen, x, y, x + w, y);
                    y += 6;
                }

                Center("POLARITY ERP", fTitle);
                Center("IT Equipment & Trading", fSmall);
                Center("Official Sales Receipt", fSmall);
                Rule();

                Row("Receipt #:", sale.SaleNumber, fBold);
                Row("Date:", sale.SaleDate.ToLocalTime().ToString("yyyy-MM-dd HH:mm"), fSmall);
                Row("Cashier:", sale.CashierName, fSmall);
                Row("Customer:", string.IsNullOrWhiteSpace(sale.CustomerName) ? "Walk-in" : sale.CustomerName, fSmall);
                if (sale.Status == SaleStatus.Voided)
                    Center("*** VOIDED ***", fBold);
                Rule();

                foreach (var item in sale.Items)
                {
                    g.DrawString(item.ProductName, fBold, brush, new RectangleF(x, y, w, 16));
                    y += 15;
                    Row($"  {item.Quantity:0.##} x {Theme.Money(item.UnitPrice)}", Theme.Money(item.LineTotal));
                }

                Rule();
                Row("Subtotal:", Theme.Money(sale.Subtotal));
                if (sale.DiscountAmount > 0)
                    Row("Discount:", "-" + Theme.Money(sale.DiscountAmount));
                if (sale.TaxAmount > 0)
                {
                    bool isInclusive = sale.IsTaxInclusive || sale.Total <= sale.Subtotal - sale.DiscountAmount + 0.01m;
                    if (isInclusive)
                    {
                        Row("VATable Sales:", Theme.Money(sale.Total - sale.TaxAmount));
                        Row($"VAT ({sale.TaxRate:0.##}% Incl.):", Theme.Money(sale.TaxAmount));
                    }
                    else
                    {
                        Row($"VAT ({sale.TaxRate:0.##}% Excl.):", Theme.Money(sale.TaxAmount));
                    }
                }
                else if (sale.TaxClassification != TaxClassifications.Vatable)
                {
                    Row($"Classification:", sale.TaxClassification);
                }
                Row("TOTAL:", Theme.Money(sale.Total), fBold);
                Rule();
                Row($"Payment ({sale.PaymentMethod}):", Theme.Money(sale.AmountReceived));
                if (sale.PaymentMethod == PaymentMethods.Cash)
                    Row("Change:", Theme.Money(sale.ChangeAmount));
                if (!string.IsNullOrWhiteSpace(sale.PaymentReference))
                    Row("Ref #:", sale.PaymentReference, fSmall);

                y += 12;
                Center("Thank you for your business!", fSmall);
                e.HasMorePages = false;
            };

            return doc;
        }
    }
}

