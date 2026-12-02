using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Polarity.api.Security;
using Polarity.domain.entities;
using Polarity.infrastructure.services;

namespace Polarity.api.Endpoints
{
    public record ReportColumn(string Key, string Header);

    public record ReportResultDto(
        string Title,
        List<ReportSummaryCardDto> Cards,
        List<ReportChartBarDto> Chart,
        List<ReportColumn> Columns,
        List<Dictionary<string, string>> Rows);

    public record ReportSummaryCardDto(string Label, string Value);
    public record ReportChartBarDto(string Label, decimal Value);

    public static class ReportEndpoints
    {
        public static void MapReportEndpoints(this IEndpointRouteBuilder app)
        {
            var tenant = app.MapGroup("/tenant/{companyId:int}");

            tenant.MapGet("/reports/{type}", async (
                int companyId, string type, DateTime? from, DateTime? to, string? search,
                ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                var startUtc = (from ?? DateTime.Today.AddDays(-30)).ToUniversalTime();
                var endUtc = (to ?? DateTime.Today.AddDays(1)).ToUniversalTime();
                var term = search?.Trim() ?? "";

                return type.ToLowerInvariant() switch
                {
                    "sales" => Results.Ok(await BuildSalesReport(db, startUtc, endUtc, term)),
                    "inventory" => Results.Ok(await BuildInventoryReport(db, term)),
                    "procurement" => Results.Ok(await BuildProcurementReport(db, startUtc, endUtc, term)),
                    "deliveries" => Results.Ok(await BuildDeliveryReport(db, startUtc, endUtc, term)),
                    "finance" => Results.Ok(await BuildFinanceReport(db, startUtc, endUtc, term)),
                    "payroll" => Results.Ok(await BuildPayrollReport(db, startUtc, endUtc, term)),
                    "employees" => Results.Ok(await BuildEmployeeReport(db, term)),
                    _ => Results.BadRequest("Unknown report type.")
                };
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);

            // Backup export (tenant JSON snapshot)
            tenant.MapGet("/backup/export", async (
                int companyId, ClaimsPrincipal user, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                var snapshot = new
                {
                    ExportedAtUtc = DateTime.UtcNow,
                    CompanyId = companyId,
                    ExportedBy = user.ToActor().Name,
                    Categories = await db.ProductCategories.AsNoTracking().ToListAsync(),
                    Products = await db.Products.AsNoTracking().ToListAsync(),
                    Inventories = await db.Inventories.AsNoTracking().ToListAsync(),
                    Customers = await db.Customers.AsNoTracking().ToListAsync(),
                    Suppliers = await db.Suppliers.AsNoTracking().ToListAsync(),
                    Sales = await db.Sales.AsNoTracking().Include(s => s.Items).ToListAsync(),
                    PurchaseOrders = await db.PurchaseOrders.AsNoTracking().Include(p => p.Items).ToListAsync(),
                    DeliveryOrders = await db.DeliveryOrders.AsNoTracking().ToListAsync(),
                    FinancialTransactions = await db.FinancialTransactions.AsNoTracking().ToListAsync(),
                    Departments = await db.Departments.AsNoTracking().ToListAsync(),
                    Employees = await db.Employees.AsNoTracking().ToListAsync(),
                    PayrollPeriods = await db.PayrollPeriods.AsNoTracking().Include(p => p.Records).ToListAsync(),
                    Branches = await db.Branches.AsNoTracking().ToListAsync()
                };

                StockLedger.Audit(db, user.ToActor(), "Backup Exported", "System", companyId.ToString(), "Full tenant JSON backup exported");
                await db.SaveChangesAsync();
                return Results.Ok(snapshot);
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.AdminOrAbove);
        }

        private static async Task<ReportResultDto> BuildSalesReport(
            Polarity.infrastructure.data.TenantErpDbContext db, DateTime fromUtc, DateTime toUtc, string term)
        {
            var q = db.Sales.AsNoTracking().Where(s => s.SaleDate >= fromUtc && s.SaleDate < toUtc);
            if (!string.IsNullOrEmpty(term))
                q = q.Where(s => s.SaleNumber.Contains(term) || (s.CustomerName != null && s.CustomerName.Contains(term)) || s.CashierName.Contains(term));

            var list = await q.OrderByDescending(s => s.SaleDate).ToListAsync();
            var valid = list.Where(s => s.Status != SaleStatus.Voided).ToList();

            var cards = new List<ReportSummaryCardDto>
            {
                new("Total Transactions", list.Count.ToString("#,##0")),
                new("Net Sales", "₱" + valid.Sum(s => s.Total - s.RefundedAmount).ToString("#,##0.00")),
                new("Total Discounts", "₱" + valid.Sum(s => s.DiscountAmount).ToString("#,##0.00")),
                new("Refunds / Voided", "₱" + (valid.Sum(s => s.RefundedAmount) + list.Where(s => s.Status == SaleStatus.Voided).Sum(s => s.Total)).ToString("#,##0.00"))
            };

            var chart = valid.GroupBy(s => s.SaleDate.ToLocalTime().ToString("MM/dd"))
                .Select(g => new ReportChartBarDto(g.Key, g.Sum(x => x.Total - x.RefundedAmount)))
                .TakeLast(12).ToList();

            var cols = new List<ReportColumn>
            {
                new("num", "Invoice #"), new("date", "Date"), new("cust", "Customer"),
                new("pay", "Payment"), new("sub", "Subtotal"), new("disc", "Discount"),
                new("tax", "Tax"), new("total", "Total"), new("status", "Status")
            };

            var rows = list.Select(s => new Dictionary<string, string>
            {
                ["num"] = s.SaleNumber,
                ["date"] = s.SaleDate.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                ["cust"] = s.CustomerName ?? "Walk-in",
                ["pay"] = s.PaymentMethod,
                ["sub"] = s.Subtotal.ToString("#,##0.00"),
                ["disc"] = s.DiscountAmount.ToString("#,##0.00"),
                ["tax"] = s.TaxAmount.ToString("#,##0.00"),
                ["total"] = s.Total.ToString("#,##0.00"),
                ["status"] = s.Status
            }).ToList();

            return new("Sales Report", cards, chart, cols, rows);
        }

        private static async Task<ReportResultDto> BuildInventoryReport(
            Polarity.infrastructure.data.TenantErpDbContext db, string term)
        {
            var data = await (
                from p in db.Products.AsNoTracking()
                join i in db.Inventories.AsNoTracking() on p.ProductId equals i.ProductId into invs
                from i in invs.DefaultIfEmpty()
                join c in db.ProductCategories.AsNoTracking() on p.CategoryId equals c.CategoryId into cats
                from c in cats.DefaultIfEmpty()
                select new
                {
                    p.ProductCode, p.ProductName,
                    Category = c != null ? c.CategoryName : "Uncategorized",
                    Qty = i != null ? i.QuantityOnHand : 0,
                    Reorder = i != null ? i.ReorderLevel : 0,
                    p.CostPrice, p.UnitPrice, p.IsActive
                }).ToListAsync();

            if (!string.IsNullOrEmpty(term))
                data = data.Where(x => x.ProductCode.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                                       x.ProductName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                                       x.Category.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();

            decimal totalVal = data.Sum(x => x.Qty * (x.CostPrice > 0 ? x.CostPrice : x.UnitPrice));
            var cards = new List<ReportSummaryCardDto>
            {
                new("Total SKUs", data.Count.ToString("#,##0")),
                new("Total Units", data.Sum(x => x.Qty).ToString("#,##0.##")),
                new("Low Stock", data.Count(x => x.IsActive && x.Qty <= x.Reorder).ToString("#,##0")),
                new("Inventory Value", "₱" + totalVal.ToString("#,##0.00"))
            };

            var chart = data.GroupBy(x => x.Category)
                .Select(g => new ReportChartBarDto(g.Key, g.Sum(x => x.Qty * (x.CostPrice > 0 ? x.CostPrice : x.UnitPrice))))
                .OrderByDescending(x => x.Value).Take(10).ToList();

            var cols = new List<ReportColumn>
            {
                new("sku", "SKU"), new("name", "Product"), new("cat", "Category"),
                new("qty", "On Hand"), new("reorder", "Reorder"), new("cost", "Cost Price"),
                new("price", "Unit Price"), new("val", "Stock Value"), new("status", "Status")
            };

            var rows = data.Select(x => new Dictionary<string, string>
            {
                ["sku"] = x.ProductCode,
                ["name"] = x.ProductName,
                ["cat"] = x.Category,
                ["qty"] = x.Qty.ToString("0.##"),
                ["reorder"] = x.Reorder.ToString("0.##"),
                ["cost"] = x.CostPrice.ToString("#,##0.00"),
                ["price"] = x.UnitPrice.ToString("#,##0.00"),
                ["val"] = (x.Qty * (x.CostPrice > 0 ? x.CostPrice : x.UnitPrice)).ToString("#,##0.00"),
                ["status"] = !x.IsActive ? "Inactive" : x.Qty <= x.Reorder ? "Low Stock" : "Active"
            }).ToList();

            return new("Inventory Valuation Report", cards, chart, cols, rows);
        }

        private static async Task<ReportResultDto> BuildProcurementReport(
            Polarity.infrastructure.data.TenantErpDbContext db, DateTime fromUtc, DateTime toUtc, string term)
        {
            var q = db.PurchaseOrders.AsNoTracking().Where(p => p.OrderDate >= fromUtc && p.OrderDate < toUtc);
            if (!string.IsNullOrEmpty(term))
                q = q.Where(p => p.PoNumber.Contains(term) || p.SupplierName.Contains(term));
            var list = await q.OrderByDescending(p => p.OrderDate).ToListAsync();

            var cards = new List<ReportSummaryCardDto>
            {
                new("Purchase Orders", list.Count.ToString("#,##0")),
                new("Total PO Value", "₱" + list.Where(p => p.Status != PurchaseOrderStatus.Cancelled).Sum(p => p.TotalAmount).ToString("#,##0.00")),
                new("Received POs", list.Count(p => p.Status == PurchaseOrderStatus.Received).ToString("#,##0")),
                new("Pending / Open", list.Count(p => p.Status != PurchaseOrderStatus.Received && p.Status != PurchaseOrderStatus.Cancelled).ToString("#,##0"))
            };

            var chart = list.Where(p => p.Status != PurchaseOrderStatus.Cancelled)
                .GroupBy(p => p.SupplierName)
                .Select(g => new ReportChartBarDto(g.Key, g.Sum(x => x.TotalAmount)))
                .OrderByDescending(x => x.Value).Take(10).ToList();

            var cols = new List<ReportColumn>
            {
                new("po", "PO #"), new("date", "Order Date"), new("sup", "Supplier"),
                new("exp", "Expected"), new("total", "Total Amount"), new("status", "Status"), new("by", "Approved By")
            };

            var rows = list.Select(p => new Dictionary<string, string>
            {
                ["po"] = p.PoNumber,
                ["date"] = p.OrderDate.ToLocalTime().ToString("yyyy-MM-dd"),
                ["sup"] = p.SupplierName,
                ["exp"] = p.ExpectedDeliveryDate?.ToLocalTime().ToString("yyyy-MM-dd") ?? "—",
                ["total"] = p.TotalAmount.ToString("#,##0.00"),
                ["status"] = p.Status,
                ["by"] = p.ApprovedBy ?? "—"
            }).ToList();

            return new("Procurement Report", cards, chart, cols, rows);
        }

        private static async Task<ReportResultDto> BuildDeliveryReport(
            Polarity.infrastructure.data.TenantErpDbContext db, DateTime fromUtc, DateTime toUtc, string term)
        {
            var q = db.DeliveryOrders.AsNoTracking().Where(d => d.CreatedAt >= fromUtc && d.CreatedAt < toUtc);
            if (!string.IsNullOrEmpty(term))
                q = q.Where(d => d.DeliveryNumber.Contains(term) || d.CustomerName.Contains(term) || (d.AssignedPersonnel != null && d.AssignedPersonnel.Contains(term)));
            var list = await q.OrderByDescending(d => d.CreatedAt).ToListAsync();

            var cards = new List<ReportSummaryCardDto>
            {
                new("Total Deliveries", list.Count.ToString("#,##0")),
                new("Delivered", list.Count(d => d.Status == DeliveryStatus.Delivered).ToString("#,##0")),
                new("In Transit", list.Count(d => d.Status == DeliveryStatus.InTransit).ToString("#,##0")),
                new("Pending", list.Count(d => d.Status == DeliveryStatus.Pending).ToString("#,##0"))
            };

            var chart = list.GroupBy(d => d.Status).Select(g => new ReportChartBarDto(g.Key, g.Count())).ToList();

            var cols = new List<ReportColumn>
            {
                new("num", "Delivery #"), new("cust", "Customer"), new("addr", "Address"),
                new("driver", "Personnel"), new("sched", "Scheduled"), new("deliv", "Delivered"), new("status", "Status")
            };

            var rows = list.Select(d => new Dictionary<string, string>
            {
                ["num"] = d.DeliveryNumber,
                ["cust"] = d.CustomerName,
                ["addr"] = d.DeliveryAddress,
                ["driver"] = d.AssignedPersonnel ?? "—",
                ["sched"] = d.ScheduledDate.ToLocalTime().ToString("yyyy-MM-dd"),
                ["deliv"] = d.DeliveredDate?.ToLocalTime().ToString("yyyy-MM-dd") ?? "—",
                ["status"] = d.Status
            }).ToList();

            return new("Delivery Operations Report", cards, chart, cols, rows);
        }

        private static async Task<ReportResultDto> BuildFinanceReport(
            Polarity.infrastructure.data.TenantErpDbContext db, DateTime fromUtc, DateTime toUtc, string term)
        {
            var q = db.FinancialTransactions.AsNoTracking().Where(t => t.TransactionDate >= fromUtc && t.TransactionDate < toUtc);
            if (!string.IsNullOrEmpty(term))
                q = q.Where(t => t.Category.Contains(term) || (t.Reference != null && t.Reference.Contains(term)) || (t.Description != null && t.Description.Contains(term)));
            var list = await q.OrderByDescending(t => t.TransactionDate).ToListAsync();

            decimal inc = list.Where(t => t.TransactionType == FinancialTransactionTypes.Income).Sum(t => t.Amount);
            decimal exp = list.Where(t => t.TransactionType == FinancialTransactionTypes.Expense).Sum(t => t.Amount);

            var cards = new List<ReportSummaryCardDto>
            {
                new("Entries", list.Count.ToString("#,##0")),
                new("Total Income", "₱" + inc.ToString("#,##0.00")),
                new("Total Expenses", "₱" + exp.ToString("#,##0.00")),
                new("Net Cash Flow", "₱" + (inc - exp).ToString("#,##0.00"))
            };

            var chart = list.GroupBy(t => t.Category)
                .Select(g => new ReportChartBarDto(g.Key, Math.Abs(g.Sum(x => x.Amount))))
                .OrderByDescending(x => x.Value).Take(10).ToList();

            var cols = new List<ReportColumn>
            {
                new("date", "Date"), new("type", "Type"), new("cat", "Category"),
                new("ref", "Reference"), new("amt", "Amount"), new("desc", "Description")
            };

            var rows = list.Select(t => new Dictionary<string, string>
            {
                ["date"] = t.TransactionDate.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                ["type"] = t.TransactionType,
                ["cat"] = t.Category,
                ["ref"] = t.Reference ?? "—",
                ["amt"] = t.Amount.ToString("#,##0.00"),
                ["desc"] = t.Description ?? ""
            }).ToList();

            return new("Financial Report", cards, chart, cols, rows);
        }

        private static async Task<ReportResultDto> BuildPayrollReport(
            Polarity.infrastructure.data.TenantErpDbContext db, DateTime fromUtc, DateTime toUtc, string term)
        {
            var periods = await db.PayrollPeriods.AsNoTracking()
                .Include(p => p.Records)
                .Where(p => p.StartDate >= fromUtc.Date && p.StartDate <= toUtc.Date)
                .OrderByDescending(p => p.StartDate)
                .ToListAsync();

            var records = periods.SelectMany(p => p.Records.Select(r => new { p.PeriodCode, Record = r })).ToList();
            if (!string.IsNullOrEmpty(term))
                records = records.Where(x => x.Record.EmployeeName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                                             x.PeriodCode.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();

            var cards = new List<ReportSummaryCardDto>
            {
                new("Pay Periods", periods.Count.ToString("#,##0")),
                new("Payslips", records.Count.ToString("#,##0")),
                new("Total Gross", "₱" + records.Sum(x => x.Record.GrossSalary).ToString("#,##0.00")),
                new("Total Net Paid", "₱" + records.Sum(x => x.Record.NetSalary).ToString("#,##0.00"))
            };

            var chart = periods.Select(p => new ReportChartBarDto(p.PeriodCode, p.TotalNet)).Take(10).ToList();

            var cols = new List<ReportColumn>
            {
                new("period", "Period"), new("code", "Emp ID"), new("name", "Employee"),
                new("basic", "Basic"), new("gross", "Gross"), new("ded", "Deductions"),
                new("net", "Net Pay"), new("status", "Status")
            };

            var rows = records.Select(x => new Dictionary<string, string>
            {
                ["period"] = x.PeriodCode,
                ["code"] = x.Record.EmployeeCode,
                ["name"] = x.Record.EmployeeName,
                ["basic"] = x.Record.BasicSalary.ToString("#,##0.00"),
                ["gross"] = x.Record.GrossSalary.ToString("#,##0.00"),
                ["ded"] = x.Record.Deductions.ToString("#,##0.00"),
                ["net"] = x.Record.NetSalary.ToString("#,##0.00"),
                ["status"] = x.Record.Status
            }).ToList();

            return new("Payroll Report", cards, chart, cols, rows);
        }

        private static async Task<ReportResultDto> BuildEmployeeReport(
            Polarity.infrastructure.data.TenantErpDbContext db, string term)
        {
            var q = db.Employees.AsNoTracking().AsQueryable();
            if (!string.IsNullOrEmpty(term))
                q = q.Where(e => e.FullName.Contains(term) || e.EmployeeCode.Contains(term) || e.Position.Contains(term));
            var list = await q.OrderBy(e => e.FullName).ToListAsync();

            var cards = new List<ReportSummaryCardDto>
            {
                new("Total Employees", list.Count.ToString("#,##0")),
                new("Active", list.Count(e => e.IsActive).ToString("#,##0")),
                new("Inactive", list.Count(e => !e.IsActive).ToString("#,##0")),
                new("Monthly Base Salary", "₱" + list.Where(e => e.IsActive).Sum(e => e.BasicSalary).ToString("#,##0.00"))
            };

            var chart = list.GroupBy(e => e.DepartmentName ?? "Unassigned")
                .Select(g => new ReportChartBarDto(g.Key, g.Count())).ToList();

            var cols = new List<ReportColumn>
            {
                new("code", "Emp ID"), new("name", "Full Name"), new("dept", "Department"),
                new("pos", "Position"), new("hired", "Date Hired"), new("sal", "Basic Salary"), new("status", "Status")
            };

            var rows = list.Select(e => new Dictionary<string, string>
            {
                ["code"] = e.EmployeeCode,
                ["name"] = e.FullName,
                ["dept"] = e.DepartmentName ?? "—",
                ["pos"] = e.Position,
                ["hired"] = e.DateHired.ToLocalTime().ToString("yyyy-MM-dd"),
                ["sal"] = e.BasicSalary.ToString("#,##0.00"),
                ["status"] = e.EmploymentStatus
            }).ToList();

            return new("Employee Directory Report", cards, chart, cols, rows);
        }
    }
}

