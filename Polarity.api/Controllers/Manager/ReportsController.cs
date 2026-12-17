using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Polarity.api.Security;
using Polarity.domain.entities;
using Polarity.infrastructure.data;
using Polarity.infrastructure.services;

namespace Polarity.api.Controllers
{
    public record ReportColumn(string Key, string Header);
    public record ReportSummaryCardDto(string Label, string Value);
    public record ReportChartBarDto(string Label, decimal Value);
    public record ReportExecutiveSummaryDto(
        bool IncludeFinancials,
        decimal Income,
        decimal Expenses,
        decimal Profit,
        decimal ProductsSoldUnits,
        int SalesTransactions,
        int ApprovedProductsCount,
        int ApprovedOrdersCount,
        int PendingApprovalsCount,
        string QuickSummaryText);
    public record ReportResultDto(
        string Title,
        List<ReportSummaryCardDto> Cards,
        List<ReportChartBarDto> Chart,
        List<ReportColumn> Columns,
        List<Dictionary<string, string>> Rows,
        ReportExecutiveSummaryDto? ExecutiveSummary = null);

    [ApiController]
    [Route("tenant/{companyId:int}")]
    [Authorize(Policy = Policies.TenantAccess)]
    public class ReportsController : ControllerBase
    {
        private readonly ITenantDbContextFactory _factory;
        private readonly TenantModuleService _moduleService;
        private readonly CloudBackupService _cloudBackup;

        public ReportsController(ITenantDbContextFactory factory, TenantModuleService moduleService, CloudBackupService cloudBackup)
        {
            _factory = factory;
            _moduleService = moduleService;
            _cloudBackup = cloudBackup;
        }

        [HttpGet("reports/{type}")]
        public async Task<IActionResult> GetReport(
            int companyId, string type,
            [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] string? search,
            [FromQuery] string? user = null, [FromQuery] string? module = null,
            [FromQuery] string? action = null, [FromQuery] int? branchId = null)
        {
            string lowerType = type.ToLowerInvariant();
            string? requiredModule = lowerType switch
            {
                "procurement" or "supplier_purchases" or "purchase_cost_history" or "procurement_approvals" or "procurement_pending" or "procurement_approved" => ErpModules.Procurement,
                "deliveries" or "deliveries_pending" or "deliveries_approved" => ErpModules.Deliveries,
                "finance" or "vat" or "tax" or "income_breakdown" or "expense_breakdown" or "income_statement"
                    or "cash_flow" or "ar_aging" or "ap_aging" or "product_profitability" or "branch_profitability"
                    or "finance_pending" or "finance_approved" => ErpModules.Finance,
                "payroll" or "payroll_deductions" or "sss_contributions" or "philhealth_contributions"
                    or "pagibig_contributions" or "withholding_tax" or "payroll_approvals" or "unreleased_payroll"
                    or "payroll_pending" or "payroll_approved" => ErpModules.Payroll,
                "leave_pending" or "leave_approved" => ErpModules.LeaveAttendance,
                "stock_movements" or "low_stock" or "inventory_valuation" or "inventory_pending" => ErpModules.Inventory,
                "sales_approved" => ErpModules.Sales,
                "sales_by_branch" or "employees_by_branch" => ErpModules.Branches,
                _ => null
            };
            if (requiredModule != null && !await _moduleService.IsModuleEnabledAsync(companyId, requiredModule))
                throw new BusinessRuleException($"The '{requiredModule}' module is not enabled for your organization.", 403);

            if (lowerType == "branch_profitability" && !await _moduleService.IsModuleEnabledAsync(companyId, ErpModules.Branches))
                throw new BusinessRuleException("The 'Branches' module is not enabled for your organization.", 403);

            bool isAdminOrAbove = User.IsInRole(Roles.Administrator) || User.IsInRole(Roles.SuperAdmin);
            bool isManagerOrAbove = isAdminOrAbove || User.IsInRole(Roles.Manager);

            if (!isManagerOrAbove && lowerType is not ("summary" or "pending_modules" or "approved_modules" or "sales" or "sales_approved" or "inventory" or "stock_movements" or "low_stock" or "inventory_pending" or "deliveries" or "deliveries_pending" or "deliveries_approved" or "movements" or "audit" or "audit_logs"))
                throw new BusinessRuleException("You do not have permission to view this management report.", 403);

            await using var db = await _factory.CreateAsync(companyId);
            if (!isManagerOrAbove)
            {
                var actor = User.ToActor();
                if (actor.BranchId.HasValue &&
                    await db.Branches.AsNoTracking().AnyAsync(b => b.BranchId == actor.BranchId.Value && !b.IsHeadOffice))
                {
                    branchId = actor.BranchId.Value;
                }
            }
            var startUtc = (from ?? DateTime.Today.AddDays(-30)).ToUniversalTime();
            var endUtc = (to ?? DateTime.Today.AddDays(1)).ToUniversalTime();
            var term = search?.Trim() ?? "";
            var enabled = await _moduleService.GetEnabledModulesAsync(companyId);

            ReportResultDto? result = lowerType switch
            {
                "sales" => await BuildSalesReport(db, startUtc, endUtc, term, branchId),
                "sales_by_product" => await ReportBuildersExtended.BuildSalesByProductAsync(db, startUtc, endUtc, term, branchId),
                "sales_by_employee" => await ReportBuildersExtended.BuildSalesByEmployeeAsync(db, startUtc, endUtc, term, branchId),
                "sales_by_branch" => await ReportBuildersExtended.BuildSalesByBranchAsync(db, startUtc, endUtc, term, branchId),

                "inventory" or "inventory_valuation" => await BuildInventoryReport(db, term, branchId),
                "stock_movements" => await BuildStockMovementsReport(db, enabled, isManagerOrAbove, startUtc, endUtc, term, branchId),
                "low_stock" => await ReportBuildersExtended.BuildLowStockReportAsync(db, term, branchId),
                "product_profitability" => await ReportBuildersExtended.BuildProductProfitabilityReportAsync(db, startUtc, endUtc, term, branchId),

                "procurement" => await BuildProcurementReport(db, startUtc, endUtc, term, branchId),
                "supplier_purchases" => await ReportBuildersExtended.BuildSupplierPurchasesReportAsync(db, startUtc, endUtc, term, branchId),
                "purchase_cost_history" => await ReportBuildersExtended.BuildPurchaseCostHistoryReportAsync(db, startUtc, endUtc, term, branchId),
                "procurement_approvals" => await ReportBuildersExtended.BuildApprovalReportAsync(db, enabled, isManagerOrAbove, startUtc, endUtc, branchId, term, "Procurement"),

                "deliveries" => await BuildDeliveryReport(db, startUtc, endUtc, term, branchId),

                "finance" => await BuildFinanceReport(db, startUtc, endUtc, term, branchId),
                "income_breakdown" => await ReportBuildersExtended.BuildFinanceCategoryReportAsync(db, FinancialTransactionTypes.Income, startUtc, endUtc, term, branchId),
                "expense_breakdown" => await ReportBuildersExtended.BuildFinanceCategoryReportAsync(db, FinancialTransactionTypes.Expense, startUtc, endUtc, term, branchId),
                "income_statement" or "cash_flow" => await ReportBuildersExtended.BuildFinancialStatementReportAsync(db, lowerType, startUtc, endUtc, branchId),
                "ar_aging" => await ReportBuildersExtended.BuildAgingReportAsync(db, "AR", term, branchId),
                "ap_aging" => await ReportBuildersExtended.BuildAgingReportAsync(db, "AP", term, branchId),
                "branch_profitability" => await ReportBuildersExtended.BuildBranchProfitabilityReportAsync(db, startUtc, endUtc, term, branchId),
                "vat" or "tax" => await BuildVatTaxReport(db, startUtc, endUtc, term, branchId),

                "payroll" => await BuildPayrollReport(db, startUtc, endUtc, term, branchId),
                "payroll_deductions" or "sss_contributions" or "philhealth_contributions"
                    or "pagibig_contributions" or "withholding_tax"
                    => await ReportBuildersExtended.BuildPayrollStatutoryReportAsync(db, lowerType, startUtc, endUtc, term, branchId),
                "payroll_approvals" => await ReportBuildersExtended.BuildPayrollWorkflowReportAsync(db, false, startUtc, endUtc, term, branchId),
                "unreleased_payroll" => await ReportBuildersExtended.BuildPayrollWorkflowReportAsync(db, true, startUtc, endUtc, term, branchId),

                "employees" => await BuildEmployeeReport(db, term, branchId),
                "hiring_history" or "termination_history" => await ReportBuildersExtended.BuildEmployeeLifecycleReportAsync(db, lowerType, startUtc, endUtc, term),
                "employees_by_dept" => await ReportBuildersExtended.BuildEmployeesByGroupAsync(db, false, term),
                "employees_by_branch" => await ReportBuildersExtended.BuildEmployeesByGroupAsync(db, true, term),

                "summary" => await ReportBuildersExtended.BuildExecutiveModuleSummaryReportAsync(db, enabled, isManagerOrAbove, isAdminOrAbove, startUtc, endUtc, branchId, term),
                "pending_modules" => await ReportBuildersExtended.BuildAllPendingModulesReportAsync(db, enabled, isManagerOrAbove, isAdminOrAbove, startUtc, endUtc, branchId, term),
                "approved_modules" => await ReportBuildersExtended.BuildAllApprovedModulesReportAsync(db, enabled, isManagerOrAbove, isAdminOrAbove, startUtc, endUtc, branchId, term),
                "procurement_pending" => await ReportBuildersExtended.BuildAllPendingModulesReportAsync(db, enabled, isManagerOrAbove, isAdminOrAbove, startUtc, endUtc, branchId, term, "Procurement"),
                "procurement_approved" => await ReportBuildersExtended.BuildAllApprovedModulesReportAsync(db, enabled, isManagerOrAbove, isAdminOrAbove, startUtc, endUtc, branchId, term, "Procurement"),
                "deliveries_pending" => await ReportBuildersExtended.BuildAllPendingModulesReportAsync(db, enabled, isManagerOrAbove, isAdminOrAbove, startUtc, endUtc, branchId, term, "Deliveries"),
                "deliveries_approved" => await ReportBuildersExtended.BuildAllApprovedModulesReportAsync(db, enabled, isManagerOrAbove, isAdminOrAbove, startUtc, endUtc, branchId, term, "Deliveries"),
                "finance_pending" => await ReportBuildersExtended.BuildAllPendingModulesReportAsync(db, enabled, isManagerOrAbove, isAdminOrAbove, startUtc, endUtc, branchId, term, "Finance & Tax"),
                "finance_approved" => await ReportBuildersExtended.BuildAllApprovedModulesReportAsync(db, enabled, isManagerOrAbove, isAdminOrAbove, startUtc, endUtc, branchId, term, "Finance & Tax"),
                "payroll_pending" => await ReportBuildersExtended.BuildAllPendingModulesReportAsync(db, enabled, isManagerOrAbove, isAdminOrAbove, startUtc, endUtc, branchId, term, "Payroll"),
                "payroll_approved" => await ReportBuildersExtended.BuildAllApprovedModulesReportAsync(db, enabled, isManagerOrAbove, isAdminOrAbove, startUtc, endUtc, branchId, term, "Payroll"),
                "leave_pending" => await ReportBuildersExtended.BuildAllPendingModulesReportAsync(db, enabled, isManagerOrAbove, isAdminOrAbove, startUtc, endUtc, branchId, term, "Leave & Attendance"),
                "leave_approved" => await ReportBuildersExtended.BuildAllApprovedModulesReportAsync(db, enabled, isManagerOrAbove, isAdminOrAbove, startUtc, endUtc, branchId, term, "Leave & Attendance"),
                "inventory_pending" => await ReportBuildersExtended.BuildAllPendingModulesReportAsync(db, enabled, isManagerOrAbove, isAdminOrAbove, startUtc, endUtc, branchId, term, "Inventory"),
                "sales_approved" => await ReportBuildersExtended.BuildAllApprovedModulesReportAsync(db, enabled, isManagerOrAbove, isAdminOrAbove, startUtc, endUtc, branchId, term, "Sales & POS"),

                "approvals" => await ReportBuildersExtended.BuildApprovalReportAsync(db, enabled, isManagerOrAbove, startUtc, endUtc, branchId, term),
                "user_activity" => await ReportBuildersExtended.BuildUserActivityReportAsync(db, startUtc, endUtc, term),
                "voided_transactions" => await ReportBuildersExtended.BuildVoidedTransactionsReportAsync(db, startUtc, endUtc, term),
                "movements" or "audit" or "audit_logs" => await BuildAllMovementsReport(db, enabled, isManagerOrAbove, isAdminOrAbove, startUtc, endUtc, term, user, module, action, branchId),
                _ => null
            };

            if (result == null) return BadRequest("Unknown report type.");

            var exec = await BuildExecutiveSummaryAsync(db, enabled, isManagerOrAbove, startUtc, endUtc, branchId);
            return Ok(result with { ExecutiveSummary = exec });
        }

        private static async Task<ReportExecutiveSummaryDto> BuildExecutiveSummaryAsync(
            TenantErpDbContext db, string[] enabledModules, bool isManagerOrAbove,
            DateTime fromUtc, DateTime toUtc, int? branchId)
        {
            var enabledSet = enabledModules.ToHashSet(StringComparer.OrdinalIgnoreCase);

            var salesQ = db.Sales.AsNoTracking().Include(s => s.Items)
                .Where(s => s.SaleDate >= fromUtc && s.SaleDate < toUtc && s.Status != SaleStatus.Voided);
            if (branchId.HasValue) salesQ = salesQ.Where(s => s.BranchId == branchId.Value);
            var periodSales = await salesQ.ToListAsync();

            int salesTxCount = periodSales.Count;
            decimal unitsSold = periodSales.SelectMany(s => s.Items)
                .Sum(i => Math.Max(0m, i.Quantity - i.ReturnedQuantity));

            int activeProducts = await db.Products.AsNoTracking().CountAsync(p => p.IsActive);

            int approvedPos = 0;
            if (enabledSet.Contains(ErpModules.Procurement))
            {
                var poQ = db.PurchaseOrders.AsNoTracking()
                    .Where(p => p.OrderDate >= fromUtc && p.OrderDate < toUtc &&
                                (p.Status == PurchaseOrderStatus.Approved ||
                                 p.Status == PurchaseOrderStatus.PartiallyReceived ||
                                 p.Status == PurchaseOrderStatus.Received));
                if (branchId.HasValue) poQ = poQ.Where(p => p.BranchId == branchId.Value);
                approvedPos = await poQ.CountAsync();
            }

            int pendingApprovals = 0;
            if (isManagerOrAbove)
            {
                var appSummary = await new ApprovalService().GetSummaryAsync(db, enabledModules, isManagerOrAbove, null, null, branchId);
                pendingApprovals = appSummary.Pending;
            }

            decimal income;
            decimal expenses = 0m;
            decimal profit = 0m;
            bool includeFinancials = isManagerOrAbove;

            if (!isManagerOrAbove)
            {
                income = periodSales.Sum(s => s.Total - s.RefundedAmount);
            }
            else if (enabledSet.Contains(ErpModules.Finance))
            {
                var fin = await new FinanceService(db).GetSummaryAsync(fromUtc, toUtc, 480, branchId);
                income = fin.TotalRevenue;
                expenses = fin.CostOfGoodsSold + fin.TotalExpenses;
                profit = fin.NetProfit;
            }
            else
            {
                income = periodSales.Sum(s => s.Total - s.RefundedAmount);
                expenses = periodSales.SelectMany(s => s.Items)
                    .Sum(i => Math.Round(Math.Max(0m, i.Quantity - i.ReturnedQuantity) * i.UnitCost, 2, MidpointRounding.AwayFromZero));
                profit = income - expenses;
            }

            var summaryParts = new List<string>
            {
                $"Products Sold: {unitsSold:#,##0.##} units ({salesTxCount:#,##0} orders)",
                $"Approved/Active Products: {activeProducts:#,##0}"
            };
            if (enabledSet.Contains(ErpModules.Procurement))
                summaryParts.Add($"Approved POs: {approvedPos:#,##0}");
            if (isManagerOrAbove)
                summaryParts.Add($"Pending Approvals: {pendingApprovals:#,##0}");

            return new ReportExecutiveSummaryDto(
                includeFinancials,
                Math.Round(income, 2, MidpointRounding.AwayFromZero),
                Math.Round(expenses, 2, MidpointRounding.AwayFromZero),
                Math.Round(profit, 2, MidpointRounding.AwayFromZero),
                unitsSold,
                salesTxCount,
                activeProducts,
                approvedPos,
                pendingApprovals,
                string.Join("  |  ", summaryParts));
        }

        [HttpGet("backup/export")]
        [Authorize(Policy = Policies.AdminOrAbove)]
        [RequiresModule(ErpModules.Backup)]
        public async Task<IActionResult> ExportBackup(int companyId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var snapshot = new
            {
                ExportedAtUtc = DateTime.UtcNow,
                CompanyId = companyId,
                ExportedBy = User.ToActor().Name,
                Categories = await db.ProductCategories.AsNoTracking().ToListAsync(),
                Products = await db.Products.AsNoTracking().ToListAsync(),
                Inventories = await db.Inventories.AsNoTracking().ToListAsync(),
                Customers = await db.Customers.AsNoTracking().ToListAsync(),
                Suppliers = await db.Suppliers.AsNoTracking().ToListAsync(),
                Sales = await db.Sales.AsNoTracking().Include(s => s.Items).ToListAsync(),
                PurchaseOrders = await db.PurchaseOrders.AsNoTracking().Include(p => p.Items).ToListAsync(),
                DeliveryOrders = await db.DeliveryOrders.AsNoTracking().ToListAsync(),
                FinancialTransactions = await db.FinancialTransactions.AsNoTracking().ToListAsync(),
                TaxConfigurations = await db.TaxConfigurations.AsNoTracking().ToListAsync(),
                TaxAdjustments = await db.TaxAdjustments.AsNoTracking().ToListAsync(),
                TaxPayments = await db.TaxPayments.AsNoTracking().ToListAsync(),
                Departments = await db.Departments.AsNoTracking().ToListAsync(),
                Employees = await db.Employees.AsNoTracking().ToListAsync(),
                PayrollPeriods = await db.PayrollPeriods.AsNoTracking().Include(p => p.Records).ToListAsync(),
                Branches = await db.Branches.AsNoTracking().ToListAsync()
            };

            StockLedger.Audit(db, User.ToActor(), "Backup Exported", "System", companyId.ToString(), "Full tenant JSON backup exported");
            await db.SaveChangesAsync();
            return Ok(snapshot);
        }

        [HttpGet("backup/cloud-status")]
        [Authorize(Policy = Policies.AdminOrAbove)]
        [RequiresModule(ErpModules.Backup)]
        public async Task<IActionResult> GetCloudBackupStatus(int companyId, [FromQuery] bool checkConnection = false) =>
            Ok(await _cloudBackup.GetTenantStatusAsync(companyId, checkConnection));

        [HttpPost("backup/sync-to-cloud")]
        [Authorize(Policy = Policies.AdminOrAbove)]
        [RequiresModule(ErpModules.Backup)]
        public async Task<IActionResult> SyncToCloudBackup(int companyId) =>
            Ok(await _cloudBackup.SyncTenantToCloudAsync(companyId, User.ToActor()));

        [HttpPost("backup/restore-from-cloud")]
        [Authorize(Policy = Policies.AdminOrAbove)]
        [RequiresModule(ErpModules.Backup)]
        public async Task<IActionResult> RestoreFromCloudBackup(int companyId) =>
            Ok(await _cloudBackup.RestoreTenantFromCloudAsync(companyId, User.ToActor()));

        private static async Task<ReportResultDto> BuildSalesReport(TenantErpDbContext db, DateTime fromUtc, DateTime toUtc, string term, int? branchId = null)
        {
            var q = db.Sales.AsNoTracking().Include(s => s.Items)
                .Where(s => s.SaleDate >= fromUtc && s.SaleDate < toUtc);
            if (branchId.HasValue) q = q.Where(s => s.BranchId == branchId.Value);
            if (!string.IsNullOrEmpty(term))
                q = q.Where(s => s.SaleNumber.Contains(term) ||
                                 (s.CustomerName != null && s.CustomerName.Contains(term)) ||
                                 s.CashierName.Contains(term) ||
                                 s.TaxClassification.Contains(term) ||
                                 s.Items.Any(i => i.ProductName.Contains(term) || i.ProductCode.Contains(term)));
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
                .Select(g => new ReportChartBarDto(g.Key, g.Sum(x => x.Total - x.RefundedAmount))).TakeLast(12).ToList();
            var cols = new List<ReportColumn>
            {
                new("num", "Invoice #"), new("date", "Date"), new("cust", "Customer"),
                new("items", "Items Sold"), new("cashier", "Cashier / By"),
                new("pay", "Payment"), new("cls", "Taxable Status"), new("sub", "Subtotal"), new("disc", "Discount"),
                new("tax", "VAT / Tax"), new("total", "Total"), new("status", "Status")
            };
            var rows = list.Select(s => new Dictionary<string, string>
            {
                ["num"] = s.SaleNumber,
                ["date"] = s.SaleDate.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                ["cust"] = s.CustomerName ?? "Walk-in",
                ["items"] = FormatSaleItems(s),
                ["cashier"] = string.IsNullOrWhiteSpace(s.CashierName) ? "—" : s.CashierName,
                ["pay"] = s.PaymentMethod,
                ["cls"] = FormatTaxableStatus(s.TaxClassification),
                ["sub"] = s.Subtotal.ToString("#,##0.00"),
                ["disc"] = s.DiscountAmount.ToString("#,##0.00"),
                ["tax"] = s.TaxAmount.ToString("#,##0.00"),
                ["total"] = s.Total.ToString("#,##0.00"),
                ["status"] = s.Status
            }).ToList();
            return new("Sales Report", cards, chart, cols, rows);
        }

        private static async Task<ReportResultDto> BuildInventoryReport(TenantErpDbContext db, string term, int? branchId = null)
        {
            var data = branchId.HasValue
                ? await (
                    from p in db.Products.AsNoTracking()
                    join bi in db.BranchInventories.AsNoTracking().Where(x => x.BranchId == branchId.Value) on p.ProductId equals bi.ProductId into binvs
                    from bi in binvs.DefaultIfEmpty()
                    join i in db.Inventories.AsNoTracking() on p.ProductId equals i.ProductId into invs
                    from i in invs.DefaultIfEmpty()
                    join c in db.ProductCategories.AsNoTracking() on p.CategoryId equals c.CategoryId into cats
                    from c in cats.DefaultIfEmpty()
                    select new
                    {
                        p.ProductCode, p.ProductName,
                        Category = c != null ? c.CategoryName : "Uncategorized",
                        Qty = bi != null ? bi.QuantityOnHand : 0m,
                        Reorder = (bi != null && bi.ReorderLevel > 0) ? bi.ReorderLevel : (i != null ? i.ReorderLevel : 0m),
                        CostPrice = (bi != null && bi.AverageCost > 0) ? bi.AverageCost : p.CostPrice,
                        p.UnitPrice, p.IsActive
                    }).ToListAsync()
                : await (
                    from p in db.Products.AsNoTracking()
                    join i in db.Inventories.AsNoTracking() on p.ProductId equals i.ProductId into invs
                    from i in invs.DefaultIfEmpty()
                    join c in db.ProductCategories.AsNoTracking() on p.CategoryId equals c.CategoryId into cats
                    from c in cats.DefaultIfEmpty()
                    select new
                    {
                        p.ProductCode, p.ProductName,
                        Category = c != null ? c.CategoryName : "Uncategorized",
                        Qty = i != null ? i.QuantityOnHand : 0m, Reorder = i != null ? i.ReorderLevel : 0m,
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
                ["sku"] = x.ProductCode, ["name"] = x.ProductName, ["cat"] = x.Category,
                ["qty"] = x.Qty.ToString("0.##"), ["reorder"] = x.Reorder.ToString("0.##"),
                ["cost"] = x.CostPrice.ToString("#,##0.00"), ["price"] = x.UnitPrice.ToString("#,##0.00"),
                ["val"] = (x.Qty * (x.CostPrice > 0 ? x.CostPrice : x.UnitPrice)).ToString("#,##0.00"),
                ["status"] = !x.IsActive ? "Inactive" : x.Qty <= x.Reorder ? "Low Stock" : "Active"
            }).ToList();
            return new("Inventory Valuation Report", cards, chart, cols, rows);
        }

        private static async Task<ReportResultDto> BuildProcurementReport(TenantErpDbContext db, DateTime fromUtc, DateTime toUtc, string term, int? branchId = null)
        {
            var q = db.PurchaseOrders.AsNoTracking().Include(p => p.Items)
                .Where(p => p.OrderDate >= fromUtc && p.OrderDate < toUtc);
            if (branchId.HasValue) q = q.Where(p => p.BranchId == branchId.Value);
            if (!string.IsNullOrEmpty(term))
                q = q.Where(p => p.PoNumber.Contains(term) || p.SupplierName.Contains(term) ||
                                 (p.LinkedDeliveryNumber != null && p.LinkedDeliveryNumber.Contains(term)) ||
                                 (p.ApprovedBy != null && p.ApprovedBy.Contains(term)) ||
                                 p.CreatedBy.Contains(term) ||
                                 p.TaxClassification.Contains(term) ||
                                 p.Items.Any(i => i.ProductName.Contains(term) || i.ProductCode.Contains(term)));
            var list = await q.OrderByDescending(p => p.OrderDate).ToListAsync();

            var supplierIds = list.Select(p => p.SupplierId).Distinct().ToList();
            var poIds = list.Select(p => p.PurchaseOrderId).ToList();
            var supplierVat = supplierIds.Count == 0
                ? new Dictionary<int, bool>()
                : await db.Suppliers.AsNoTracking()
                    .Where(s => supplierIds.Contains(s.SupplierId))
                    .ToDictionaryAsync(s => s.SupplierId, s => s.IsVatRegistered);
            var receipts = poIds.Count == 0
                ? new List<GoodsReceipt>()
                : await db.GoodsReceipts.AsNoTracking()
                    .Where(g => poIds.Contains(g.PurchaseOrderId))
                    .OrderByDescending(g => g.ReceivedDate)
                    .ToListAsync();
            var receivedByPo = receipts
                .GroupBy(g => g.PurchaseOrderId)
                .ToDictionary(
                    g => g.Key,
                    g => string.Join(", ", g.Select(x => x.ReceivedBy).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct()));

            var valid = list.Where(p => p.Status != PurchaseOrderStatus.Cancelled).ToList();
            decimal totalVariance = valid.Sum(p => p.PriceVarianceAmount);
            decimal totalDelayDisc = valid.Sum(p => p.DelayDiscountAmount);
            int delayedCount = valid.Count(p => p.IsDelayed);

            var cards = new List<ReportSummaryCardDto>
            {
                new("Purchase Orders", list.Count.ToString("#,##0")),
                new("Total PO Value", "₱" + valid.Sum(p => p.TotalAmount).ToString("#,##0.00")),
                new("Price Variance", (totalVariance >= 0 ? "+₱" : "-₱") + Math.Abs(totalVariance).ToString("#,##0.00")),
                new("Delayed (Discounts)", $"{delayedCount} (-₱{totalDelayDisc:#,##0.00})")
            };
            var chart = valid
                .GroupBy(p => p.SupplierName).Select(g => new ReportChartBarDto(g.Key, g.Sum(x => x.TotalAmount)))
                .OrderByDescending(x => x.Value).Take(10).ToList();
            var cols = new List<ReportColumn>
            {
                new("po", "PO #"), new("date", "Order Date"), new("sup", "Supplier"),
                new("items", "Items Ordered"),
                new("deliv", "Delivery #"), new("exp", "Expected Arrival"),
                new("pvar", "Price Change"), new("delay", "Delay / Discount"),
                new("cls", "Taxable Status"), new("vat", "Input VAT"),
                new("total", "Total Amount"), new("status", "Status"),
                new("cby", "Created By"), new("by", "Approved By"), new("rby", "Received By")
            };
            var rows = list.Select(p =>
            {
                bool supVat = !supplierVat.TryGetValue(p.SupplierId, out var isVat) || isVat;
                string pVarText = p.PriceVarianceAmount == 0m
                    ? "No Change"
                    : (p.PriceVarianceAmount > 0m ? $"+₱{p.PriceVarianceAmount:#,##0.00}" : $"-₱{Math.Abs(p.PriceVarianceAmount):#,##0.00}");
                string delayText = p.IsDelayed
                    ? (p.DelayDiscountAmount > 0m ? $"Delayed (-₱{p.DelayDiscountAmount:#,##0.00})" : "Delayed")
                    : "On Schedule";
                receivedByPo.TryGetValue(p.PurchaseOrderId, out var recBy);
                return new Dictionary<string, string>
                {
                    ["po"] = p.PoNumber,
                    ["date"] = p.OrderDate.ToLocalTime().ToString("yyyy-MM-dd"),
                    ["sup"] = p.SupplierName,
                    ["items"] = FormatPoItems(p),
                    ["deliv"] = p.LinkedDeliveryNumber ?? "—",
                    ["exp"] = p.ExpectedDeliveryDate?.ToLocalTime().ToString("yyyy-MM-dd") ?? "—",
                    ["pvar"] = pVarText,
                    ["delay"] = delayText,
                    ["cls"] = FormatTaxableStatus(p.TaxClassification, supVat),
                    ["vat"] = p.InputVatAmount.ToString("#,##0.00"),
                    ["total"] = p.TotalAmount.ToString("#,##0.00"),
                    ["status"] = p.Status,
                    ["cby"] = string.IsNullOrWhiteSpace(p.CreatedBy) ? "—" : p.CreatedBy,
                    ["by"] = string.IsNullOrWhiteSpace(p.ApprovedBy) ? "Pending" : p.ApprovedBy,
                    ["rby"] = string.IsNullOrWhiteSpace(recBy) ? "—" : recBy
                };
            }).ToList();
            return new("Procurement Report", cards, chart, cols, rows);
        }

        private static async Task<ReportResultDto> BuildDeliveryReport(TenantErpDbContext db, DateTime fromUtc, DateTime toUtc, string term, int? branchId = null)
        {
            var q = db.DeliveryOrders.AsNoTracking().Where(d => d.CreatedAt >= fromUtc && d.CreatedAt < toUtc);
            if (branchId.HasValue)
                q = q.Where(d => d.BranchId == branchId.Value || d.SourceBranchId == branchId.Value || d.TargetBranchId == branchId.Value);
            if (!string.IsNullOrEmpty(term))
                q = q.Where(d => d.DeliveryNumber.Contains(term) || d.CustomerName.Contains(term) ||
                                 (d.PoNumber != null && d.PoNumber.Contains(term)) ||
                                 (d.SupplierName != null && d.SupplierName.Contains(term)) ||
                                 (d.ReceivedBy != null && d.ReceivedBy.Contains(term)) ||
                                 (d.AssignedPersonnel != null && d.AssignedPersonnel.Contains(term)));
            var list = await q.OrderByDescending(d => d.CreatedAt).ToListAsync();

            var cards = new List<ReportSummaryCardDto>
            {
                new("Total Deliveries", $"{list.Count:#,##0} ({list.Count(d => d.DeliveryType == DeliveryTypes.InboundProcurement)} PO)"),
                new("Delivered / Received", list.Count(d => d.Status == DeliveryStatus.Delivered).ToString("#,##0")),
                new("Pending / In Transit", list.Count(d => d.Status == DeliveryStatus.Pending || d.Status == DeliveryStatus.InTransit).ToString("#,##0")),
                new("Delayed Shipments", list.Count(d => d.IsDelayed).ToString("#,##0"))
            };
            var chart = list.GroupBy(d => d.Status).Select(g => new ReportChartBarDto(g.Key, g.Count())).ToList();
            var cols = new List<ReportColumn>
            {
                new("num", "Delivery #"), new("type", "Type"), new("ref", "PO / Sale #"),
                new("party", "Supplier / Customer"), new("driver", "Assigned To"),
                new("sched", "Expected Arrival"), new("deliv", "Received / Delivered"),
                new("delay", "Delay / Discount"), new("recby", "Received By / Proof"), new("status", "Status")
            };
            var rows = list.Select(d =>
            {
                bool isIn = d.DeliveryType == DeliveryTypes.InboundProcurement;
                bool isTx = d.DeliveryType == DeliveryTypes.BranchTransfer;
                string delayStr = d.IsDelayed
                    ? (d.DelayDiscountAmount > 0m ? $"Delayed (-₱{d.DelayDiscountAmount:#,##0.00})" : "Delayed")
                    : "On Time";
                return new Dictionary<string, string>
                {
                    ["num"] = d.DeliveryNumber,
                    ["type"] = isIn ? "Inbound PO" : (isTx ? "Branch Transfer" : "Outbound Sale"),
                    ["ref"] = isIn ? (d.PoNumber ?? "—") : (isTx ? (d.TransferProductName ?? "Stock Transfer") : (d.SaleNumber ?? "—")),
                    ["party"] = isTx ? $"{d.SupplierName ?? "Main"} -> {d.CustomerName}" : (isIn ? (d.SupplierName ?? d.CustomerName) : d.CustomerName),
                    ["driver"] = d.AssignedPersonnel ?? "—",
                    ["sched"] = d.ScheduledDate.ToLocalTime().ToString("yyyy-MM-dd"),
                    ["deliv"] = d.DeliveredDate?.ToLocalTime().ToString("yyyy-MM-dd") ?? "—",
                    ["delay"] = delayStr,
                    ["recby"] = d.ReceivedBy ?? d.ProofOfDelivery ?? "—",
                    ["status"] = d.Status
                };
            }).ToList();
            return new("Delivery Operations Report", cards, chart, cols, rows);
        }

        private static async Task<ReportResultDto> BuildFinanceReport(TenantErpDbContext db, DateTime fromUtc, DateTime toUtc, string term, int? branchId = null)
        {
            var q = db.FinancialTransactions.AsNoTracking().Where(t => t.TransactionDate >= fromUtc && t.TransactionDate < toUtc);
            if (branchId.HasValue) q = q.Where(t => t.BranchId == branchId.Value);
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
            var chart = list.GroupBy(t => t.Category).Select(g => new ReportChartBarDto(g.Key, Math.Abs(g.Sum(x => x.Amount))))
                .OrderByDescending(x => x.Value).Take(10).ToList();
            var cols = new List<ReportColumn>
            {
                new("date", "Date"), new("type", "Type"), new("cat", "Category"),
                new("ref", "Reference"), new("amt", "Amount"), new("desc", "Description")
            };
            var rows = list.Select(t => new Dictionary<string, string>
            {
                ["date"] = t.TransactionDate.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                ["type"] = t.TransactionType, ["cat"] = t.Category,
                ["ref"] = t.Reference ?? "—", ["amt"] = t.Amount.ToString("#,##0.00"), ["desc"] = t.Description ?? ""
            }).ToList();
            return new("Financial Report", cards, chart, cols, rows);
        }

        private static async Task<ReportResultDto> BuildVatTaxReport(TenantErpDbContext db, DateTime fromUtc, DateTime toUtc, string term, int? branchId = null)
        {
            var ws = await new FinanceService(db).GetTaxWorkspaceAsync(fromUtc, toUtc, "Custom", null, null, 480, branchId);
            var sum = ws.Summary;

            var cards = new List<ReportSummaryCardDto>
            {
                new("Output VAT (12%)", "₱" + sum.OutputVat.ToString("#,##0.00")),
                new("Eligible Input VAT", "₱" + sum.EligibleInputVat.ToString("#,##0.00")),
                new("Net VAT Payable", sum.AvailableVatCredit > 0
                    ? $"₱0.00 (Credit ₱{sum.AvailableVatCredit:#,##0.00})"
                    : "₱" + sum.NetVatPayable.ToString("#,##0.00")),
                new("Unpaid Tax Balance", "₱" + (sum.RemainingVatPayable + sum.RemainingCorporateTaxPayable).ToString("#,##0.00"))
            };

            var chart = new List<ReportChartBarDto>
            {
                new("Output VAT", sum.OutputVat),
                new("Input VAT", sum.EligibleInputVat),
                new("Net VAT Payable", sum.NetVatPayable),
                new("VAT Paid", sum.VatPaid),
                new("Corp Tax Due", sum.CorporateTaxExpense)
            };

            var cols = new List<ReportColumn>
            {
                new("date", "Date"), new("mod", "Source"), new("doc", "Doc #"),
                new("party", "Party / Details"), new("cls", "Classification"),
                new("net", "Net (ex-VAT)"), new("vat", "VAT / Paid"), new("gross", "Total"), new("status", "Status")
            };

            var rows = new List<Dictionary<string, string>>();
            foreach (var t in ws.Transactions)
            {
                if (!string.IsNullOrEmpty(term) &&
                    !t.DocumentNumber.Contains(term, StringComparison.OrdinalIgnoreCase) &&
                    !t.PartyName.Contains(term, StringComparison.OrdinalIgnoreCase) &&
                    !t.TaxClassification.Contains(term, StringComparison.OrdinalIgnoreCase))
                    continue;

                rows.Add(new Dictionary<string, string>
                {
                    ["date"] = t.Date.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                    ["mod"] = t.SourceModule,
                    ["doc"] = t.DocumentNumber,
                    ["party"] = $"{t.PartyName} ({t.PartyVatStatus})",
                    ["cls"] = $"{t.TaxClassification} ({t.PricingMode})",
                    ["net"] = t.NetAmount.ToString("#,##0.00"),
                    ["vat"] = t.VatAmount.ToString("#,##0.00"),
                    ["gross"] = t.GrossAmount.ToString("#,##0.00"),
                    ["status"] = t.Status
                });
            }

            foreach (var p in ws.Payments)
            {
                if (!string.IsNullOrEmpty(term) &&
                    !p.PaymentNumber.Contains(term, StringComparison.OrdinalIgnoreCase) &&
                    !p.TaxType.Contains(term, StringComparison.OrdinalIgnoreCase) &&
                    !(p.BirReferenceNumber?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false))
                    continue;

                rows.Add(new Dictionary<string, string>
                {
                    ["date"] = p.PaymentDate.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                    ["mod"] = "Tax Payment",
                    ["doc"] = p.PaymentNumber,
                    ["party"] = $"{p.TaxType} ({p.TaxPeriod}) BIR: {p.BirReferenceNumber ?? "—"}",
                    ["cls"] = p.PaymentMethod,
                    ["net"] = p.AmountPayable.ToString("#,##0.00"),
                    ["vat"] = p.AmountPaid.ToString("#,##0.00"),
                    ["gross"] = p.AmountPaid.ToString("#,##0.00"),
                    ["status"] = "Paid"
                });
            }

            return new("Philippine VAT & Tax Summary Report", cards, chart, cols, rows);
        }

        private static async Task<ReportResultDto> BuildPayrollReport(TenantErpDbContext db, DateTime fromUtc, DateTime toUtc, string term, int? branchId = null)
        {
            var qPeriods = db.PayrollPeriods.AsNoTracking().Include(p => p.Records)
                .Where(p => p.StartDate >= fromUtc.Date && p.StartDate <= toUtc.Date);
            if (branchId.HasValue) qPeriods = qPeriods.Where(p => p.BranchId == branchId.Value || p.BranchId == null);
            var periods = await qPeriods.OrderByDescending(p => p.StartDate).ToListAsync();
            Dictionary<int, int?>? empBranches = null;
            if (branchId.HasValue)
                empBranches = await db.Employees.AsNoTracking().ToDictionaryAsync(e => e.EmployeeId, e => e.BranchId);
            var records = periods.SelectMany(p => p.Records.Select(r => new { p.PeriodCode, Record = r }))
                .Where(x => !branchId.HasValue || (empBranches != null && empBranches.TryGetValue(x.Record.EmployeeId, out var bId) && bId == branchId.Value))
                .ToList();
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
                ["period"] = x.PeriodCode, ["code"] = x.Record.EmployeeCode, ["name"] = x.Record.EmployeeName,
                ["basic"] = x.Record.BasicSalary.ToString("#,##0.00"), ["gross"] = x.Record.GrossSalary.ToString("#,##0.00"),
                ["ded"] = x.Record.Deductions.ToString("#,##0.00"), ["net"] = x.Record.NetSalary.ToString("#,##0.00"), ["status"] = x.Record.Status
            }).ToList();
            return new("Payroll Report", cards, chart, cols, rows);
        }

        private static async Task<ReportResultDto> BuildEmployeeReport(TenantErpDbContext db, string term, int? branchId = null)
        {
            var q = db.Employees.AsNoTracking().AsQueryable();
            if (branchId.HasValue) q = q.Where(e => e.BranchId == branchId.Value);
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
            var chart = list.GroupBy(e => e.DepartmentName ?? "Unassigned").Select(g => new ReportChartBarDto(g.Key, g.Count())).ToList();
            var cols = new List<ReportColumn>
            {
                new("code", "Emp ID"), new("name", "Full Name"), new("dept", "Department"),
                new("pos", "Position"), new("hired", "Date Hired"), new("sal", "Basic Salary"), new("status", "Status")
            };
            var rows = list.Select(e => new Dictionary<string, string>
            {
                ["code"] = e.EmployeeCode, ["name"] = e.FullName, ["dept"] = e.DepartmentName ?? "—",
                ["pos"] = e.Position, ["hired"] = e.DateHired.ToLocalTime().ToString("yyyy-MM-dd"),
                ["sal"] = e.BasicSalary.ToString("#,##0.00"), ["status"] = e.EmploymentStatus
            }).ToList();
            return new("Employee Directory Report", cards, chart, cols, rows);
        }

        private static async Task<ReportResultDto> BuildStockMovementsReport(
            TenantErpDbContext db, string[] enabledModules, bool isManagerOrAbove, DateTime fromUtc, DateTime toUtc, string term, int? branchId = null)
        {
            var enabledSet = enabledModules.ToHashSet(StringComparer.OrdinalIgnoreCase);
            bool canSeeProcurement = isManagerOrAbove && enabledSet.Contains(ErpModules.Procurement);

            var qMov = db.StockMovements.AsNoTracking()
                .Where(m => m.MovementDate >= fromUtc && m.MovementDate < toUtc);
            if (branchId.HasValue) qMov = qMov.Where(m => m.BranchId == branchId.Value);
            var movements = await qMov
                .OrderByDescending(m => m.MovementDate)
                .ThenByDescending(m => m.StockMovementId)
                .ToListAsync();

            var productIds = movements.Select(m => m.ProductId).Distinct().ToList();
            var products = productIds.Count == 0
                ? new Dictionary<int, Product>()
                : await db.Products.AsNoTracking()
                    .Where(p => productIds.Contains(p.ProductId))
                    .ToDictionaryAsync(p => p.ProductId);

            var saleIds = movements
                .Where(m => m.ReferenceId.HasValue && m.ReferenceType == "Sale")
                .Select(m => m.ReferenceId!.Value)
                .Distinct().ToList();
            var returnIds = movements
                .Where(m => m.ReferenceId.HasValue && m.ReferenceType == "SaleReturn")
                .Select(m => m.ReferenceId!.Value)
                .Distinct().ToList();

            var returnToSale = returnIds.Count == 0
                ? new Dictionary<int, int>()
                : await db.SaleReturns.AsNoTracking()
                    .Where(r => returnIds.Contains(r.SaleReturnId))
                    .ToDictionaryAsync(r => r.SaleReturnId, r => r.SaleId);
            foreach (var sid in returnToSale.Values)
                if (!saleIds.Contains(sid)) saleIds.Add(sid);

            var salesById = saleIds.Count == 0
                ? new Dictionary<int, Sale>()
                : await db.Sales.AsNoTracking()
                    .Where(s => saleIds.Contains(s.SaleId))
                    .ToDictionaryAsync(s => s.SaleId);

            var receiptIds = !canSeeProcurement
                ? new List<int>()
                : movements.Where(m => m.ReferenceId.HasValue && m.ReferenceType == "GoodsReceipt")
                    .Select(m => m.ReferenceId!.Value).Distinct().ToList();
            var receiptsById = receiptIds.Count == 0
                ? new Dictionary<int, GoodsReceipt>()
                : await db.GoodsReceipts.AsNoTracking()
                    .Where(g => receiptIds.Contains(g.GoodsReceiptId))
                    .ToDictionaryAsync(g => g.GoodsReceiptId);
            var poIds = receiptsById.Values.Select(g => g.PurchaseOrderId).Distinct().ToList();
            var posById = poIds.Count == 0
                ? new Dictionary<int, PurchaseOrder>()
                : await db.PurchaseOrders.AsNoTracking()
                    .Where(p => poIds.Contains(p.PurchaseOrderId))
                    .ToDictionaryAsync(p => p.PurchaseOrderId);
            var supIds = receiptsById.Values.Select(g => g.SupplierId).Distinct().ToList();
            var supVat = supIds.Count == 0
                ? new Dictionary<int, bool>()
                : await db.Suppliers.AsNoTracking()
                    .Where(s => supIds.Contains(s.SupplierId))
                    .ToDictionaryAsync(s => s.SupplierId, s => s.IsVatRegistered);

            var enriched = movements.Select(m =>
            {
                products.TryGetValue(m.ProductId, out var prod);
                string sku = prod?.ProductCode ?? $"#{m.ProductId}";
                string name = prod?.ProductName ?? $"Product #{m.ProductId}";
                string refNo = string.IsNullOrWhiteSpace(m.ReferenceNumber) ? "—" : m.ReferenceNumber!;
                string taxStatus = "Inventory Event";
                string actor = string.IsNullOrWhiteSpace(m.PerformedBy) ? "System" : m.PerformedBy!;
                string notes = m.Notes ?? "—";

                if (m.ReferenceType == "Sale" && m.ReferenceId.HasValue && salesById.TryGetValue(m.ReferenceId.Value, out var s))
                {
                    taxStatus = FormatTaxableStatus(s.TaxClassification);
                    if (string.IsNullOrWhiteSpace(m.ReferenceNumber)) refNo = s.SaleNumber;
                }
                else if (m.ReferenceType == "SaleReturn" && m.ReferenceId.HasValue &&
                         returnToSale.TryGetValue(m.ReferenceId.Value, out var origSaleId) &&
                         salesById.TryGetValue(origSaleId, out var origSale))
                {
                    taxStatus = FormatTaxableStatus(origSale.TaxClassification);
                }
                else if (m.ReferenceType == "GoodsReceipt")
                {
                    if (canSeeProcurement && m.ReferenceId.HasValue && receiptsById.TryGetValue(m.ReferenceId.Value, out var gr))
                    {
                        bool isVatSup = !supVat.TryGetValue(gr.SupplierId, out var sv) || sv;
                        taxStatus = FormatTaxableStatus(gr.TaxClassification, isVatSup);
                        if (posById.TryGetValue(gr.PurchaseOrderId, out var po))
                        {
                            refNo = $"{gr.ReceiptNumber} ({po.PoNumber})";
                            if (!string.IsNullOrWhiteSpace(po.ApprovedBy))
                                notes = string.IsNullOrWhiteSpace(m.Notes)
                                    ? $"PO Approved by {po.ApprovedBy}"
                                    : $"{m.Notes} | PO Appr: {po.ApprovedBy}";
                        }
                    }
                    else
                    {
                        taxStatus = "Procurement Receipt";
                    }
                }

                return new
                {
                    Movement = m,
                    Sku = sku,
                    Name = name,
                    RefNo = refNo,
                    TaxStatus = taxStatus,
                    Actor = actor,
                    Notes = notes
                };
            }).ToList();

            if (!string.IsNullOrEmpty(term))
            {
                enriched = enriched.Where(x =>
                    x.Sku.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.Movement.MovementType.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.RefNo.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.TaxStatus.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.Actor.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.Notes.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            decimal totalIn = enriched.Where(x => x.Movement.Quantity > 0).Sum(x => x.Movement.Quantity);
            decimal totalOut = Math.Abs(enriched.Where(x => x.Movement.Quantity < 0).Sum(x => x.Movement.Quantity));
            int uniqueItems = enriched.Select(x => x.Movement.ProductId).Distinct().Count();

            var cards = new List<ReportSummaryCardDto>
            {
                new("Stock Movements", enriched.Count.ToString("#,##0")),
                new("Total Stock In", "+" + totalIn.ToString("#,##0.##")),
                new("Total Stock Out", "-" + totalOut.ToString("#,##0.##")),
                new("Products Moved", uniqueItems.ToString("#,##0"))
            };
            var chart = enriched.GroupBy(x => x.Name)
                .Select(g => new ReportChartBarDto(g.Key, g.Sum(x => Math.Abs(x.Movement.Quantity))))
                .OrderByDescending(x => x.Value).Take(10).ToList();
            var cols = new List<ReportColumn>
            {
                new("date", "Date / Time"), new("sku", "SKU"), new("item", "Product Name"),
                new("type", "Movement Type"), new("qty", "Qty Change"), new("after", "Stock After"),
                new("ref", "Reference #"), new("tax", "Taxable Status"),
                new("by", "Performed By"), new("notes", "Notes / Details")
            };
            var rows = enriched.Take(2000).Select(x => new Dictionary<string, string>
            {
                ["date"] = x.Movement.MovementDate.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                ["sku"] = x.Sku,
                ["item"] = x.Name,
                ["type"] = x.Movement.MovementType,
                ["qty"] = x.Movement.Quantity >= 0 ? $"+{x.Movement.Quantity:0.##}" : x.Movement.Quantity.ToString("0.##"),
                ["after"] = x.Movement.QuantityAfter.ToString("0.##"),
                ["ref"] = x.RefNo,
                ["tax"] = x.TaxStatus,
                ["by"] = x.Actor,
                ["notes"] = x.Notes
            }).ToList();
            return new("Stock Movements Report", cards, chart, cols, rows);
        }

        private record MovementRow(
            DateTime TimestampUtc,
            string Module,
            string Action,
            string Reference,
            string Actor,
            string ItemsAndDetails,
            string TaxableStatus,
            string VatAmount,
            string ImpactAmount,
            bool IsApprovalOrReceipt,
            bool IsTaxable,
            int? BranchId = null);

        private static async Task<ReportResultDto> BuildAllMovementsReport(
            TenantErpDbContext db, string[] enabledModules, bool isManagerOrAbove, bool isAdminOrAbove,
            DateTime fromUtc, DateTime toUtc, string term,
            string? userFilter = null, string? moduleFilter = null, string? actionFilter = null, int? branchFilter = null)
        {
            var enabledSet = enabledModules.ToHashSet(StringComparer.OrdinalIgnoreCase);

            var logs = (await db.AuditLogs.AsNoTracking()
                .Where(a => a.Timestamp >= fromUtc && a.Timestamp < toUtc)
                .OrderByDescending(a => a.Timestamp)
                .ThenByDescending(a => a.AuditLogId)
                .ToListAsync())
                .Where(a => !AuditTrailService.IsExcludedSystemNoise(a))
                .ToList();

            var auditedPoIds = new HashSet<int>();
            var auditedGrIds = new HashSet<int>();
            var auditedPrIds = new HashSet<int>();
            var auditedSaleIds = new HashSet<int>();
            var auditedDelivIds = new HashSet<int>();
            var auditedPayableIds = new HashSet<int>();
            var auditedReceivableIds = new HashSet<int>();
            var auditedPaymentIds = new HashSet<int>();
            var auditedTaxPayIds = new HashSet<int>();
            var auditedFinTxIds = new HashSet<int>();
            var auditedPayrollIds = new HashSet<int>();
            var referencedProductIds = new HashSet<int>();

            foreach (var log in logs)
            {
                if (!int.TryParse(log.EntityId, out int eid)) continue;
                switch (log.EntityType)
                {
                    case "PurchaseOrder": auditedPoIds.Add(eid); break;
                    case "GoodsReceipt": auditedGrIds.Add(eid); break;
                    case "PurchaseRequest": auditedPrIds.Add(eid); break;
                    case "Sale": auditedSaleIds.Add(eid); break;
                    case "DeliveryOrder": auditedDelivIds.Add(eid); break;
                    case "AccountPayable": auditedPayableIds.Add(eid); break;
                    case "AccountReceivable": auditedReceivableIds.Add(eid); break;
                    case "PaymentRecord": auditedPaymentIds.Add(eid); break;
                    case "TaxPayment": auditedTaxPayIds.Add(eid); break;
                    case "FinancialTransaction": auditedFinTxIds.Add(eid); break;
                    case "PayrollPeriod": auditedPayrollIds.Add(eid); break;
                    case "Inventory" or "Product": referencedProductIds.Add(eid); break;
                }
            }

            bool allowProcurement = IsMovementAllowed(ErpModules.Procurement, "Manager", enabledSet, isManagerOrAbove, isAdminOrAbove);
            bool allowSales = (enabledSet.Contains(ErpModules.Sales) || enabledSet.Contains(ErpModules.Pos));
            bool allowDeliveries = IsMovementAllowed(ErpModules.Deliveries, "Staff", enabledSet, isManagerOrAbove, isAdminOrAbove);
            bool allowFinance = IsMovementAllowed(ErpModules.Finance, "Manager", enabledSet, isManagerOrAbove, isAdminOrAbove);
            bool allowPayroll = IsMovementAllowed(ErpModules.Payroll, "Manager", enabledSet, isManagerOrAbove, isAdminOrAbove);
            bool allowInventory = IsMovementAllowed(ErpModules.Inventory, "Staff", enabledSet, isManagerOrAbove, isAdminOrAbove);

            // Preload permitted business entities in period or referenced by AuditLogs
            var pos = (allowProcurement || allowDeliveries)
                ? await db.PurchaseOrders.AsNoTracking().Include(p => p.Items)
                    .Where(p => (p.OrderDate >= fromUtc && p.OrderDate < toUtc) || auditedPoIds.Contains(p.PurchaseOrderId))
                    .ToListAsync()
                : new List<PurchaseOrder>();
            var poMap = pos.ToDictionary(p => p.PurchaseOrderId);

            var poIdsLoaded = poMap.Keys.ToList();
            var receipts = allowProcurement && (poIdsLoaded.Count > 0 || auditedGrIds.Count > 0)
                ? await db.GoodsReceipts.AsNoTracking().Include(g => g.Items)
                    .Where(g => poIdsLoaded.Contains(g.PurchaseOrderId) || auditedGrIds.Contains(g.GoodsReceiptId))
                    .OrderByDescending(g => g.ReceivedDate)
                    .ToListAsync()
                : new List<GoodsReceipt>();
            var receiptsByPo = receipts.GroupBy(g => g.PurchaseOrderId).ToDictionary(g => g.Key, g => g.ToList());
            var receiptMap = receipts.ToDictionary(g => g.GoodsReceiptId);

            var supIds = pos.Select(p => p.SupplierId).Distinct().ToList();
            var supVat = supIds.Count == 0
                ? new Dictionary<int, bool>()
                : await db.Suppliers.AsNoTracking()
                    .Where(s => supIds.Contains(s.SupplierId))
                    .ToDictionaryAsync(s => s.SupplierId, s => s.IsVatRegistered);

            var prs = allowProcurement && auditedPrIds.Count > 0
                ? await db.PurchaseRequests.AsNoTracking().Include(r => r.Items)
                    .Where(r => auditedPrIds.Contains(r.PurchaseRequestId))
                    .ToDictionaryAsync(r => r.PurchaseRequestId)
                : new Dictionary<int, PurchaseRequest>();

            var sales = (allowSales || allowDeliveries)
                ? await db.Sales.AsNoTracking().Include(s => s.Items)
                    .Where(s => (s.SaleDate >= fromUtc && s.SaleDate < toUtc) || auditedSaleIds.Contains(s.SaleId))
                    .ToListAsync()
                : new List<Sale>();
            var saleMap = sales.ToDictionary(s => s.SaleId);

            var deliveries = allowDeliveries
                ? await db.DeliveryOrders.AsNoTracking()
                    .Where(d => (d.CreatedAt >= fromUtc && d.CreatedAt < toUtc) || auditedDelivIds.Contains(d.DeliveryOrderId))
                    .ToListAsync()
                : new List<DeliveryOrder>();
            var deliveryMap = deliveries.ToDictionary(d => d.DeliveryOrderId);

            var payables = allowFinance && auditedPayableIds.Count > 0
                ? await db.AccountsPayable.AsNoTracking().Where(x => auditedPayableIds.Contains(x.AccountPayableId)).ToDictionaryAsync(x => x.AccountPayableId)
                : new Dictionary<int, AccountPayable>();
            var receivables = allowFinance && auditedReceivableIds.Count > 0
                ? await db.AccountsReceivable.AsNoTracking().Where(x => auditedReceivableIds.Contains(x.AccountReceivableId)).ToDictionaryAsync(x => x.AccountReceivableId)
                : new Dictionary<int, AccountReceivable>();
            var payments = allowFinance && auditedPaymentIds.Count > 0
                ? await db.PaymentRecords.AsNoTracking().Where(x => auditedPaymentIds.Contains(x.PaymentRecordId)).ToDictionaryAsync(x => x.PaymentRecordId)
                : new Dictionary<int, PaymentRecord>();
            var taxPayments = allowFinance
                ? await db.TaxPayments.AsNoTracking()
                    .Where(x => (x.PaymentDate >= fromUtc && x.PaymentDate < toUtc) || auditedTaxPayIds.Contains(x.TaxPaymentId))
                    .ToListAsync()
                : new List<TaxPayment>();
            var taxPayMap = taxPayments.ToDictionary(x => x.TaxPaymentId);
            var finTxList = allowFinance && auditedFinTxIds.Count > 0
                ? await db.FinancialTransactions.AsNoTracking()
                    .Where(x => auditedFinTxIds.Contains((int)x.FinancialTransactionId) || auditedFinTxIds.Contains(x.SourceId))
                    .ToListAsync()
                : new List<FinancialTransaction>();
            var finTxs = finTxList.GroupBy(x => x.SourceId != 0 && auditedFinTxIds.Contains(x.SourceId) ? x.SourceId : (int)x.FinancialTransactionId)
                .ToDictionary(g => g.Key, g => g.First());

            var payrollPeriods = allowPayroll
                ? await db.PayrollPeriods.AsNoTracking()
                    .Where(p => (p.CreatedAt >= fromUtc && p.CreatedAt < toUtc) || auditedPayrollIds.Contains(p.PayrollPeriodId))
                    .ToListAsync()
                : new List<PayrollPeriod>();
            var payrollMap = payrollPeriods.ToDictionary(p => p.PayrollPeriodId);

            var initialStocks = allowInventory
                ? await db.StockMovements.AsNoTracking()
                    .Where(m => m.MovementDate >= fromUtc && m.MovementDate < toUtc && m.MovementType == StockMovementTypes.InitialStock)
                    .ToListAsync()
                : new List<StockMovement>();
            foreach (var sm in initialStocks) referencedProductIds.Add(sm.ProductId);

            var productMap = allowInventory && referencedProductIds.Count > 0
                ? await db.Products.AsNoTracking().Where(p => referencedProductIds.Contains(p.ProductId)).ToDictionaryAsync(p => p.ProductId)
                : new Dictionary<int, Product>();

            var items = new List<MovementRow>();

            foreach (var log in logs)
            {
                var (modLabel, reqMod, minRole) = ClassifyAuditModule(log.EntityType, log.Module);
                bool permitted = log.EntityType == "Sale"
                    ? allowSales
                    : IsMovementAllowed(reqMod, minRole, enabledSet, isManagerOrAbove, isAdminOrAbove);
                if (!permitted) continue;

                string actor = string.IsNullOrWhiteSpace(log.UserName) ? "System" : log.UserName!;
                string reference = !string.IsNullOrWhiteSpace(log.TransactionReference)
                    ? log.TransactionReference!
                    : (!string.IsNullOrWhiteSpace(log.EntityId) ? log.EntityId! : "—");
                string details = string.IsNullOrWhiteSpace(log.Details) ? log.Action : log.Details!;
                if (!string.IsNullOrWhiteSpace(log.Reason) && !details.Contains(log.Reason, StringComparison.OrdinalIgnoreCase))
                    details = $"{details} | Reason: {log.Reason}";
                string taxStatus = "Non-Tax Event";
                string vatAmt = "₱0.00";
                string impact = "—";
                bool isTaxable = false;
                bool isApproval = log.Action.Contains("Approved", StringComparison.OrdinalIgnoreCase) ||
                                  log.Action.Contains("Received", StringComparison.OrdinalIgnoreCase) ||
                                  log.Action.Contains("Finalized", StringComparison.OrdinalIgnoreCase);

                int.TryParse(log.EntityId, out int eid);

                switch (log.EntityType)
                {
                    case "PurchaseOrder" when poMap.TryGetValue(eid, out var po):
                        bool isVatSup = !supVat.TryGetValue(po.SupplierId, out var sv) || sv;
                        taxStatus = FormatTaxableStatus(po.TaxClassification, isVatSup);
                        isTaxable = taxStatus.StartsWith("Taxable", StringComparison.OrdinalIgnoreCase);
                        reference = po.PoNumber;

                        if (log.Action.Contains("Received", StringComparison.OrdinalIgnoreCase) &&
                            receiptsByPo.TryGetValue(po.PurchaseOrderId, out var grList) && grList.Count > 0)
                        {
                            var gr = grList.OrderBy(g => Math.Abs((g.ReceivedDate - log.Timestamp).TotalSeconds)).First();
                            actor = string.IsNullOrWhiteSpace(gr.ReceivedBy) ? actor : gr.ReceivedBy;
                            reference = $"{gr.ReceiptNumber} ({po.PoNumber})";
                            details = $"Supplier: {gr.SupplierName}" +
                                      (string.IsNullOrWhiteSpace(po.ApprovedBy) ? "" : $" | PO Appr: {po.ApprovedBy}") +
                                      $" | Received: {FormatGrItems(gr)}";
                            vatAmt = $"₱{gr.InputVatAmount:#,##0.00}";
                            impact = $"₱{gr.TotalCost:#,##0.00}";
                        }
                        else if (log.Action.Contains("Approved", StringComparison.OrdinalIgnoreCase))
                        {
                            actor = string.IsNullOrWhiteSpace(log.UserName) ? (po.ApprovedBy ?? actor) : log.UserName!;
                            details = $"Supplier: {po.SupplierName} | Created by {po.CreatedBy}" +
                                      (string.IsNullOrWhiteSpace(po.LinkedDeliveryNumber) ? "" : $" | Delivery: {po.LinkedDeliveryNumber}") +
                                      $" | Items: {FormatPoItems(po)}";
                            vatAmt = $"₱{po.InputVatAmount:#,##0.00}";
                            impact = $"₱{po.TotalAmount:#,##0.00}";
                        }
                        else
                        {
                            if (!string.IsNullOrWhiteSpace(po.ApprovedBy) && log.Action.Contains("Created", StringComparison.OrdinalIgnoreCase))
                                actor = $"{actor} (Appr: {po.ApprovedBy})";
                            details = $"Supplier: {po.SupplierName} | Items: {FormatPoItems(po)}";
                            if (log.Action.Contains("Cancelled", StringComparison.OrdinalIgnoreCase))
                            {
                                vatAmt = "₱0.00";
                                impact = $"Cancelled (₱{po.TotalAmount:#,##0.00})";
                            }
                            else
                            {
                                vatAmt = $"₱{po.InputVatAmount:#,##0.00}";
                                impact = $"₱{po.TotalAmount:#,##0.00}";
                            }
                        }
                        break;

                    case "GoodsReceipt" when receiptMap.TryGetValue(eid, out var grEntry):
                        bool grSupVat = !supVat.TryGetValue(grEntry.SupplierId, out var gsv) || gsv;
                        taxStatus = FormatTaxableStatus(grEntry.TaxClassification, grSupVat);
                        isTaxable = taxStatus.StartsWith("Taxable", StringComparison.OrdinalIgnoreCase);
                        actor = string.IsNullOrWhiteSpace(grEntry.ReceivedBy) ? actor : grEntry.ReceivedBy;
                        reference = $"{grEntry.ReceiptNumber} ({grEntry.PoNumber})";
                        poMap.TryGetValue(grEntry.PurchaseOrderId, out var parentPo);
                        details = $"Supplier: {grEntry.SupplierName}" +
                                  (string.IsNullOrWhiteSpace(parentPo?.ApprovedBy) ? "" : $" | PO Appr: {parentPo.ApprovedBy}") +
                                  $" | Received: {FormatGrItems(grEntry)}";
                        vatAmt = $"₱{grEntry.InputVatAmount:#,##0.00}";
                        impact = $"₱{grEntry.TotalCost:#,##0.00}";
                        break;

                    case "PurchaseRequest" when prs.TryGetValue(eid, out var pr):
                        reference = pr.RequestNumber;
                        details = $"Req by {pr.RequestedBy} ({pr.Status}) | Items: {FormatPrItems(pr)}";
                        taxStatus = "Pre-Order Request";
                        break;

                    case "Sale" when saleMap.TryGetValue(eid, out var s):
                        reference = s.SaleNumber;
                        if (string.IsNullOrWhiteSpace(log.UserName) && !string.IsNullOrWhiteSpace(s.CashierName))
                            actor = s.CashierName;
                        taxStatus = FormatTaxableStatus(s.TaxClassification);
                        isTaxable = taxStatus.StartsWith("Taxable", StringComparison.OrdinalIgnoreCase) && s.Status != SaleStatus.Voided;
                        vatAmt = s.Status == SaleStatus.Voided ? "₱0.00" : $"₱{s.TaxAmount:#,##0.00}";
                        impact = s.Status == SaleStatus.Voided ? $"Voided (₱{s.Total:#,##0.00})" : $"₱{s.Total:#,##0.00}";
                        details = $"Customer: {s.CustomerName ?? "Walk-in"} ({s.PaymentMethod}) | Items: {FormatSaleItems(s)}";
                        break;

                    case "DeliveryOrder" when deliveryMap.TryGetValue(eid, out var d):
                        reference = !string.IsNullOrWhiteSpace(d.PoNumber)
                            ? $"{d.DeliveryNumber} ({d.PoNumber})"
                            : (!string.IsNullOrWhiteSpace(d.SaleNumber) ? $"{d.DeliveryNumber} ({d.SaleNumber})" : d.DeliveryNumber);
                        if (!string.IsNullOrWhiteSpace(d.AssignedPersonnel) && !actor.Contains(d.AssignedPersonnel, StringComparison.OrdinalIgnoreCase))
                            actor = $"{actor} | Driver: {d.AssignedPersonnel}";
                        if (d.PurchaseOrderId.HasValue && poMap.TryGetValue(d.PurchaseOrderId.Value, out var linkedPo))
                        {
                            if (allowProcurement)
                            {
                                bool dSupVat = !supVat.TryGetValue(linkedPo.SupplierId, out var dsv) || dsv;
                                taxStatus = FormatTaxableStatus(linkedPo.TaxClassification, dSupVat);
                                isTaxable = taxStatus.StartsWith("Taxable", StringComparison.OrdinalIgnoreCase);
                                vatAmt = $"₱{linkedPo.InputVatAmount:#,##0.00}";
                                impact = $"₱{linkedPo.TotalAmount:#,##0.00}";
                                details = $"Inbound from {linkedPo.SupplierName} | Items: {FormatPoItems(linkedPo)}";
                            }
                            else
                            {
                                taxStatus = "Inbound Logistics";
                                string qtyOnly = linkedPo.Items.Count == 0
                                    ? "—"
                                    : string.Join("; ", linkedPo.Items.Select(i => $"{i.OrderedQuantity:0.##}x {i.ProductName}"));
                                details = $"Inbound from {linkedPo.SupplierName} | Items: {qtyOnly}";
                            }
                        }
                        else if (d.SaleId.HasValue && saleMap.TryGetValue(d.SaleId.Value, out var linkedSale))
                        {
                            taxStatus = FormatTaxableStatus(linkedSale.TaxClassification);
                            isTaxable = taxStatus.StartsWith("Taxable", StringComparison.OrdinalIgnoreCase);
                            vatAmt = $"₱{linkedSale.TaxAmount:#,##0.00}";
                            impact = $"₱{linkedSale.Total:#,##0.00}";
                            details = $"Outbound to {d.CustomerName} | Items: {FormatSaleItems(linkedSale)}";
                        }
                        else
                        {
                            taxStatus = "Logistics Event";
                            details = $"{d.DeliveryType} • {d.CustomerName}" + (string.IsNullOrWhiteSpace(d.OrderDetails) ? "" : $" | {d.OrderDetails}");
                        }
                        break;

                    case "Inventory" or "Product":
                        taxStatus = "Inventory / Catalog";
                        if (productMap.TryGetValue(eid, out var prod))
                        {
                            reference = prod.ProductCode;
                            details = log.Details != null && log.Details.Contains(prod.ProductName, StringComparison.OrdinalIgnoreCase)
                                ? log.Details
                                : $"{prod.ProductName} | {details}";
                        }
                        break;

                    case "AccountPayable" when payables.TryGetValue(eid, out var ap):
                        reference = ap.ReferenceNumber;
                        taxStatus = "Payable Obligation";
                        impact = $"₱{ap.TotalAmount:#,##0.00}";
                        break;

                    case "AccountReceivable" when receivables.TryGetValue(eid, out var ar):
                        reference = ar.ReferenceNumber;
                        taxStatus = "Receivable / Credit";
                        impact = $"₱{ar.TotalAmount:#,##0.00}";
                        break;

                    case "PaymentRecord" when payments.TryGetValue(eid, out var prRec):
                        reference = prRec.PaymentNumber;
                        taxStatus = prRec.TargetType == "AR" ? "Collection Settlement" : "Payable Settlement";
                        impact = $"₱{prRec.Amount:#,##0.00}";
                        break;

                    case "TaxPayment" when taxPayMap.TryGetValue(eid, out var tp):
                        reference = tp.PaymentNumber;
                        taxStatus = $"Tax Filing ({tp.TaxType})";
                        impact = $"₱{tp.AmountPaid:#,##0.00}";
                        break;

                    case "TaxAdjustment":
                        taxStatus = "Tax Adjustment";
                        break;

                    case "TaxConfiguration":
                        taxStatus = "Tax Policy Update";
                        break;

                    case "FinancialTransaction" when finTxs.TryGetValue(eid, out var ft):
                        reference = string.IsNullOrWhiteSpace(ft.Reference) ? $"FIN-{ft.FinancialTransactionId}" : ft.Reference!;
                        taxStatus = ft.TransactionType == FinancialTransactionTypes.Income ? "Ledger Income" : "Ledger Expense";
                        impact = $"₱{ft.Amount:#,##0.00}";
                        break;

                    case "PayrollPeriod" when payrollMap.TryGetValue(eid, out var pp):
                        reference = pp.PeriodCode;
                        taxStatus = "Payroll (Non-VAT)";
                        impact = $"Net ₱{pp.TotalNet:#,##0.00}";
                        break;
                }

                items.Add(new MovementRow(log.Timestamp, modLabel, log.Action, reference, actor, details, taxStatus, vatAmt, impact, isApproval, isTaxable, log.BranchId));
            }

            // Include historical/seeded records from core tables in the date window that don't have AuditLog rows yet
            foreach (var po in pos.Where(p => p.OrderDate >= fromUtc && p.OrderDate < toUtc && !auditedPoIds.Contains(p.PurchaseOrderId)))
            {
                if (!allowProcurement) break;
                bool isVatSup = !supVat.TryGetValue(po.SupplierId, out var sv) || sv;
                string taxStatus = FormatTaxableStatus(po.TaxClassification, isVatSup);
                bool hasAppr = !string.IsNullOrWhiteSpace(po.ApprovedBy);
                string action = po.Status == PurchaseOrderStatus.Cancelled ? "Purchase Order Cancelled"
                    : (hasAppr ? $"Purchase Order ({po.Status})" : "Purchase Order Created");
                string actor = hasAppr ? $"Appr: {po.ApprovedBy} (Req: {po.CreatedBy})" : (string.IsNullOrWhiteSpace(po.CreatedBy) ? "System" : po.CreatedBy);
                items.Add(new MovementRow(
                    po.ApprovedAt ?? po.OrderDate,
                    "Procurement",
                    action,
                    po.PoNumber,
                    actor,
                    $"Supplier: {po.SupplierName} | Items: {FormatPoItems(po)}",
                    taxStatus,
                    $"₱{po.InputVatAmount:#,##0.00}",
                    $"₱{po.TotalAmount:#,##0.00}",
                    hasAppr,
                    taxStatus.StartsWith("Taxable", StringComparison.OrdinalIgnoreCase)));
            }

            foreach (var s in sales.Where(s => s.SaleDate >= fromUtc && s.SaleDate < toUtc && !auditedSaleIds.Contains(s.SaleId)))
            {
                if (!allowSales) break;
                string taxStatus = FormatTaxableStatus(s.TaxClassification);
                items.Add(new MovementRow(
                    s.SaleDate,
                    "POS / Sales",
                    $"Sale {s.Status}",
                    s.SaleNumber,
                    string.IsNullOrWhiteSpace(s.CashierName) ? "Cashier" : s.CashierName,
                    $"Customer: {s.CustomerName ?? "Walk-in"} ({s.PaymentMethod}) | Items: {FormatSaleItems(s)}",
                    taxStatus,
                    $"₱{s.TaxAmount:#,##0.00}",
                    $"₱{s.Total:#,##0.00}",
                    false,
                    taxStatus.StartsWith("Taxable", StringComparison.OrdinalIgnoreCase) && s.Status != SaleStatus.Voided));
            }

            foreach (var sm in initialStocks)
            {
                productMap.TryGetValue(sm.ProductId, out var prod);
                items.Add(new MovementRow(
                    sm.MovementDate,
                    "Inventory",
                    "Initial Stock Set",
                    prod?.ProductCode ?? $"#{sm.ProductId}",
                    string.IsNullOrWhiteSpace(sm.PerformedBy) ? "System" : sm.PerformedBy!,
                    $"{prod?.ProductName ?? $"Product #{sm.ProductId}"} | Qty set to {sm.QuantityAfter:0.##}",
                    "Inventory / Catalog",
                    "₱0.00",
                    $"+{sm.Quantity:0.##} units",
                    false,
                    false));
            }

            foreach (var d in deliveries.Where(d => d.CreatedAt >= fromUtc && d.CreatedAt < toUtc && !auditedDelivIds.Contains(d.DeliveryOrderId)))
            {
                if (!allowDeliveries) break;
                items.Add(new MovementRow(
                    d.DeliveredDate ?? d.CreatedAt,
                    "Deliveries",
                    $"Delivery {d.Status}",
                    d.DeliveryNumber,
                    string.IsNullOrWhiteSpace(d.AssignedPersonnel) ? "Logistics" : $"Courier: {d.AssignedPersonnel}",
                    $"{d.DeliveryType} • {d.CustomerName}" + (string.IsNullOrWhiteSpace(d.OrderDetails) ? "" : $" | {d.OrderDetails}"),
                    "Logistics Event",
                    "₱0.00",
                    d.ExpectedTotalAmount.HasValue ? $"₱{d.ExpectedTotalAmount.Value:#,##0.00}" : "—",
                    d.Status == DeliveryStatus.Delivered,
                    false));
            }

            foreach (var tp in taxPayments.Where(tp => tp.PaymentDate >= fromUtc && tp.PaymentDate < toUtc && !auditedTaxPayIds.Contains(tp.TaxPaymentId)))
            {
                if (!allowFinance) break;
                items.Add(new MovementRow(
                    tp.PaymentDate,
                    "Finance & Tax",
                    "Tax Payment Recorded",
                    tp.PaymentNumber,
                    string.IsNullOrWhiteSpace(tp.RecordedBy) ? "Finance" : tp.RecordedBy,
                    $"{tp.TaxType} • Period {tp.TaxPeriod} • {tp.PaymentMethod}",
                    $"Tax Filing ({tp.TaxType})",
                    "₱0.00",
                    $"₱{tp.AmountPaid:#,##0.00}",
                    true,
                    false));
            }

            foreach (var pp in payrollPeriods.Where(pp => pp.CreatedAt >= fromUtc && pp.CreatedAt < toUtc && !auditedPayrollIds.Contains(pp.PayrollPeriodId)))
            {
                if (!allowPayroll) break;
                items.Add(new MovementRow(
                    pp.FinalizedAt ?? pp.ApprovedAt ?? pp.CreatedAt,
                    "Payroll",
                    $"Payroll {pp.Status}",
                    pp.PeriodCode,
                    string.IsNullOrWhiteSpace(pp.ApprovedBy) ? (pp.FinalizedBy ?? "HR / Admin") : pp.ApprovedBy!,
                    $"Period {pp.StartDate:yyyy-MM-dd} to {pp.EndDate:yyyy-MM-dd} | Gross ₱{pp.TotalGross:#,##0.00}",
                    "Payroll (Non-VAT)",
                    "₱0.00",
                    $"Net ₱{pp.TotalNet:#,##0.00}",
                    !string.IsNullOrWhiteSpace(pp.ApprovedBy) || !string.IsNullOrWhiteSpace(pp.FinalizedBy),
                    false));
            }

            var sorted = items.OrderByDescending(x => x.TimestampUtc).ToList();
            if (!string.IsNullOrWhiteSpace(userFilter))
                sorted = sorted.Where(x => x.Actor.Contains(userFilter.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
            if (!string.IsNullOrWhiteSpace(moduleFilter))
                sorted = sorted.Where(x => x.Module.Contains(moduleFilter.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
            if (!string.IsNullOrWhiteSpace(actionFilter))
                sorted = sorted.Where(x => x.Action.Contains(actionFilter.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
            if (branchFilter.HasValue)
                sorted = sorted.Where(x => x.BranchId == branchFilter.Value).ToList();
            if (!string.IsNullOrEmpty(term))
            {
                sorted = sorted.Where(x =>
                    x.Module.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.Action.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.Reference.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.Actor.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.ItemsAndDetails.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    x.TaxableStatus.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList();
            }

            var cards = new List<ReportSummaryCardDto>
            {
                new("Total Movements", sorted.Count.ToString("#,##0")),
                new("Approvals & Receipts", sorted.Count(x => x.IsApprovalOrReceipt).ToString("#,##0")),
                new("Taxable Events", sorted.Count(x => x.IsTaxable).ToString("#,##0")),
                new("Active Users", sorted.Select(x => x.Actor).Where(a => !string.IsNullOrWhiteSpace(a)).Distinct().Count().ToString("#,##0"))
            };
            var chart = sorted.GroupBy(x => x.Module)
                .Select(g => new ReportChartBarDto(g.Key, g.Count()))
                .OrderByDescending(x => x.Value).Take(10).ToList();
            var cols = new List<ReportColumn>
            {
                new("date", "Date / Time"), new("mod", "Module"), new("act", "Movement / Action"),
                new("ref", "Reference #"), new("by", "Performed / Approved By"),
                new("items", "Items & Details"), new("tax", "Taxable Status"),
                new("vat", "VAT Amount"), new("amt", "Value / Impact")
            };
            var rows = sorted.Take(2000).Select(x => new Dictionary<string, string>
            {
                ["date"] = x.TimestampUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
                ["mod"] = x.Module,
                ["act"] = x.Action,
                ["ref"] = x.Reference,
                ["by"] = x.Actor,
                ["items"] = x.ItemsAndDetails,
                ["tax"] = x.TaxableStatus,
                ["vat"] = x.VatAmount,
                ["amt"] = x.ImpactAmount
            }).ToList();
            return new("Audit Logs — All System Movements", cards, chart, cols, rows);
        }

        private static bool IsMovementAllowed(
            string? requiredModule, string minRole, HashSet<string> enabledModules, bool isManagerOrAbove, bool isAdminOrAbove)
        {
            if (requiredModule != null && !enabledModules.Contains(requiredModule))
                return false;
            return minRole switch
            {
                "Admin" => isAdminOrAbove,
                "Manager" => isManagerOrAbove,
                _ => true
            };
        }

        private static (string ModuleLabel, string? RequiredModule, string MinRole) ClassifyAuditModule(string entityType, string? logModule)
        {
            if (string.Equals(logModule, "Settings", StringComparison.OrdinalIgnoreCase))
                return ("Settings", ErpModules.Settings, "Admin");

            return entityType switch
            {
                "Sale" or "SaleReturn" => ("POS / Sales", ErpModules.Sales, "Staff"),
                "Customer" => ("Customers", ErpModules.Customers, "Staff"),
                "Product" or "ProductCategory" or "Inventory" or "StockMovement" => ("Inventory", ErpModules.Inventory, "Staff"),
                "Supplier" => ("Suppliers", ErpModules.Suppliers, "Staff"),
                "DeliveryOrder" => ("Deliveries", ErpModules.Deliveries, "Staff"),
                "PurchaseOrder" or "PurchaseRequest" or "GoodsReceipt" => ("Procurement", ErpModules.Procurement, "Manager"),
                "FinancialTransaction" or "AccountPayable" or "AccountReceivable" or "PaymentRecord"
                    or "TaxConfiguration" or "TaxAdjustment" or "TaxPayment" or "TaxManagement"
                    or "ExpenseCategory" or "BranchExpenseAllocationRule" => ("Finance & Tax", ErpModules.Finance, "Manager"),
                "PayrollPeriod" or "PayrollRecord" or "PayrollContributionSetting"
                    or "PayrollContributionConfig" or "EmployeeLoan" => ("Payroll", ErpModules.Payroll, "Manager"),
                "Employee" or "EmploymentHistory" or "CompensationSetting" => ("Employees", ErpModules.Employees, "Manager"),
                "Department" => ("Departments", ErpModules.Departments, "Manager"),
                "LeaveRequest" => ("Leave & Attendance", ErpModules.LeaveAttendance, "Manager"),
                "AttendanceRecord" => ("Attendance", ErpModules.MyAttendance, "Manager"),
                "ApprovalRequest" => ("Approvals", null, "Manager"),
                "TenantSubscription" => ("Subscription", ErpModules.Subscription, "Admin"),
                "Branch" or "BranchInventory" => ("Branches", ErpModules.Branches, "Manager"),
                "ApplicationUser" => ("User Management", ErpModules.Users, "Admin"),
                "System" => ("Backup & System", ErpModules.Backup, "Admin"),
                _ => (string.IsNullOrWhiteSpace(logModule) ? "General" : logModule, null, "Manager")
            };
        }

        private static string FormatTaxableStatus(string? taxClassification, bool supplierVatRegistered = true)
        {
            if (!supplierVatRegistered)
                return "Non-Taxable (Non-VAT Supplier)";
            return taxClassification switch
            {
                TaxClassifications.Vatable => "Taxable (VATable 12%)",
                TaxClassifications.VatExempt => "Non-Taxable (VAT-Exempt)",
                TaxClassifications.ZeroRated => "Non-Taxable (Zero-Rated 0%)",
                null or "" => "Taxable (Standard)",
                _ => taxClassification
            };
        }

        private static string FormatSaleItems(Sale s) =>
            s.Items.Count == 0
                ? "—"
                : string.Join("; ", s.Items.Select(i => $"{i.Quantity:0.##}x {i.ProductName} (@ ₱{i.UnitPrice:#,##0.00})"));

        private static string FormatPoItems(PurchaseOrder po) =>
            po.Items.Count == 0
                ? "—"
                : string.Join("; ", po.Items.Select(i => $"{i.OrderedQuantity:0.##}x {i.ProductName} (@ ₱{i.UnitCost:#,##0.00})"));

        private static string FormatGrItems(GoodsReceipt gr) =>
            gr.Items.Count == 0
                ? "—"
                : string.Join("; ", gr.Items.Select(i => $"{i.QuantityReceived:0.##}x {i.ProductName} (@ ₱{i.UnitCost:#,##0.00})"));

        private static string FormatPrItems(PurchaseRequest pr) =>
            pr.Items.Count == 0
                ? "—"
                : string.Join("; ", pr.Items.Select(i => $"{i.Quantity:0.##}x {i.ProductName} (@ ₱{i.EstimatedUnitCost:#,##0.00})"));
    }
}

