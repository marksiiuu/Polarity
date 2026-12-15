using Microsoft.EntityFrameworkCore;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.infrastructure.data;
using Polarity.infrastructure.services;

namespace Polarity.api.Controllers
{
    internal static class ReportBuildersExtended
    {
        public static async Task<ReportResultDto> BuildSalesByProductAsync(
            TenantErpDbContext db, DateTime fromUtc, DateTime toUtc, string term, int? branchId)
        {
            var salesQ = db.Sales.AsNoTracking().Include(s => s.Items)
                .Where(s => s.SaleDate >= fromUtc && s.SaleDate < toUtc && s.Status != SaleStatus.Voided);
            if (branchId.HasValue) salesQ = salesQ.Where(s => s.BranchId == branchId.Value);
            var sales = await salesQ.ToListAsync();

            var grouped = sales.SelectMany(s => s.Items.Select(i => new { s, i }))
                .GroupBy(x => new { x.i.ProductCode, x.i.ProductName })
                .Select(g =>
                {
                    decimal qty = g.Sum(x => Math.Max(0m, x.i.Quantity - x.i.ReturnedQuantity));
                    decimal rev = g.Sum(x =>
                    {
                        decimal ratio = x.i.Quantity > 0 ? Math.Max(0m, x.i.Quantity - x.i.ReturnedQuantity) / x.i.Quantity : 0m;
                        decimal taxRatio = x.s.IsTaxInclusive && x.s.TaxRate > 0 ? 1m / (1m + x.s.TaxRate / 100m) : 1m;
                        return Math.Round(x.i.LineTotal * ratio * taxRatio, 2, MidpointRounding.AwayFromZero);
                    });
                    decimal cogs = g.Sum(x => Math.Round(Math.Max(0m, x.i.Quantity - x.i.ReturnedQuantity) * x.i.UnitCost, 2));
                    return new { g.Key.ProductCode, g.Key.ProductName, Qty = qty, Rev = rev, Cogs = cogs, Profit = rev - cogs, Orders = g.Select(x => x.s.SaleId).Distinct().Count() };
                })
                .Where(x => string.IsNullOrEmpty(term) || x.ProductName.Contains(term, StringComparison.OrdinalIgnoreCase) || x.ProductCode.Contains(term, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(x => x.Rev)
                .ToList();

            return new(
                "Sales by Product Report",
                new()
                {
                    new("Products Sold", grouped.Count.ToString("#,##0")),
                    new("Total Units", grouped.Sum(x => x.Qty).ToString("#,##0.##")),
                    new("Net Revenue (ex-VAT)", "₱" + grouped.Sum(x => x.Rev).ToString("#,##0.00")),
                    new("Gross Profit", "₱" + grouped.Sum(x => x.Profit).ToString("#,##0.00"))
                },
                grouped.Select(x => new ReportChartBarDto(x.ProductName, x.Rev)).Take(10).ToList(),
                new()
                {
                    new("sku", "SKU"), new("name", "Product"), new("orders", "Tx Count"),
                    new("qty", "Units Sold"), new("rev", "Net Revenue"), new("cogs", "COGS"),
                    new("profit", "Gross Profit"), new("margin", "Margin %")
                },
                grouped.Select(x => new Dictionary<string, string>
                {
                    ["sku"] = x.ProductCode,
                    ["name"] = x.ProductName,
                    ["orders"] = x.Orders.ToString("#,##0"),
                    ["qty"] = x.Qty.ToString("0.##"),
                    ["rev"] = x.Rev.ToString("#,##0.00"),
                    ["cogs"] = x.Cogs.ToString("#,##0.00"),
                    ["profit"] = x.Profit.ToString("#,##0.00"),
                    ["margin"] = x.Rev > 0 ? Math.Round(x.Profit * 100m / x.Rev, 2).ToString("0.##") + "%" : "0%"
                }).ToList());
        }

        public static async Task<ReportResultDto> BuildSalesByEmployeeAsync(
            TenantErpDbContext db, DateTime fromUtc, DateTime toUtc, string term, int? branchId)
        {
            var salesQ = db.Sales.AsNoTracking()
                .Where(s => s.SaleDate >= fromUtc && s.SaleDate < toUtc && s.Status != SaleStatus.Voided);
            if (branchId.HasValue) salesQ = salesQ.Where(s => s.BranchId == branchId.Value);
            var list = await salesQ.ToListAsync();

            var grouped = list.GroupBy(s => string.IsNullOrWhiteSpace(s.CashierName) ? "System" : s.CashierName)
                .Select(g => new
                {
                    Employee = g.Key,
                    Count = g.Count(),
                    Gross = g.Sum(x => x.Total),
                    Refunds = g.Sum(x => x.RefundedAmount),
                    Net = g.Sum(x => x.Total - x.RefundedAmount),
                    AvgTicket = g.Count() > 0 ? Math.Round(g.Sum(x => x.Total - x.RefundedAmount) / g.Count(), 2) : 0m
                })
                .Where(x => string.IsNullOrEmpty(term) || x.Employee.Contains(term, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(x => x.Net).ToList();

            return new(
                "Sales by Employee / Cashier Report",
                new()
                {
                    new("Active Cashiers", grouped.Count.ToString("#,##0")),
                    new("Transactions", grouped.Sum(x => x.Count).ToString("#,##0")),
                    new("Total Net Sales", "₱" + grouped.Sum(x => x.Net).ToString("#,##0.00")),
                    new("Top Performer", grouped.FirstOrDefault()?.Employee ?? "—")
                },
                grouped.Select(x => new ReportChartBarDto(x.Employee, x.Net)).Take(10).ToList(),
                new()
                {
                    new("emp", "Cashier / Employee"), new("cnt", "Sales #"), new("gross", "Gross Total"),
                    new("ref", "Refunds"), new("net", "Net Sales"), new("avg", "Avg Ticket")
                },
                grouped.Select(x => new Dictionary<string, string>
                {
                    ["emp"] = x.Employee, ["cnt"] = x.Count.ToString("#,##0"),
                    ["gross"] = x.Gross.ToString("#,##0.00"), ["ref"] = x.Refunds.ToString("#,##0.00"),
                    ["net"] = x.Net.ToString("#,##0.00"), ["avg"] = x.AvgTicket.ToString("#,##0.00")
                }).ToList());
        }

        public static async Task<ReportResultDto> BuildSalesByBranchAsync(
            TenantErpDbContext db, DateTime fromUtc, DateTime toUtc, string term, int? branchId = null)
        {
            var branches = await db.Branches.AsNoTracking().ToDictionaryAsync(b => b.BranchId);
            var salesQ = db.Sales.AsNoTracking()
                .Where(s => s.SaleDate >= fromUtc && s.SaleDate < toUtc && s.Status != SaleStatus.Voided);
            if (branchId.HasValue) salesQ = salesQ.Where(s => s.BranchId == branchId.Value);
            var sales = await salesQ.ToListAsync();

            var grouped = sales.GroupBy(s => s.BranchId)
                .Select(g =>
                {
                    string name = g.Key.HasValue && branches.TryGetValue(g.Key.Value, out var br)
                        ? $"{br.BranchCode} — {br.BranchName}"
                        : "Head Office / Unassigned";
                    return new { Branch = name, Count = g.Count(), Gross = g.Sum(x => x.Total), Refunds = g.Sum(x => x.RefundedAmount), Net = g.Sum(x => x.Total - x.RefundedAmount), Tax = g.Sum(x => x.TaxAmount) };
                })
                .Where(x => string.IsNullOrEmpty(term) || x.Branch.Contains(term, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(x => x.Net).ToList();

            return new(
                "Sales by Branch Report",
                new()
                {
                    new("Branches Reporting", grouped.Count.ToString("#,##0")),
                    new("Transactions", grouped.Sum(x => x.Count).ToString("#,##0")),
                    new("Total Net Sales", "₱" + grouped.Sum(x => x.Net).ToString("#,##0.00")),
                    new("Output VAT", "₱" + grouped.Sum(x => x.Tax).ToString("#,##0.00"))
                },
                grouped.Select(x => new ReportChartBarDto(x.Branch, x.Net)).Take(10).ToList(),
                new() { new("branch", "Branch"), new("cnt", "Sales #"), new("gross", "Gross"), new("ref", "Refunds"), new("tax", "Output VAT"), new("net", "Net Sales") },
                grouped.Select(x => new Dictionary<string, string>
                {
                    ["branch"] = x.Branch, ["cnt"] = x.Count.ToString("#,##0"),
                    ["gross"] = x.Gross.ToString("#,##0.00"), ["ref"] = x.Refunds.ToString("#,##0.00"),
                    ["tax"] = x.Tax.ToString("#,##0.00"), ["net"] = x.Net.ToString("#,##0.00")
                }).ToList());
        }

        public static async Task<ReportResultDto> BuildLowStockReportAsync(TenantErpDbContext db, string term, int? branchId = null)
        {
            var raw = branchId.HasValue
                ? await (
                    from p in db.Products.AsNoTracking()
                    join bi in db.BranchInventories.AsNoTracking().Where(x => x.BranchId == branchId.Value) on p.ProductId equals bi.ProductId into binvs
                    from bi in binvs.DefaultIfEmpty()
                    join inv in db.Inventories.AsNoTracking() on p.ProductId equals inv.ProductId into invs
                    from inv in invs.DefaultIfEmpty()
                    where p.IsActive
                    select new
                    {
                        p.ProductCode,
                        p.ProductName,
                        Qty = bi != null ? bi.QuantityOnHand : 0m,
                        Reorder = (bi != null && bi.ReorderLevel > 0) ? bi.ReorderLevel : (inv != null ? inv.ReorderLevel : 0m),
                        p.CostPrice,
                        p.AverageCost
                    }).ToListAsync()
                : await (
                    from p in db.Products.AsNoTracking()
                    join i in db.Inventories.AsNoTracking() on p.ProductId equals i.ProductId into invs
                    from i in invs.DefaultIfEmpty()
                    where p.IsActive
                    select new { p.ProductCode, p.ProductName, Qty = i != null ? i.QuantityOnHand : 0m, Reorder = i != null ? i.ReorderLevel : 0m, p.CostPrice, p.AverageCost })
                    .ToListAsync();

            var data = raw.Where(x => x.Qty <= x.Reorder).OrderBy(x => x.Qty - x.Reorder).ToList();

            if (!string.IsNullOrEmpty(term))
                data = data.Where(x => x.ProductCode.Contains(term, StringComparison.OrdinalIgnoreCase) || x.ProductName.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();

            return new(
                "Low Stock & Reorder Alert Report",
                new()
                {
                    new("Alert Items", data.Count.ToString("#,##0")),
                    new("Out of Stock", data.Count(x => x.Qty <= 0).ToString("#,##0")),
                    new("Below Reorder", data.Count(x => x.Qty > 0).ToString("#,##0")),
                    new("Shortage Units", data.Sum(x => Math.Max(0m, x.Reorder - x.Qty)).ToString("#,##0.##"))
                },
                data.Take(10).Select(x => new ReportChartBarDto(x.ProductName, Math.Max(1m, x.Reorder - x.Qty))).ToList(),
                new() { new("sku", "SKU"), new("name", "Product"), new("qoh", "On Hand"), new("reorder", "Reorder Level"), new("short", "Shortage"), new("status", "Alert") },
                data.Select(x => new Dictionary<string, string>
                {
                    ["sku"] = x.ProductCode, ["name"] = x.ProductName, ["qoh"] = x.Qty.ToString("0.##"),
                    ["reorder"] = x.Reorder.ToString("0.##"),
                    ["short"] = Math.Max(0m, x.Reorder - x.Qty).ToString("0.##"),
                    ["status"] = x.Qty <= 0 ? "Out of Stock" : "Low Stock"
                }).ToList());
        }

        public static async Task<ReportResultDto> BuildProductProfitabilityReportAsync(
            TenantErpDbContext db, DateTime fromUtc, DateTime toUtc, string term, int? branchId)
        {
            var list = await new FinanceService(db).GetProductProfitabilityAsync(fromUtc, toUtc, branchId);
            if (!string.IsNullOrEmpty(term))
                list = list.Where(x => x.ProductCode.Contains(term, StringComparison.OrdinalIgnoreCase) || x.ProductName.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();

            return new(
                "Product Costing & Profitability Report",
                new()
                {
                    new("Active Products", list.Count.ToString("#,##0")),
                    new("Sales Revenue", "₱" + list.Sum(x => x.TotalSalesRevenue).ToString("#,##0.00")),
                    new("Total COGS", "₱" + list.Sum(x => x.TotalCogs).ToString("#,##0.00")),
                    new("Gross Profit", "₱" + list.Sum(x => x.GrossProfit).ToString("#,##0.00"))
                },
                list.Take(10).Select(x => new ReportChartBarDto(x.ProductName, Math.Max(0m, x.GrossProfit))).ToList(),
                new() { new("sku", "SKU"), new("name", "Product"), new("cost", "WAC Cost"), new("price", "Selling"), new("profitUnit", "Profit/Unit"), new("margin", "Margin %"), new("sold", "Units"), new("gross", "Gross Profit") },
                list.Select(x => new Dictionary<string, string>
                {
                    ["sku"] = x.ProductCode, ["name"] = x.ProductName, ["cost"] = x.CurrentInventoryCost.ToString("#,##0.00"),
                    ["price"] = x.SellingPrice.ToString("#,##0.00"), ["profitUnit"] = x.ProfitPerUnit.ToString("#,##0.00"),
                    ["margin"] = $"{x.ProfitMarginPercent:0.##}%", ["sold"] = x.UnitsSold.ToString("0.##"),
                    ["gross"] = x.GrossProfit.ToString("#,##0.00")
                }).ToList());
        }

        public static async Task<ReportResultDto> BuildSupplierPurchasesReportAsync(
            TenantErpDbContext db, DateTime fromUtc, DateTime toUtc, string term, int? branchId = null)
        {
            var q = db.PurchaseOrders.AsNoTracking()
                .Where(p => p.OrderDate >= fromUtc && p.OrderDate < toUtc && p.Status != PurchaseOrderStatus.Cancelled && p.Status != PurchaseOrderStatus.Rejected);
            if (branchId.HasValue) q = q.Where(p => p.BranchId == branchId.Value);
            var pos = await q.ToListAsync();

            var grouped = pos.GroupBy(p => new { p.SupplierId, p.SupplierName })
                .Select(g => new
                {
                    g.Key.SupplierName,
                    Orders = g.Count(),
                    ReceivedOrders = g.Count(x => x.Status == PurchaseOrderStatus.Received),
                    TotalSpend = g.Sum(x => x.TotalAmount),
                    InputVat = g.Sum(x => x.InputVatAmount)
                })
                .Where(x => string.IsNullOrEmpty(term) || x.SupplierName.Contains(term, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(x => x.TotalSpend).ToList();

            return new(
                "Supplier Purchases Report",
                new()
                {
                    new("Suppliers", grouped.Count.ToString("#,##0")),
                    new("Purchase Orders", grouped.Sum(x => x.Orders).ToString("#,##0")),
                    new("Total Purchases", "₱" + grouped.Sum(x => x.TotalSpend).ToString("#,##0.00")),
                    new("Input VAT", "₱" + grouped.Sum(x => x.InputVat).ToString("#,##0.00"))
                },
                grouped.Take(10).Select(x => new ReportChartBarDto(x.SupplierName, x.TotalSpend)).ToList(),
                new() { new("sup", "Supplier"), new("po", "PO Count"), new("rec", "Fully Received"), new("vat", "Input VAT"), new("tot", "Total Purchases") },
                grouped.Select(x => new Dictionary<string, string>
                {
                    ["sup"] = x.SupplierName, ["po"] = x.Orders.ToString("#,##0"), ["rec"] = x.ReceivedOrders.ToString("#,##0"),
                    ["vat"] = x.InputVat.ToString("#,##0.00"), ["tot"] = x.TotalSpend.ToString("#,##0.00")
                }).ToList());
        }

        public static async Task<ReportResultDto> BuildPurchaseCostHistoryReportAsync(
            TenantErpDbContext db, DateTime fromUtc, DateTime toUtc, string term, int? branchId = null)
        {
            var q = db.ProductCostHistories.AsNoTracking()
                .Where(h => h.RecordedAt >= fromUtc && h.RecordedAt < toUtc);
            if (branchId.HasValue) q = q.Where(h => h.BranchId == branchId.Value);
            var list = await q
                .OrderByDescending(h => h.RecordedAt)
                .ToListAsync();
            if (!string.IsNullOrEmpty(term))
                list = list.Where(h => h.ProductName.Contains(term, StringComparison.OrdinalIgnoreCase) || h.PoNumber.Contains(term, StringComparison.OrdinalIgnoreCase) || h.SupplierName.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();

            return new(
                "Purchase Cost & Landed Valuation History",
                new()
                {
                    new("Cost Entries", list.Count.ToString("#,##0")),
                    new("Units Received", list.Sum(x => x.ReceivedQuantity).ToString("#,##0.##")),
                    new("Addtl Freight/Fees", "₱" + list.Sum(x => x.AdditionalAcquisitionCost).ToString("#,##0.00")),
                    new("Avg Unit ex-VAT", "₱" + (list.Count > 0 ? list.Average(x => x.UnitCostExVat) : 0m).ToString("#,##0.00"))
                },
                list.Take(10).Select(x => new ReportChartBarDto(x.ProductCode, x.NewAverageCost)).ToList(),
                new() { new("date", "Received"), new("prod", "Product"), new("sup", "Supplier"), new("po", "PO #"), new("qty", "Qty"), new("pu", "PO Cost"), new("add", "Addtl Cost"), new("prev", "Prev Avg"), new("next", "New Avg") },
                list.Select(x => new Dictionary<string, string>
                {
                    ["date"] = x.RecordedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                    ["prod"] = $"{x.ProductCode} — {x.ProductName}", ["sup"] = x.SupplierName,
                    ["po"] = $"{x.PoNumber} / {x.ReceiptNumber}", ["qty"] = x.ReceivedQuantity.ToString("0.##"),
                    ["pu"] = x.PurchaseUnitCost.ToString("#,##0.00"), ["add"] = x.AdditionalAcquisitionCost.ToString("#,##0.00"),
                    ["prev"] = x.PreviousAverageCost.ToString("#,##0.00"), ["next"] = x.NewAverageCost.ToString("#,##0.00")
                }).ToList());
        }

        public static async Task<ReportResultDto> BuildFinanceCategoryReportAsync(
            TenantErpDbContext db, string txType, DateTime fromUtc, DateTime toUtc, string term, int? branchId)
        {
            bool isIncome = txType == FinancialTransactionTypes.Income;
            var q = db.FinancialTransactions.AsNoTracking()
                .Where(t => t.TransactionDate >= fromUtc && t.TransactionDate < toUtc && t.TransactionType == txType);
            if (isIncome) q = q.Where(t => t.SourceType != FinanceService.SourcePaymentAr);
            else q = q.Where(t => t.SourceType != FinanceService.SourcePaymentAp);
            if (branchId.HasValue) q = q.Where(t => t.BranchId == branchId.Value);

            var list = await q.ToListAsync();
            var grouped = list.GroupBy(t => t.Category)
                .Select(g => new { Category = g.Key, Count = g.Count(), Total = g.Sum(x => x.Amount) })
                .Where(x => string.IsNullOrEmpty(term) || x.Category.Contains(term, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(x => x.Total).ToList();

            decimal grand = grouped.Sum(x => x.Total);
            return new(
                isIncome ? "Income Breakdown Report" : "Expense Breakdown Report",
                new()
                {
                    new("Categories", grouped.Count.ToString("#,##0")),
                    new("Entries", grouped.Sum(x => x.Count).ToString("#,##0")),
                    new(isIncome ? "Total Revenue" : "Total Expenses", "₱" + grand.ToString("#,##0.00")),
                    new("Top Category", grouped.FirstOrDefault()?.Category ?? "—")
                },
                grouped.Take(10).Select(x => new ReportChartBarDto(x.Category, Math.Abs(x.Total))).ToList(),
                new() { new("cat", "Category"), new("cnt", "Transactions"), new("tot", "Amount (₱)"), new("share", "Share %") },
                grouped.Select(x => new Dictionary<string, string>
                {
                    ["cat"] = x.Category,
                    ["cnt"] = x.Count.ToString("#,##0"),
                    ["tot"] = x.Total.ToString("#,##0.00"),
                    ["share"] = grand != 0 ? Math.Round(x.Total * 100m / grand, 2).ToString("0.##") + "%" : "0%"
                }).ToList());
        }

        public static async Task<ReportResultDto> BuildFinancialStatementReportAsync(
            TenantErpDbContext db, string reportKind, DateTime fromUtc, DateTime toUtc, int? branchId = null)
        {
            var st = await new FinanceService(db).GetFinancialStatementsAsync(fromUtc, toUtc, 480, branchId);
            bool isIncomeStmt = reportKind == "income_statement";

            var lines = isIncomeStmt
                ? new List<(string Section, string Item, decimal Val)>
                {
                    ("REVENUE", "Gross Sales Revenue (ex-VAT)", st.GrossSalesRevenue),
                    ("REVENUE", "Less: Sales Returns & Voids", -st.SalesReturnsAndVoids),
                    ("REVENUE", "Net Sales Revenue", st.NetSalesRevenue),
                    ("REVENUE", "Other Operating / Service Income", st.OtherIncome),
                    ("REVENUE", "Total Revenue", st.TotalRevenue),
                    ("COST", "Cost of Goods Sold (COGS)", -st.CostOfGoodsSold),
                    ("PROFIT", "Gross Profit", st.GrossProfit),
                    ("EXPENSE", "Operating Expenses", -st.OperatingExpenses),
                    ("EXPENSE", "Payroll Expenses (Gross + ER Contrib)", -st.PayrollExpenses),
                    ("PROFIT", "Operating Income (EBIT)", st.OperatingIncome),
                    ("TAX", $"Corporate Income Tax ({st.TaxRatePercent:0.##}%)", -st.IncomeTaxExpense),
                    ("PROFIT", "Net Income After Tax", st.NetIncomeAfterTax)
                }
                : new List<(string Section, string Item, decimal Val)>
                {
                    ("INFLOW", "Cash Received (Sales & AR Collections)", st.CashFromSalesAndAr),
                    ("OUTFLOW", "Cash Paid for Operating Expenses & AP", -st.CashPaidForExpensesAndAp),
                    ("OUTFLOW", "Cash Paid for Payroll", -st.CashPaidForPayroll),
                    ("OUTFLOW", "Cash Paid for Inventory Purchases", -st.CashPaidForInventoryPurchases),
                    ("OUTFLOW", "Cash Paid for Taxes (VAT & Income Tax)", -st.CashPaidForTaxes),
                    ("NET CASH", "Net Cash Flow (Period)", st.NetCashFlowPeriod),
                    ("BALANCE", "Ending Cash & Bank Balance", st.CashAndBankBalance)
                };

            var cards = isIncomeStmt
                ? new List<ReportSummaryCardDto>
                {
                    new("Total Revenue", "₱" + st.TotalRevenue.ToString("#,##0.00")),
                    new("COGS", "₱" + st.CostOfGoodsSold.ToString("#,##0.00")),
                    new("Gross Profit", "₱" + st.GrossProfit.ToString("#,##0.00")),
                    new("Net Income", "₱" + st.NetIncomeAfterTax.ToString("#,##0.00"))
                }
                : new List<ReportSummaryCardDto>
                {
                    new("Cash Inflow", "₱" + st.CashFromSalesAndAr.ToString("#,##0.00")),
                    new("Operating & AP Out", "₱" + st.CashPaidForExpensesAndAp.ToString("#,##0.00")),
                    new("Net Cash Flow", "₱" + st.NetCashFlowPeriod.ToString("#,##0.00")),
                    new("Cash Balance", "₱" + st.CashAndBankBalance.ToString("#,##0.00"))
                };

            return new(
                isIncomeStmt ? "Income Statement (Profit & Loss)" : "Cash Flow Statement",
                cards,
                lines.Select(l => new ReportChartBarDto(l.Item, Math.Abs(l.Val))).Take(8).ToList(),
                new() { new("sec", "Section"), new("item", "Line Item"), new("amt", "Amount (₱)") },
                lines.Select(l => new Dictionary<string, string>
                {
                    ["sec"] = l.Section, ["item"] = l.Item, ["amt"] = l.Val.ToString("#,##0.00")
                }).ToList());
        }

        public static async Task<ReportResultDto> BuildAgingReportAsync(TenantErpDbContext db, string targetType, string term, int? branchId = null)
        {
            var aging = await new FinanceService(db).GetAgingAsync(targetType, branchId);
            var items = aging.Items;
            if (!string.IsNullOrEmpty(term))
                items = items.Where(x => x.ReferenceNumber.Contains(term, StringComparison.OrdinalIgnoreCase) || x.PartyName.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();

            string label = targetType == "AR" ? "Accounts Receivable" : "Accounts Payable";
            return new(
                $"{label} Aging & Overdue Report",
                new()
                {
                    new("Total Outstanding", "₱" + aging.TotalOutstanding.ToString("#,##0.00")),
                    new("Current (On Time)", "₱" + aging.Current.ToString("#,##0.00")),
                    new("Overdue Count", aging.OverdueCount.ToString("#,##0")),
                    new("90+ Days Overdue", "₱" + aging.Days90Plus.ToString("#,##0.00"))
                },
                new()
                {
                    new("Current", aging.Current), new("1-30 Days", aging.Days1To30),
                    new("31-60 Days", aging.Days31To60), new("61-90 Days", aging.Days61To90),
                    new("90+ Days", aging.Days90Plus)
                },
                new() { new("ref", "Ref #"), new("party", targetType == "AR" ? "Customer" : "Supplier"), new("terms", "Terms"), new("due", "Due Date"), new("days", "Days Overdue"), new("bucket", "Bucket"), new("bal", "Balance"), new("status", "Status") },
                items.Select(x => new Dictionary<string, string>
                {
                    ["ref"] = x.ReferenceNumber, ["party"] = x.PartyName, ["terms"] = x.PaymentTerms ?? "—",
                    ["due"] = x.DueDate.ToLocalTime().ToString("yyyy-MM-dd"), ["days"] = x.DaysOverdue.ToString("#,##0"),
                    ["bucket"] = x.AgingBucket, ["bal"] = x.Balance.ToString("#,##0.00"), ["status"] = x.Status
                }).ToList());
        }

        public static async Task<ReportResultDto> BuildBranchProfitabilityReportAsync(
            TenantErpDbContext db, DateTime fromUtc, DateTime toUtc, string term, int? branchId = null)
        {
            var list = await new FinanceService(db).GetBranchProfitabilityAsync(fromUtc, toUtc);
            if (branchId.HasValue)
                list = list.Where(x => x.BranchId == branchId.Value).ToList();
            if (!string.IsNullOrEmpty(term))
                list = list.Where(x => x.BranchName.Contains(term, StringComparison.OrdinalIgnoreCase) || x.BranchCode.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();

            return new(
                "Branch Profitability & Shared Expense Allocation Report",
                new()
                {
                    new("Branches", list.Count.ToString("#,##0")),
                    new("Branch Revenue", "₱" + list.Sum(x => x.TotalRevenue).ToString("#,##0.00")),
                    new("Branch Gross Profit", "₱" + list.Sum(x => x.GrossProfit).ToString("#,##0.00")),
                    new("Net Profit", "₱" + list.Sum(x => x.NetProfit).ToString("#,##0.00"))
                },
                list.Select(x => new ReportChartBarDto(x.BranchName, x.NetProfit)).Take(10).ToList(),
                new() { new("code", "Code"), new("branch", "Branch"), new("rev", "Revenue"), new("cogs", "COGS"), new("opex", "Direct OpEx"), new("pay", "Payroll"), new("shared", "Shared Alloc"), new("net", "Net Profit"), new("margin", "Margin %") },
                list.Select(x => new Dictionary<string, string>
                {
                    ["code"] = x.BranchCode, ["branch"] = x.BranchName, ["rev"] = x.TotalRevenue.ToString("#,##0.00"),
                    ["cogs"] = x.CostOfGoodsSold.ToString("#,##0.00"), ["opex"] = x.OperatingExpenses.ToString("#,##0.00"),
                    ["pay"] = x.PayrollExpenses.ToString("#,##0.00"), ["shared"] = x.AllocatedSharedExpenses.ToString("#,##0.00"),
                    ["net"] = x.NetProfit.ToString("#,##0.00"), ["margin"] = $"{x.ProfitMarginPercent:0.##}%"
                }).ToList());
        }

        public static async Task<ReportResultDto> BuildEmployeeLifecycleReportAsync(
            TenantErpDbContext db, string reportType, DateTime fromUtc, DateTime toUtc, string term)
        {
            bool onlyTerminations = reportType == "termination_history";
            var rowsRaw = await (
                from h in db.EmploymentHistories.AsNoTracking()
                join e in db.Employees.AsNoTracking() on h.EmployeeId equals e.EmployeeId
                where h.EventDate >= fromUtc && h.EventDate < toUtc
                orderby h.EventDate descending
                select new { h, e.EmployeeCode, e.FullName }).ToListAsync();

            var filtered = rowsRaw.Where(x => onlyTerminations
                ? (x.h.EventType is "Termination" or "Resignation" or "Deactivated")
                : (reportType == "hiring_history" ? x.h.EventType == "Hired" : true)).ToList();

            if (!string.IsNullOrEmpty(term))
                filtered = filtered.Where(x => x.FullName.Contains(term, StringComparison.OrdinalIgnoreCase) || x.EmployeeCode.Contains(term, StringComparison.OrdinalIgnoreCase) || (x.h.TerminationReason?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false)).ToList();

            return new(
                onlyTerminations ? "Employee Termination & Separation Report" : "Employee Hiring History Report",
                new()
                {
                    new("Events", filtered.Count.ToString("#,##0")),
                    new("Hires", filtered.Count(x => x.h.EventType == "Hired").ToString("#,##0")),
                    new("Separations", filtered.Count(x => x.h.EventType is "Termination" or "Resignation").ToString("#,##0")),
                    new("Unique Employees", filtered.Select(x => x.h.EmployeeId).Distinct().Count().ToString("#,##0"))
                },
                filtered.GroupBy(x => x.h.DepartmentName ?? "Unassigned").Select(g => new ReportChartBarDto(g.Key, g.Count())).ToList(),
                new() { new("date", "Event Date"), new("code", "Emp ID"), new("name", "Employee"), new("evt", "Event"), new("dept", "Department"), new("pos", "Position"), new("reason", "Reason / Notes"), new("by", "Processed / Appr") },
                filtered.Select(x => new Dictionary<string, string>
                {
                    ["date"] = x.h.EventDate.ToLocalTime().ToString("yyyy-MM-dd"),
                    ["code"] = x.EmployeeCode, ["name"] = x.FullName, ["evt"] = x.h.EventType,
                    ["dept"] = x.h.DepartmentName ?? "—", ["pos"] = x.h.Position ?? "—",
                    ["reason"] = !string.IsNullOrWhiteSpace(x.h.TerminationReason) ? $"{x.h.TerminationReason}: {x.h.Explanation}" : (x.h.Notes ?? "—"),
                    ["by"] = string.IsNullOrWhiteSpace(x.h.ApprovedBy) ? (x.h.ProcessedBy ?? x.h.RecordedBy ?? "System") : $"{x.h.ProcessedBy ?? x.h.RecordedBy} (Appr: {x.h.ApprovedBy})"
                }).ToList());
        }

        public static async Task<ReportResultDto> BuildEmployeesByGroupAsync(
            TenantErpDbContext db, bool byBranch, string term)
        {
            var emps = await db.Employees.AsNoTracking().Where(e => e.IsActive).ToListAsync();
            var grouped = emps.GroupBy(e => byBranch ? (e.BranchName ?? "Head Office / Unassigned") : (e.DepartmentName ?? "Unassigned"))
                .Select(g => new { Group = g.Key, Headcount = g.Count(), TotalBasic = g.Sum(e => e.BasicSalary), TotalAllow = g.Sum(e => e.DefaultAllowance) })
                .Where(x => string.IsNullOrEmpty(term) || x.Group.Contains(term, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(x => x.Headcount).ToList();

            return new(
                byBranch ? "Active Employees per Branch Report" : "Active Employees per Department Report",
                new()
                {
                    new(byBranch ? "Branches" : "Departments", grouped.Count.ToString("#,##0")),
                    new("Total Active Staff", grouped.Sum(x => x.Headcount).ToString("#,##0")),
                    new("Monthly Base Payroll", "₱" + grouped.Sum(x => x.TotalBasic).ToString("#,##0.00")),
                    new("Total Allowances", "₱" + grouped.Sum(x => x.TotalAllow).ToString("#,##0.00"))
                },
                grouped.Select(x => new ReportChartBarDto(x.Group, x.Headcount)).ToList(),
                new() { new("grp", byBranch ? "Branch" : "Department"), new("cnt", "Headcount"), new("sal", "Base Salary Total"), new("allow", "Allowances") },
                grouped.Select(x => new Dictionary<string, string>
                {
                    ["grp"] = x.Group, ["cnt"] = x.Headcount.ToString("#,##0"),
                    ["sal"] = x.TotalBasic.ToString("#,##0.00"), ["allow"] = x.TotalAllow.ToString("#,##0.00")
                }).ToList());
        }

        public static async Task<ReportResultDto> BuildPayrollStatutoryReportAsync(
            TenantErpDbContext db, string reportType, DateTime fromUtc, DateTime toUtc, string term, int? branchId)
        {
            var q = db.PayrollPeriods.AsNoTracking().Include(p => p.Records)
                .Where(p => p.StartDate >= fromUtc.Date && p.StartDate <= toUtc.Date);
            if (branchId.HasValue) q = q.Where(p => p.BranchId == branchId.Value);

            var periods = await q.OrderByDescending(p => p.StartDate).ToListAsync();
            var empIds = await db.Employees.AsNoTracking().ToDictionaryAsync(e => e.EmployeeId);

            var lines = periods.SelectMany(p => p.Records.Select(r => new { Period = p, Rec = r }))
                .Where(x => string.IsNullOrEmpty(term) || x.Rec.EmployeeName.Contains(term, StringComparison.OrdinalIgnoreCase) || x.Period.PeriodCode.Contains(term, StringComparison.OrdinalIgnoreCase))
                .ToList();

            string title = reportType switch
            {
                "sss_contributions" => "SSS Employee & Employer Contributions Report",
                "philhealth_contributions" => "PhilHealth Contributions Remittance Report",
                "pagibig_contributions" => "Pag-IBIG (HDMF) Contributions Report",
                "withholding_tax" => "BIR Withholding Tax Summary Report",
                _ => "Payroll Deductions & Contributions Breakdown"
            };

            decimal metricSum(Func<PayrollRecord, decimal> sel) => lines.Sum(x => sel(x.Rec));
            var cards = new List<ReportSummaryCardDto>
            {
                new("Payroll Records", lines.Count.ToString("#,##0")),
                new("SSS Total (EE+ER+EC)", "₱" + metricSum(r => r.SssEmployee + r.SssEmployer + r.EcEmployer).ToString("#,##0.00")),
                new("PhilHealth + Pag-IBIG", "₱" + metricSum(r => r.PhilHealthEmployee + r.PhilHealthEmployer + r.PagIbigEmployee + r.PagIbigEmployer).ToString("#,##0.00")),
                new("BIR WHT + Loans", "₱" + metricSum(r => r.WithholdingTax + r.LoanDeductions).ToString("#,##0.00"))
            };

            var chart = periods.Select(p => new ReportChartBarDto(p.PeriodCode, reportType switch
            {
                "sss_contributions" => p.Records.Sum(r => r.SssEmployee + r.SssEmployer + r.EcEmployer),
                "philhealth_contributions" => p.Records.Sum(r => r.PhilHealthEmployee + r.PhilHealthEmployer),
                "pagibig_contributions" => p.Records.Sum(r => r.PagIbigEmployee + r.PagIbigEmployer),
                "withholding_tax" => p.Records.Sum(r => r.WithholdingTax),
                _ => p.TotalEmployeeContributions + p.TotalWithholdingTax + p.TotalLoanDeductions
            })).Take(10).ToList();

            var cols = new List<ReportColumn>
            {
                new("period", "Period"), new("emp", "Employee"), new("govid", "Gov ID #"),
                new("ee", "EE Share"), new("er", "ER Share"), new("wht", "WHT Tax"),
                new("loans", "Loans"), new("tot", "Total Impact")
            };

            var rows = lines.Select(x =>
            {
                empIds.TryGetValue(x.Rec.EmployeeId, out var emp);
                decimal ee = reportType switch
                {
                    "sss_contributions" => x.Rec.SssEmployee,
                    "philhealth_contributions" => x.Rec.PhilHealthEmployee,
                    "pagibig_contributions" => x.Rec.PagIbigEmployee,
                    "withholding_tax" => x.Rec.WithholdingTax,
                    _ => x.Rec.TotalEmployeeContributions
                };
                decimal er = reportType switch
                {
                    "sss_contributions" => x.Rec.SssEmployer + x.Rec.EcEmployer,
                    "philhealth_contributions" => x.Rec.PhilHealthEmployer,
                    "pagibig_contributions" => x.Rec.PagIbigEmployer,
                    "withholding_tax" => 0m,
                    _ => x.Rec.TotalEmployerContributions
                };
                string govId = reportType switch
                {
                    "sss_contributions" => emp?.SssNumber ?? "—",
                    "philhealth_contributions" => emp?.PhilHealthNumber ?? "—",
                    "pagibig_contributions" => emp?.PagIbigNumber ?? "—",
                    "withholding_tax" => emp?.TinNumber ?? "—",
                    _ => emp?.TinNumber ?? emp?.SssNumber ?? "—"
                };
                return new Dictionary<string, string>
                {
                    ["period"] = x.Period.PeriodCode,
                    ["emp"] = $"{x.Rec.EmployeeCode} — {x.Rec.EmployeeName}",
                    ["govid"] = govId,
                    ["ee"] = ee.ToString("#,##0.00"),
                    ["er"] = er.ToString("#,##0.00"),
                    ["wht"] = x.Rec.WithholdingTax.ToString("#,##0.00"),
                    ["loans"] = x.Rec.LoanDeductions.ToString("#,##0.00"),
                    ["tot"] = (ee + er + (reportType == "payroll_deductions" ? x.Rec.WithholdingTax + x.Rec.LoanDeductions : 0m)).ToString("#,##0.00")
                };
            }).ToList();

            return new(title, cards, chart, cols, rows);
        }

        public static async Task<ReportResultDto> BuildPayrollWorkflowReportAsync(
            TenantErpDbContext db, bool unreleasedOnly, DateTime fromUtc, DateTime toUtc, string term, int? branchId = null)
        {
            var q = db.PayrollPeriods.AsNoTracking().Where(p => p.CreatedAt >= fromUtc && p.CreatedAt < toUtc);
            if (branchId.HasValue) q = q.Where(p => p.BranchId == branchId.Value || p.BranchId == null);
            if (unreleasedOnly)
                q = q.Where(p => p.Status != PayrollStatus.Released && p.Status != PayrollStatus.Finalized && p.Status != PayrollStatus.Rejected);

            var periods = await q.OrderByDescending(p => p.CreatedAt).ToListAsync();
            if (!string.IsNullOrEmpty(term))
                periods = periods.Where(p => p.PeriodCode.Contains(term, StringComparison.OrdinalIgnoreCase) || p.Status.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();

            return new(
                unreleasedOnly ? "Unreleased Payroll Report" : "Payroll Approval & Release History",
                new()
                {
                    new("Payroll Periods", periods.Count.ToString("#,##0")),
                    new("Awaiting Admin", periods.Count(p => p.Status == PayrollStatus.PendingAdminApproval).ToString("#,##0")),
                    new("Awaiting Finance", periods.Count(p => p.Status == PayrollStatus.PendingFinanceRelease).ToString("#,##0")),
                    new("Net Value", "₱" + periods.Sum(p => p.TotalNet).ToString("#,##0.00"))
                },
                periods.Select(p => new ReportChartBarDto(p.PeriodCode, p.TotalNet)).Take(10).ToList(),
                new() { new("code", "Period"), new("freq", "Cycle"), new("gross", "Gross"), new("net", "Net Pay"), new("prep", "Prepared By"), new("appr", "Approved By"), new("rel", "Released By"), new("status", "Status") },
                periods.Select(p => new Dictionary<string, string>
                {
                    ["code"] = p.PeriodCode, ["freq"] = p.PayFrequency,
                    ["gross"] = p.TotalGross.ToString("#,##0.00"), ["net"] = p.TotalNet.ToString("#,##0.00"),
                    ["prep"] = p.ComputedBy ?? "—", ["appr"] = p.ApprovedBy ?? "—",
                    ["rel"] = p.ReleasedBy ?? p.FinalizedBy ?? "Pending", ["status"] = p.Status
                }).ToList());
        }

        public static async Task<ReportResultDto> BuildApprovalReportAsync(
            TenantErpDbContext db, string[] enabledModules, bool isAdminOrAbove,
            DateTime fromUtc, DateTime toUtc, int? branchId, string term, string? moduleFilter = null)
        {
            var svc = new ApprovalService();
            var summary = await svc.GetSummaryAsync(db, enabledModules, isAdminOrAbove, fromUtc, toUtc, branchId);
            var items = await svc.GetInboxAsync(db, enabledModules, isAdminOrAbove, module: moduleFilter, branchId: branchId);
            items = items.Where(x => x.SubmittedAt >= fromUtc && x.SubmittedAt < toUtc).ToList();
            if (!string.IsNullOrEmpty(term))
                items = items.Where(x => x.TransactionReference.Contains(term, StringComparison.OrdinalIgnoreCase) || x.Title.Contains(term, StringComparison.OrdinalIgnoreCase) || x.RequestedBy.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();

            var cards = new List<ReportSummaryCardDto>
            {
                new("Submitted", $"{summary.TotalSubmitted:#,##0} (Overdue: {summary.OverdueCount})"),
                new("Approved / Done", summary.Approved.ToString("#,##0")),
                new("Pending Review", summary.Pending.ToString("#,##0")),
                new("Avg Turnaround", $"{summary.AverageApprovalHours:0.##} hrs")
            };

            var chart = summary.ByModule.Select(m => new ReportChartBarDto(m.Key, m.Total)).ToList();
            var cols = new List<ReportColumn>
            {
                new("mod", "Module"), new("ref", "Reference"), new("title", "Document"),
                new("req", "Requested By"), new("stage", "Stage"), new("resp", "Pending With"),
                new("hrs", "Duration (h)"), new("lastBy", "Last Approver"), new("remarks", "Remarks"), new("status", "Status")
            };
            var rows = items.Select(x => new Dictionary<string, string>
            {
                ["mod"] = x.Module, ["ref"] = x.TransactionReference, ["title"] = x.Title,
                ["req"] = x.RequestedBy, ["stage"] = $"{x.CurrentStage}/{x.TotalStages}",
                ["resp"] = x.CurrentResponsibleRole,
                ["hrs"] = x.PendingHours.ToString("0.##") + (x.IsOverdue ? " (OVERDUE)" : ""),
                ["lastBy"] = x.LastActionBy ?? "—", ["remarks"] = x.Remarks ?? "—", ["status"] = x.Status
            }).ToList();

            return new(
                string.IsNullOrEmpty(moduleFilter) ? "Approval Workflows & SLA Report" : $"{moduleFilter} Approval History Report",
                cards, chart, cols, rows);
        }

        public static async Task<ReportResultDto> BuildUserActivityReportAsync(
            TenantErpDbContext db, DateTime fromUtc, DateTime toUtc, string term)
        {
            var logs = await db.AuditLogs.AsNoTracking()
                .Where(a => a.Timestamp >= fromUtc && a.Timestamp < toUtc)
                .ToListAsync();
            var grouped = logs.GroupBy(a => string.IsNullOrWhiteSpace(a.UserName) ? "System" : a.UserName)
                .Select(g => new
                {
                    User = g.Key,
                    Actions = g.Count(),
                    Modules = string.Join(", ", g.Select(x => x.Module).Distinct().Take(4)),
                    LastSeen = g.Max(x => x.Timestamp)
                })
                .Where(x => string.IsNullOrEmpty(term) || x.User.Contains(term, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(x => x.Actions).ToList();

            return new(
                "User Activity Report",
                new()
                {
                    new("Active Users", grouped.Count.ToString("#,##0")),
                    new("Logged Events", grouped.Sum(x => x.Actions).ToString("#,##0")),
                    new("Most Active User", grouped.FirstOrDefault()?.User ?? "—"),
                    new("Top Module Events", logs.GroupBy(x => x.Module).OrderByDescending(g => g.Count()).Select(g => g.Key).FirstOrDefault() ?? "—")
                },
                grouped.Select(x => new ReportChartBarDto(x.User, x.Actions)).Take(10).ToList(),
                new() { new("user", "User"), new("cnt", "Actions"), new("mods", "Modules Touched"), new("last", "Latest Action") },
                grouped.Select(x => new Dictionary<string, string>
                {
                    ["user"] = x.User, ["cnt"] = x.Actions.ToString("#,##0"),
                    ["mods"] = x.Modules, ["last"] = x.LastSeen.ToLocalTime().ToString("yyyy-MM-dd HH:mm")
                }).ToList());
        }

        public static async Task<ReportResultDto> BuildVoidedTransactionsReportAsync(
            TenantErpDbContext db, DateTime fromUtc, DateTime toUtc, string term)
        {
            var voidSales = await db.Sales.AsNoTracking()
                .Where(s => s.SaleDate >= fromUtc && s.SaleDate < toUtc && (s.Status == SaleStatus.Voided || s.Status == SaleStatus.Returned || s.Status == SaleStatus.PartiallyReturned))
                .OrderByDescending(s => s.VoidedAt ?? s.SaleDate)
                .ToListAsync();
            var cancelPos = await db.PurchaseOrders.AsNoTracking()
                .Where(p => p.OrderDate >= fromUtc && p.OrderDate < toUtc && (p.Status == PurchaseOrderStatus.Cancelled || p.Status == PurchaseOrderStatus.Rejected))
                .ToListAsync();

            var rows = new List<Dictionary<string, string>>();
            foreach (var s in voidSales)
            {
                rows.Add(new Dictionary<string, string>
                {
                    ["date"] = (s.VoidedAt ?? s.SaleDate).ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                    ["mod"] = "POS / Sales",
                    ["doc"] = s.SaleNumber,
                    ["amt"] = (s.Status == SaleStatus.Voided ? s.Total : s.RefundedAmount).ToString("#,##0.00"),
                    ["reason"] = s.VoidReason ?? "Returned/Adjusted",
                    ["by"] = s.VoidedBy ?? s.CashierName,
                    ["status"] = s.Status
                });
            }
            foreach (var p in cancelPos)
            {
                rows.Add(new Dictionary<string, string>
                {
                    ["date"] = p.OrderDate.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                    ["mod"] = "Procurement",
                    ["doc"] = p.PoNumber,
                    ["amt"] = p.TotalAmount.ToString("#,##0.00"),
                    ["reason"] = p.RejectionReason ?? p.Notes ?? "—",
                    ["by"] = p.ApprovedBy ?? p.CreatedBy,
                    ["status"] = p.Status
                });
            }

            if (!string.IsNullOrEmpty(term))
                rows = rows.Where(r => r["doc"].Contains(term, StringComparison.OrdinalIgnoreCase) || r["reason"].Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();

            return new(
                "Voided & Cancelled Transactions Report",
                new()
                {
                    new("Total Incidents", rows.Count.ToString("#,##0")),
                    new("Voided/Returned Sales", voidSales.Count.ToString("#,##0")),
                    new("Cancelled/Rejected POs", cancelPos.Count.ToString("#,##0")),
                    new("Voided Sales Value", "₱" + voidSales.Sum(s => s.Status == SaleStatus.Voided ? s.Total : s.RefundedAmount).ToString("#,##0.00"))
                },
                new() { new("Voided/Returned Sales", voidSales.Count), new("Cancelled/Rejected POs", cancelPos.Count) },
                new() { new("date", "Date"), new("mod", "Module"), new("doc", "Reference #"), new("amt", "Amount (₱)"), new("reason", "Reason / Remarks"), new("by", "Action By"), new("status", "Status") },
                rows);
        }
    }
}

