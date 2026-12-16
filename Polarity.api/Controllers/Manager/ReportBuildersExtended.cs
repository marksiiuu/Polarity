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
                "Sales by Employee & Cashier Report",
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
            var logs = (await db.AuditLogs.AsNoTracking()
                .Where(a => a.Timestamp >= fromUtc && a.Timestamp < toUtc)
                .ToListAsync())
                .Where(a => !AuditTrailService.IsExcludedSystemNoise(a))
                .ToList();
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

        public static async Task<ReportResultDto> BuildExecutiveModuleSummaryReportAsync(
            TenantErpDbContext db, string[] enabledModules, bool isManagerOrAbove, bool isAdminOrAbove,
            DateTime fromUtc, DateTime toUtc, int? branchId, string term)
        {
            var enabledSet = enabledModules.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var rows = new List<Dictionary<string, string>>();
            var chart = new List<ReportChartBarDto>();
            int totalPending = 0;
            int totalApproved = 0;
            decimal netSalesVal = 0m;

            // 1. Sales & POS (Core)
            var salesQ = db.Sales.AsNoTracking().Include(s => s.Items)
                .Where(s => s.SaleDate >= fromUtc && s.SaleDate < toUtc);
            if (branchId.HasValue) salesQ = salesQ.Where(s => s.BranchId == branchId.Value);
            var sales = await salesQ.ToListAsync();
            var completedSales = sales.Where(s => s.Status == SaleStatus.Completed).ToList();
            netSalesVal = sales.Where(s => s.Status != SaleStatus.Voided).Sum(s => s.Total - s.RefundedAmount);
            decimal unitsSold = sales.Where(s => s.Status != SaleStatus.Voided)
                .SelectMany(s => s.Items).Sum(i => Math.Max(0m, i.Quantity - i.ReturnedQuantity));
            totalApproved += completedSales.Count;
            rows.Add(MakeSummaryRow("Sales & POS", sales.Count, 0, completedSales.Count, netSalesVal,
                $"{unitsSold:#,##0.##} units sold • Voided/Returned: {sales.Count - completedSales.Count}"));
            chart.Add(new("Sales & POS", sales.Count));

            // 2. Inventory (Core)
            var invRows = await GetScopedInventorySnapshotAsync(db, branchId);
            int lowStockCount = invRows.Count(x => x.ReorderLevel > 0 ? x.QuantityOnHand <= x.ReorderLevel : x.QuantityOnHand <= 0);
            int inStockCount = invRows.Count - lowStockCount;
            decimal invVal = invRows.Sum(x => x.QuantityOnHand * (x.UnitCost > 0 ? x.UnitCost : x.UnitPrice));
            totalPending += lowStockCount;
            totalApproved += inStockCount;
            rows.Add(MakeSummaryRow("Inventory", invRows.Count, lowStockCount, inStockCount, invVal,
                $"Active SKUs: {invRows.Count} • Low/Out: {lowStockCount} • Units: {invRows.Sum(x => x.QuantityOnHand):#,##0.##}"));
            chart.Add(new("Inventory", invRows.Count));

            // 3. Procurement (Manager+ & Enabled)
            if (isManagerOrAbove && enabledSet.Contains(ErpModules.Procurement))
            {
                var prs = await db.PurchaseRequests.AsNoTracking()
                    .Where(p => p.RequestDate >= fromUtc && p.RequestDate < toUtc && (!branchId.HasValue || p.BranchId == branchId.Value))
                    .ToListAsync();
                var pos = await db.PurchaseOrders.AsNoTracking()
                    .Where(p => p.OrderDate >= fromUtc && p.OrderDate < toUtc && (!branchId.HasValue || p.BranchId == branchId.Value))
                    .ToListAsync();

                int prPend = prs.Count(p => p.Status is PurchaseRequestStatus.Pending or PurchaseRequestStatus.Returned);
                int prAppr = prs.Count(p => p.Status is PurchaseRequestStatus.Approved or PurchaseRequestStatus.Converted);
                int poPend = pos.Count(p => p.Status is PurchaseOrderStatus.PendingApproval or PurchaseOrderStatus.Returned);
                int poAppr = pos.Count(p => p.Status is PurchaseOrderStatus.Approved or PurchaseOrderStatus.PartiallyReceived or PurchaseOrderStatus.Received);
                int totProc = prs.Count + pos.Count;
                int pendProc = prPend + poPend;
                int apprProc = prAppr + poAppr;
                decimal poVal = pos.Where(p => p.Status != PurchaseOrderStatus.Cancelled && p.Status != PurchaseOrderStatus.Rejected).Sum(p => p.TotalAmount);

                totalPending += pendProc;
                totalApproved += apprProc;
                rows.Add(MakeSummaryRow("Procurement", totProc, pendProc, apprProc, poVal,
                    $"PRs: {prs.Count} ({prPend} pend, {prAppr} appr) • POs: {pos.Count} ({poPend} pend, {poAppr} appr)"));
                chart.Add(new("Procurement", totProc));
            }

            // 4. Deliveries (Enabled)
            if (enabledSet.Contains(ErpModules.Deliveries))
            {
                var dels = await db.DeliveryOrders.AsNoTracking()
                    .Where(d => d.CreatedAt >= fromUtc && d.CreatedAt < toUtc && (!branchId.HasValue || d.BranchId == branchId.Value || d.TargetBranchId == branchId.Value))
                    .ToListAsync();
                int delPend = dels.Count(d => d.Status is DeliveryStatus.Pending or DeliveryStatus.InTransit);
                int delDone = dels.Count(d => d.Status == DeliveryStatus.Delivered);
                decimal delVal = dels.Where(d => d.Status != DeliveryStatus.Cancelled).Sum(d => d.ExpectedTotalAmount ?? 0m);

                totalPending += delPend;
                totalApproved += delDone;
                rows.Add(MakeSummaryRow("Deliveries", dels.Count, delPend, delDone, delVal,
                    $"Pending/Transit: {delPend} • Delivered: {delDone} • Cancelled: {dels.Count(d => d.Status == DeliveryStatus.Cancelled)}"));
                chart.Add(new("Deliveries", dels.Count));
            }

            // 5. Finance & Tax (Manager+ & Enabled)
            if (isManagerOrAbove && enabledSet.Contains(ErpModules.Finance))
            {
                var aps = await db.AccountsPayable.AsNoTracking()
                    .Where(x => x.IssueDate >= fromUtc && x.IssueDate < toUtc && (!branchId.HasValue || x.BranchId == branchId.Value))
                    .ToListAsync();
                var ars = await db.AccountsReceivable.AsNoTracking()
                    .Where(x => x.IssueDate >= fromUtc && x.IssueDate < toUtc && (!branchId.HasValue || x.BranchId == branchId.Value))
                    .ToListAsync();
                var taxPays = await db.TaxPayments.AsNoTracking()
                    .Where(x => x.PaymentDate >= fromUtc && x.PaymentDate < toUtc)
                    .ToListAsync();

                int openBal = aps.Count(x => x.Status != BalanceStatus.Paid) + ars.Count(x => x.Status != BalanceStatus.Paid);
                int settledBal = aps.Count(x => x.Status == BalanceStatus.Paid) + ars.Count(x => x.Status == BalanceStatus.Paid) + taxPays.Count;
                var finSum = await new FinanceService(db).GetSummaryAsync(fromUtc, toUtc, 480, branchId);

                totalPending += openBal;
                totalApproved += settledBal;
                rows.Add(MakeSummaryRow("Finance & Tax", aps.Count + ars.Count + taxPays.Count, openBal, settledBal, finSum.NetProfit,
                    $"Net Profit: ₱{finSum.NetProfit:#,##0.00} • Open AP/AR: {openBal} • Tax Filings: {taxPays.Count}"));
                chart.Add(new("Finance & Tax", aps.Count + ars.Count + taxPays.Count));
            }

            // 6. Payroll (Manager+ & Enabled)
            if (isManagerOrAbove && enabledSet.Contains(ErpModules.Payroll))
            {
                var periods = await db.PayrollPeriods.AsNoTracking()
                    .Where(p => p.CreatedAt >= fromUtc && p.CreatedAt < toUtc && (!branchId.HasValue || p.BranchId == branchId.Value || p.BranchId == null))
                    .ToListAsync();
                int payPend = periods.Count(p => p.Status is PayrollStatus.Draft or PayrollStatus.Computed or PayrollStatus.PendingAdminApproval or PayrollStatus.PendingFinanceRelease or PayrollStatus.Returned);
                int payDone = periods.Count(p => p.Status is PayrollStatus.Approved or PayrollStatus.Released or PayrollStatus.Finalized);
                decimal netPay = periods.Sum(p => p.TotalNet);

                totalPending += payPend;
                totalApproved += payDone;
                rows.Add(MakeSummaryRow("Payroll", periods.Count, payPend, payDone, netPay,
                    $"Periods: {periods.Count} • Awaiting Action: {payPend} • Released/Approved: {payDone}"));
                chart.Add(new("Payroll", periods.Count));
            }

            // 7. Leave & Attendance (Manager+ & Enabled)
            if (isManagerOrAbove && enabledSet.Contains(ErpModules.LeaveAttendance))
            {
                var leaves = await db.LeaveRequests.AsNoTracking()
                    .Where(l => l.CreatedAt >= fromUtc && l.CreatedAt < toUtc && (!branchId.HasValue || l.BranchId == branchId.Value))
                    .ToListAsync();
                int lvPend = leaves.Count(l => l.Status is LeaveStatus.Pending or LeaveStatus.Returned);
                int lvAppr = leaves.Count(l => l.Status == LeaveStatus.Approved);
                var attStart = fromUtc.ToLocalTime().Date;
                var attEnd = toUtc.ToLocalTime().Date.AddDays(1);
                int attCount = await db.AttendanceRecords.AsNoTracking()
                    .CountAsync(a => a.WorkDate >= attStart && a.WorkDate < attEnd);

                totalPending += lvPend;
                totalApproved += lvAppr;
                rows.Add(MakeSummaryRow("Leave & Attendance", leaves.Count, lvPend, lvAppr, 0m,
                    $"Leaves Pending: {lvPend} • Approved: {lvAppr} • Attendance Logs: {attCount}"));
                chart.Add(new("HR & Leave", leaves.Count));
            }

            // 8. Branch Management (Admin+ & Enabled)
            if (isAdminOrAbove && enabledSet.Contains(ErpModules.Branches))
            {
                int totalBranches = await db.Branches.AsNoTracking().CountAsync();
                int activeBranches = await db.Branches.AsNoTracking().CountAsync(b => b.IsActive);
                rows.Add(MakeSummaryRow("Branches", totalBranches, 0, activeBranches, 0m,
                    $"Active: {activeBranches} / {totalBranches} branches"));
                chart.Add(new("Branches", totalBranches));
            }

            if (!string.IsNullOrEmpty(term))
                rows = rows.Where(r => r.Values.Any(v => v.Contains(term, StringComparison.OrdinalIgnoreCase))).ToList();

            var cards = new List<ReportSummaryCardDto>
            {
                new("Modules Summarized", rows.Count.ToString("#,##0")),
                new("Pending Across Modules", totalPending.ToString("#,##0")),
                new("Approved / Completed", totalApproved.ToString("#,##0")),
                new("Net Sales (Period)", "₱" + netSalesVal.ToString("#,##0.00"))
            };
            var cols = new List<ReportColumn>
            {
                new("mod", "Module"),
                new("total", "Total Records"),
                new("pend", "Pending"),
                new("appr", "Approved / Done"),
                new("val", "Value / Amount (₱)"),
                new("details", "Module Summary Highlights")
            };
            return new("All Modules Executive Summary", cards, chart, cols, rows);
        }

        public static async Task<ReportResultDto> BuildAllPendingModulesReportAsync(
            TenantErpDbContext db, string[] enabledModules, bool isManagerOrAbove, bool isAdminOrAbove,
            DateTime fromUtc, DateTime toUtc, int? branchId, string term, string? moduleFilter = null)
        {
            bool IncludeModule(string name) => string.IsNullOrEmpty(moduleFilter) || moduleFilter.Equals(name, StringComparison.OrdinalIgnoreCase);
            var enabledSet = enabledModules.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var entries = new List<(DateTime DateUtc, string Module, string DocType, string Ref, string Owner, string Details, decimal Value, string Status)>();

            if (IncludeModule("Procurement") && isManagerOrAbove && enabledSet.Contains(ErpModules.Procurement))
            {
                var prs = await db.PurchaseRequests.AsNoTracking().Include(x => x.Items)
                    .Where(p => p.RequestDate >= fromUtc && p.RequestDate < toUtc &&
                                (p.Status == PurchaseRequestStatus.Pending || p.Status == PurchaseRequestStatus.Returned) &&
                                (!branchId.HasValue || p.BranchId == branchId.Value))
                    .ToListAsync();
                foreach (var pr in prs)
                {
                    decimal est = pr.Items.Sum(i => i.Quantity * i.EstimatedUnitCost);
                    entries.Add((pr.SubmittedAt ?? pr.RequestDate, "Procurement", "Purchase Request", pr.RequestNumber,
                        pr.RequestedBy, $"{pr.Items.Count} item(s) • Needed {(pr.NeededByDate?.ToLocalTime().ToString("yyyy-MM-dd") ?? "ASAP")}", est, pr.Status));
                }

                var pos = await db.PurchaseOrders.AsNoTracking().Include(x => x.Items)
                    .Where(p => p.OrderDate >= fromUtc && p.OrderDate < toUtc &&
                                (p.Status == PurchaseOrderStatus.PendingApproval || p.Status == PurchaseOrderStatus.Returned) &&
                                (!branchId.HasValue || p.BranchId == branchId.Value))
                    .ToListAsync();
                foreach (var po in pos)
                {
                    entries.Add((po.SubmittedAt ?? po.OrderDate, "Procurement", "Purchase Order", po.PoNumber,
                        po.CreatedBy, $"Supplier: {po.SupplierName} ({po.Items.Count} item(s))", po.TotalAmount, po.Status));
                }
            }

            if (IncludeModule("Deliveries") && enabledSet.Contains(ErpModules.Deliveries))
            {
                var dels = await db.DeliveryOrders.AsNoTracking()
                    .Where(d => d.CreatedAt >= fromUtc && d.CreatedAt < toUtc &&
                                (d.Status == DeliveryStatus.Pending || d.Status == DeliveryStatus.InTransit) &&
                                (!branchId.HasValue || d.BranchId == branchId.Value || d.TargetBranchId == branchId.Value))
                    .ToListAsync();
                foreach (var d in dels)
                {
                    entries.Add((d.CreatedAt, "Deliveries", d.DeliveryType, d.DeliveryNumber,
                        string.IsNullOrWhiteSpace(d.AssignedPersonnel) ? "Unassigned" : d.AssignedPersonnel!,
                        $"{d.CustomerName} • Scheduled {d.ScheduledDate.ToLocalTime():yyyy-MM-dd}", d.ExpectedTotalAmount ?? 0m, d.Status));
                }
            }

            if (IncludeModule("Payroll") && isManagerOrAbove && enabledSet.Contains(ErpModules.Payroll))
            {
                var periods = await db.PayrollPeriods.AsNoTracking()
                    .Where(p => p.CreatedAt >= fromUtc && p.CreatedAt < toUtc &&
                                (p.Status == PayrollStatus.Draft || p.Status == PayrollStatus.Computed ||
                                 p.Status == PayrollStatus.PendingAdminApproval || p.Status == PayrollStatus.PendingFinanceRelease ||
                                 p.Status == PayrollStatus.Returned) &&
                                (!branchId.HasValue || p.BranchId == branchId.Value || p.BranchId == null))
                    .ToListAsync();
                foreach (var pp in periods)
                {
                    entries.Add((pp.SubmittedAt ?? pp.CreatedAt, "Payroll", "Payroll Period", pp.PeriodCode,
                        pp.ComputedBy ?? pp.SubmittedBy ?? "Payroll",
                        $"{pp.PayFrequency} ({pp.StartDate:yyyy-MM-dd} to {pp.EndDate:yyyy-MM-dd})", pp.TotalNet, pp.Status));
                }
            }

            if (IncludeModule("Leave & Attendance") && isManagerOrAbove && enabledSet.Contains(ErpModules.LeaveAttendance))
            {
                var leaves = await db.LeaveRequests.AsNoTracking()
                    .Where(l => l.CreatedAt >= fromUtc && l.CreatedAt < toUtc &&
                                (l.Status == LeaveStatus.Pending || l.Status == LeaveStatus.Returned) &&
                                (!branchId.HasValue || l.BranchId == branchId.Value))
                    .ToListAsync();
                foreach (var l in leaves)
                {
                    entries.Add((l.SubmittedAt ?? l.CreatedAt, "Leave & Attendance", l.LeaveType, $"LR-{l.LeaveRequestId:D4}",
                        l.EmployeeName, $"{l.StartDate:yyyy-MM-dd} to {l.EndDate:yyyy-MM-dd} ({l.DaysCount:0.##}d)", 0m, l.Status));
                }
            }

            if (IncludeModule("Finance & Tax") && isManagerOrAbove && enabledSet.Contains(ErpModules.Finance))
            {
                var aps = await db.AccountsPayable.AsNoTracking()
                    .Where(x => x.IssueDate >= fromUtc && x.IssueDate < toUtc && x.Status != BalanceStatus.Paid &&
                                (!branchId.HasValue || x.BranchId == branchId.Value))
                    .ToListAsync();
                foreach (var ap in aps)
                {
                    decimal bal = Math.Max(0m, ap.TotalAmount - ap.PaidAmount);
                    entries.Add((ap.IssueDate, "Finance & Tax", "Accounts Payable", ap.ReferenceNumber,
                        ap.SupplierName, $"Due {ap.DueDate:yyyy-MM-dd} • Paid ₱{ap.PaidAmount:#,##0.00}", bal, ap.Status));
                }

                var ars = await db.AccountsReceivable.AsNoTracking()
                    .Where(x => x.IssueDate >= fromUtc && x.IssueDate < toUtc && x.Status != BalanceStatus.Paid &&
                                (!branchId.HasValue || x.BranchId == branchId.Value))
                    .ToListAsync();
                foreach (var ar in ars)
                {
                    decimal bal = Math.Max(0m, ar.TotalAmount - ar.PaidAmount);
                    entries.Add((ar.IssueDate, "Finance & Tax", "Accounts Receivable", ar.ReferenceNumber,
                        ar.CustomerName, $"Due {ar.DueDate:yyyy-MM-dd} • Paid ₱{ar.PaidAmount:#,##0.00}", bal, ar.Status));
                }
            }

            if (IncludeModule("Inventory") && enabledSet.Contains(ErpModules.Inventory))
            {
                var invRows = await GetScopedInventorySnapshotAsync(db, branchId);
                foreach (var item in invRows.Where(x => x.ReorderLevel > 0 ? x.QuantityOnHand <= x.ReorderLevel : x.QuantityOnHand <= 0))
                {
                    string st = item.QuantityOnHand <= 0m ? "Out of Stock" : "Low Stock";
                    entries.Add((item.LastUpdatedAt, "Inventory", "Reorder Needed", item.ProductCode,
                        "Warehouse / Branch", $"{item.ProductName} • Stock: {item.QuantityOnHand:0.##} (Min: {item.ReorderLevel:0.##})",
                        0m, st));
                }
            }

            if (!string.IsNullOrEmpty(term))
            {
                entries = entries.Where(e =>
                    e.Module.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    e.DocType.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    e.Ref.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    e.Owner.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    e.Details.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    e.Status.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            entries = entries.OrderByDescending(e => e.DateUtc).ToList();
            bool scoped = !string.IsNullOrEmpty(moduleFilter);
            var chartGroups = entries.GroupBy(e => scoped ? e.DocType : e.Module).OrderByDescending(g => g.Count()).ToList();

            var cards = scoped
                ? new List<ReportSummaryCardDto>
                {
                    new("Pending Items", entries.Count.ToString("#,##0")),
                    new("Pending Categories", chartGroups.Count.ToString("#,##0")),
                    new("Returned / Urgent", entries.Count(e => e.Status.Contains("Return", StringComparison.OrdinalIgnoreCase) || e.Status == "Out of Stock" || e.Status == BalanceStatus.Overdue).ToString("#,##0")),
                    new("Pending Value", "₱" + entries.Sum(e => e.Value).ToString("#,##0.00"))
                }
                : new List<ReportSummaryCardDto>
                {
                    new("Total Pending Items", entries.Count.ToString("#,##0")),
                    new("Modules With Pending", chartGroups.Count.ToString("#,##0")),
                    new("Workflow Approvals", entries.Count(e => e.Module is "Procurement" or "Payroll" or "Leave & Attendance").ToString("#,##0")),
                    new("Pending Value", "₱" + entries.Sum(e => e.Value).ToString("#,##0.00"))
                };
            var chart = chartGroups.Select(g => new ReportChartBarDto(g.Key, g.Count())).ToList();
            var cols = new List<ReportColumn>
            {
                new("date", "Date"), new("mod", "Module"), new("docType", "Doc Type"),
                new("ref", "Reference #"), new("by", "Requested / Owner"),
                new("details", "Details"), new("amt", "Value (₱)"), new("status", "Status")
            };
            var rows = entries.Select(e => new Dictionary<string, string>
            {
                ["date"] = e.DateUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                ["mod"] = e.Module,
                ["docType"] = e.DocType,
                ["ref"] = e.Ref,
                ["by"] = e.Owner,
                ["details"] = e.Details,
                ["amt"] = e.Value > 0m ? e.Value.ToString("#,##0.00") : "—",
                ["status"] = e.Status
            }).ToList();

            string title = scoped ? $"{moduleFilter} — Pending Reports" : "All Pending Reports (Each Module)";
            return new(title, cards, chart, cols, rows);
        }

        public static async Task<ReportResultDto> BuildAllApprovedModulesReportAsync(
            TenantErpDbContext db, string[] enabledModules, bool isManagerOrAbove, bool isAdminOrAbove,
            DateTime fromUtc, DateTime toUtc, int? branchId, string term, string? moduleFilter = null)
        {
            bool IncludeModule(string name) => string.IsNullOrEmpty(moduleFilter) || moduleFilter.Equals(name, StringComparison.OrdinalIgnoreCase);
            var enabledSet = enabledModules.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var entries = new List<(DateTime DateUtc, string Module, string DocType, string Ref, string ReqBy, string ApprBy, string Details, decimal Value, string Status)>();

            if (IncludeModule("Procurement") && isManagerOrAbove && enabledSet.Contains(ErpModules.Procurement))
            {
                var prs = await db.PurchaseRequests.AsNoTracking().Include(x => x.Items)
                    .Where(p => (p.ApprovedAt ?? p.RequestDate) >= fromUtc && (p.ApprovedAt ?? p.RequestDate) < toUtc &&
                                (p.Status == PurchaseRequestStatus.Approved || p.Status == PurchaseRequestStatus.Converted) &&
                                (!branchId.HasValue || p.BranchId == branchId.Value))
                    .ToListAsync();
                foreach (var pr in prs)
                {
                    decimal est = pr.Items.Sum(i => i.Quantity * i.EstimatedUnitCost);
                    entries.Add((pr.ApprovedAt ?? pr.RequestDate, "Procurement", "Purchase Request", pr.RequestNumber,
                        pr.RequestedBy, pr.ApprovedBy ?? "Manager", $"{pr.Items.Count} item(s)", est, pr.Status));
                }

                var pos = await db.PurchaseOrders.AsNoTracking().Include(x => x.Items)
                    .Where(p => (p.ApprovedAt ?? p.OrderDate) >= fromUtc && (p.ApprovedAt ?? p.OrderDate) < toUtc &&
                                (p.Status == PurchaseOrderStatus.Approved || p.Status == PurchaseOrderStatus.PartiallyReceived || p.Status == PurchaseOrderStatus.Received) &&
                                (!branchId.HasValue || p.BranchId == branchId.Value))
                    .ToListAsync();
                foreach (var po in pos)
                {
                    entries.Add((po.ApprovedAt ?? po.OrderDate, "Procurement", "Purchase Order", po.PoNumber,
                        po.CreatedBy, po.ApprovedBy ?? "Manager",
                        $"Supplier: {po.SupplierName} ({po.Items.Count} item(s))", po.TotalAmount, po.Status));
                }
            }

            if (IncludeModule("Deliveries") && enabledSet.Contains(ErpModules.Deliveries))
            {
                var dels = await db.DeliveryOrders.AsNoTracking()
                    .Where(d => (d.DeliveredDate ?? d.CreatedAt) >= fromUtc && (d.DeliveredDate ?? d.CreatedAt) < toUtc &&
                                d.Status == DeliveryStatus.Delivered &&
                                (!branchId.HasValue || d.BranchId == branchId.Value || d.TargetBranchId == branchId.Value))
                    .ToListAsync();
                foreach (var d in dels)
                {
                    entries.Add((d.DeliveredDate ?? d.CreatedAt, "Deliveries", d.DeliveryType, d.DeliveryNumber,
                        d.CustomerName, d.ReceivedBy ?? d.AssignedPersonnel ?? "Logistics",
                        d.OrderDetails ?? $"{d.DeliveryType} delivered", d.ExpectedTotalAmount ?? 0m, d.Status));
                }
            }

            if (IncludeModule("Payroll") && isManagerOrAbove && enabledSet.Contains(ErpModules.Payroll))
            {
                var periods = await db.PayrollPeriods.AsNoTracking()
                    .Where(p => (p.ReleasedAt ?? p.FinalizedAt ?? p.ApprovedAt ?? p.CreatedAt) >= fromUtc &&
                                (p.ReleasedAt ?? p.FinalizedAt ?? p.ApprovedAt ?? p.CreatedAt) < toUtc &&
                                (p.Status == PayrollStatus.PendingFinanceRelease || p.Status == PayrollStatus.Released ||
                                 p.Status == PayrollStatus.Approved || p.Status == PayrollStatus.Finalized) &&
                                (!branchId.HasValue || p.BranchId == branchId.Value || p.BranchId == null))
                    .ToListAsync();
                foreach (var pp in periods)
                {
                    DateTime dt = pp.ReleasedAt ?? pp.FinalizedAt ?? pp.ApprovedAt ?? pp.CreatedAt;
                    entries.Add((dt, "Payroll", "Payroll Period", pp.PeriodCode,
                        pp.ComputedBy ?? "Payroll", pp.ReleasedBy ?? pp.FinalizedBy ?? pp.ApprovedBy ?? "Admin",
                        $"{pp.PayFrequency} ({pp.StartDate:yyyy-MM-dd} to {pp.EndDate:yyyy-MM-dd})", pp.TotalNet, pp.Status));
                }
            }

            if (IncludeModule("Leave & Attendance") && isManagerOrAbove && enabledSet.Contains(ErpModules.LeaveAttendance))
            {
                var leaves = await db.LeaveRequests.AsNoTracking()
                    .Where(l => (l.ReviewedAt ?? l.CreatedAt) >= fromUtc && (l.ReviewedAt ?? l.CreatedAt) < toUtc &&
                                l.Status == LeaveStatus.Approved &&
                                (!branchId.HasValue || l.BranchId == branchId.Value))
                    .ToListAsync();
                foreach (var l in leaves)
                {
                    entries.Add((l.ReviewedAt ?? l.CreatedAt, "Leave & Attendance", l.LeaveType, $"LR-{l.LeaveRequestId:D4}",
                        l.EmployeeName, l.ApprovedBy ?? "Manager",
                        $"{l.StartDate:yyyy-MM-dd} to {l.EndDate:yyyy-MM-dd} ({l.DaysCount:0.##}d)", 0m, l.Status));
                }
            }

            if (IncludeModule("Sales & POS") && (enabledSet.Contains(ErpModules.Sales) || enabledSet.Contains(ErpModules.Pos)))
            {
                var sales = await db.Sales.AsNoTracking().Include(s => s.Items)
                    .Where(s => s.SaleDate >= fromUtc && s.SaleDate < toUtc && s.Status == SaleStatus.Completed &&
                                (!branchId.HasValue || s.BranchId == branchId.Value))
                    .ToListAsync();
                foreach (var s in sales)
                {
                    entries.Add((s.SaleDate, "Sales & POS", "Completed Sale", s.SaleNumber,
                        s.CustomerName ?? "Walk-in", string.IsNullOrWhiteSpace(s.CashierName) ? "Cashier" : s.CashierName,
                        $"{s.Items.Count} item(s) • {s.PaymentMethod}", s.Total, s.Status));
                }
            }

            if (IncludeModule("Finance & Tax") && isManagerOrAbove && enabledSet.Contains(ErpModules.Finance))
            {
                var taxPays = await db.TaxPayments.AsNoTracking()
                    .Where(x => x.PaymentDate >= fromUtc && x.PaymentDate < toUtc)
                    .ToListAsync();
                foreach (var tp in taxPays)
                {
                    entries.Add((tp.PaymentDate, "Finance & Tax", $"Tax Filing ({tp.TaxType})", tp.PaymentNumber,
                        tp.RecordedBy, tp.RecordedBy, $"Period {tp.TaxPeriod} • {tp.PaymentMethod}", tp.AmountPaid, "Paid"));
                }

                var payRecs = await db.PaymentRecords.AsNoTracking()
                    .Where(p => p.PaymentDate >= fromUtc && p.PaymentDate < toUtc)
                    .ToListAsync();
                if (payRecs.Count > 0)
                {
                    var apMap = await db.AccountsPayable.AsNoTracking()
                        .ToDictionaryAsync(a => a.AccountPayableId, a => (a.SupplierName, a.BranchId));
                    var arMap = await db.AccountsReceivable.AsNoTracking()
                        .ToDictionaryAsync(a => a.AccountReceivableId, a => (a.CustomerName, a.BranchId));
                    foreach (var pr in payRecs)
                    {
                        string party = pr.TargetReference;
                        int? recBranchId = null;
                        if (pr.TargetType == "AP" && apMap.TryGetValue(pr.TargetId, out var apInfo))
                        {
                            party = apInfo.SupplierName;
                            recBranchId = apInfo.BranchId;
                        }
                        else if (pr.TargetType == "AR" && arMap.TryGetValue(pr.TargetId, out var arInfo))
                        {
                            party = arInfo.CustomerName;
                            recBranchId = arInfo.BranchId;
                        }
                        if (branchId.HasValue && recBranchId != branchId.Value) continue;

                        entries.Add((pr.PaymentDate, "Finance & Tax", pr.TargetType == "AP" ? "AP Settlement" : "AR Collection",
                            pr.PaymentNumber, party, pr.RecordedBy,
                            $"Ref {pr.TargetReference} • {pr.PaymentMethod}", pr.Amount, "Approved"));
                    }
                }
            }

            if (!string.IsNullOrEmpty(term))
            {
                entries = entries.Where(e =>
                    e.Module.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    e.DocType.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    e.Ref.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    e.ReqBy.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    e.ApprBy.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    e.Details.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    e.Status.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            entries = entries.OrderByDescending(e => e.DateUtc).ToList();
            bool scoped = !string.IsNullOrEmpty(moduleFilter);
            var chartGroups = entries.GroupBy(e => scoped ? e.DocType : e.Module).OrderByDescending(g => g.Count()).ToList();

            var cards = scoped
                ? new List<ReportSummaryCardDto>
                {
                    new("Approved Items", entries.Count.ToString("#,##0")),
                    new("Document Types", chartGroups.Count.ToString("#,##0")),
                    new("Completed / Released", entries.Count(e => e.Status is "Approved" or "Delivered" or "Released" or "Paid" or "Completed" or "Received" or "Converted to PO").ToString("#,##0")),
                    new("Approved Value", "₱" + entries.Sum(e => e.Value).ToString("#,##0.00"))
                }
                : new List<ReportSummaryCardDto>
                {
                    new("Total Approved Items", entries.Count.ToString("#,##0")),
                    new("Modules With Approved", chartGroups.Count.ToString("#,##0")),
                    new("Workflow Approvals", entries.Count(e => e.Module is "Procurement" or "Payroll" or "Leave & Attendance").ToString("#,##0")),
                    new("Approved Value", "₱" + entries.Sum(e => e.Value).ToString("#,##0.00"))
                };
            var chart = chartGroups.Select(g => new ReportChartBarDto(g.Key, g.Count())).ToList();
            var cols = new List<ReportColumn>
            {
                new("date", "Date"), new("mod", "Module"), new("docType", "Doc Type"),
                new("ref", "Reference #"), new("by", "Requested / Customer"),
                new("apprBy", "Approved / Processed By"), new("details", "Details"),
                new("amt", "Value (₱)"), new("status", "Status")
            };
            var rows = entries.Select(e => new Dictionary<string, string>
            {
                ["date"] = e.DateUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                ["mod"] = e.Module,
                ["docType"] = e.DocType,
                ["ref"] = e.Ref,
                ["by"] = e.ReqBy,
                ["apprBy"] = e.ApprBy,
                ["details"] = e.Details,
                ["amt"] = e.Value > 0m ? e.Value.ToString("#,##0.00") : "—",
                ["status"] = e.Status
            }).ToList();

            string title = scoped ? $"{moduleFilter} — Approved Reports" : "All Approved Reports (Each Module)";
            return new(title, cards, chart, cols, rows);
        }

        private static Dictionary<string, string> MakeSummaryRow(
            string module, int total, int pending, int approved, decimal value, string details) => new()
        {
            ["mod"] = module,
            ["total"] = total.ToString("#,##0"),
            ["pend"] = pending.ToString("#,##0"),
            ["appr"] = approved.ToString("#,##0"),
            ["val"] = value != 0m ? value.ToString("#,##0.00") : "—",
            ["details"] = details
        };

        private static async Task<List<(string ProductCode, string ProductName, decimal QuantityOnHand, decimal ReorderLevel, decimal UnitCost, decimal UnitPrice, DateTime LastUpdatedAt)>> GetScopedInventorySnapshotAsync(
            TenantErpDbContext db, int? branchId)
        {
            if (branchId.HasValue)
            {
                var rows = await (
                    from p in db.Products.AsNoTracking()
                    join bi in db.BranchInventories.AsNoTracking().Where(x => x.BranchId == branchId.Value) on p.ProductId equals bi.ProductId into binvs
                    from bi in binvs.DefaultIfEmpty()
                    join i in db.Inventories.AsNoTracking() on p.ProductId equals i.ProductId into invs
                    from i in invs.DefaultIfEmpty()
                    where p.IsActive
                    select new
                    {
                        p.ProductCode,
                        p.ProductName,
                        Qty = bi != null ? bi.QuantityOnHand : 0m,
                        Reorder = (bi != null && bi.ReorderLevel > 0) ? bi.ReorderLevel : (i != null ? i.ReorderLevel : 0m),
                        UnitCost = (bi != null && bi.AverageCost > 0) ? bi.AverageCost : p.CostPrice,
                        p.UnitPrice,
                        Updated = bi != null ? bi.LastUpdatedAt : (i != null ? i.LastUpdatedAt : p.CreatedAt)
                    }).ToListAsync();
                return rows.Select(r => (r.ProductCode, r.ProductName, r.Qty, r.Reorder, r.UnitCost, r.UnitPrice, r.Updated)).ToList();
            }

            var globalRows = await (
                from p in db.Products.AsNoTracking()
                join i in db.Inventories.AsNoTracking() on p.ProductId equals i.ProductId into invs
                from i in invs.DefaultIfEmpty()
                where p.IsActive
                select new
                {
                    p.ProductCode,
                    p.ProductName,
                    Qty = i != null ? i.QuantityOnHand : 0m,
                    Reorder = i != null ? i.ReorderLevel : 0m,
                    UnitCost = p.CostPrice,
                    p.UnitPrice,
                    Updated = i != null ? i.LastUpdatedAt : p.CreatedAt
                }).ToListAsync();
            return globalRows.Select(r => (r.ProductCode, r.ProductName, r.Qty, r.Reorder, r.UnitCost, r.UnitPrice, r.Updated)).ToList();
        }
    }
}

