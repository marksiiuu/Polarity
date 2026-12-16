using Microsoft.EntityFrameworkCore;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.infrastructure.data;

namespace Polarity.infrastructure.services
{
    /// <summary>Aggregates live tenant data for the dashboard. No sample values.</summary>
    public class DashboardService
    {
        private readonly TenantErpDbContext _db;

        public DashboardService(TenantErpDbContext db)
        {
            _db = db;
        }

        /// <param name="utcOffsetMinutes">Client time-zone offset, used for "today" and month buckets.</param>
        public async Task<DashboardDto> GetAsync(int utcOffsetMinutes, int? branchId = null, bool isAdminOrAbove = false, string[]? enabledModules = null)
        {
            var offset = TimeSpan.FromMinutes(Math.Clamp(utcOffsetMinutes, -14 * 60, 14 * 60));
            var localNow = DateTime.UtcNow + offset;
            var todayStartUtc = localNow.Date - offset;
            var monthStartUtc = new DateTime(localNow.Year, localNow.Month, 1) - offset;
            var chartStartLocal = new DateTime(localNow.Year, localNow.Month, 1).AddMonths(-11);
            var chartStartUtc = chartStartLocal - offset;

            var salesQuery = _db.Sales.AsNoTracking().Where(s => s.Status != SaleStatus.Voided);
            if (branchId.HasValue) salesQuery = salesQuery.Where(s => s.BranchId == branchId.Value);

            var salesData = await salesQuery
                .Select(s => new { s.SaleDate, Net = s.Total - s.RefundedAmount, s.PaymentMethod, s.TaxAmount, s.Total })
                .ToListAsync();

            var productFlags = await _db.Products.AsNoTracking()
                .Select(p => p.IsActive)
                .ToListAsync();

            var dto = new DashboardDto
            {
                TotalSalesToday = salesData.Where(s => s.SaleDate >= todayStartUtc).Sum(s => s.Net),
                TransactionsToday = salesData.Count(s => s.SaleDate >= todayStartUtc),
                TotalRevenue = salesData.Sum(s => s.Net),
                RevenueThisMonth = salesData.Where(s => s.SaleDate >= monthStartUtc).Sum(s => s.Net),
                TotalSalesCount = salesData.Count,
                TotalProducts = productFlags.Count,
                ActiveProducts = productFlags.Count(active => active)
            };

            var stock = branchId.HasValue
                ? await (
                    from bi in _db.BranchInventories.AsNoTracking()
                    join p in _db.Products.AsNoTracking() on bi.ProductId equals p.ProductId
                    join inv in _db.Inventories.AsNoTracking() on p.ProductId equals inv.ProductId into invs
                    from inv in invs.DefaultIfEmpty()
                    where bi.BranchId == branchId.Value
                    select new
                    {
                        p.ProductId,
                        p.ProductCode,
                        p.ProductName,
                        p.IsActive,
                        bi.QuantityOnHand,
                        ReorderLevel = bi.ReorderLevel > 0 ? bi.ReorderLevel : (inv != null ? inv.ReorderLevel : 0m),
                        Cost = bi.AverageCost > 0 ? bi.AverageCost : (p.AverageCost > 0 ? p.AverageCost : p.CostPrice)
                    }).ToListAsync()
                : await (
                    from i in _db.Inventories.AsNoTracking()
                    join p in _db.Products.AsNoTracking() on i.ProductId equals p.ProductId
                    select new
                    {
                        p.ProductId,
                        p.ProductCode,
                        p.ProductName,
                        p.IsActive,
                        i.QuantityOnHand,
                        i.ReorderLevel,
                        Cost = p.AverageCost > 0 ? p.AverageCost : p.CostPrice
                    }).ToListAsync();

            var low = stock.Where(s => s.IsActive && s.QuantityOnHand <= s.ReorderLevel)
                .OrderBy(s => s.QuantityOnHand - s.ReorderLevel)
                .ToList();

            dto.LowStockItems = low.Count;
            dto.InventoryValue = stock.Sum(s => s.QuantityOnHand * s.Cost);
            dto.LowStock = low.Take(10).Select(s => new LowStockDto
            {
                ProductId = s.ProductId,
                ProductCode = s.ProductCode,
                ProductName = s.ProductName,
                QuantityOnHand = s.QuantityOnHand,
                ReorderLevel = s.ReorderLevel
            }).ToList();

            var monthlyRaw = salesData
                .Where(s => s.SaleDate >= chartStartUtc)
                .Select(s => new { Local = s.SaleDate.AddMinutes(offset.TotalMinutes), s.Net })
                .GroupBy(x => new { x.Local.Year, x.Local.Month })
                .Select(g => new { g.Key.Year, g.Key.Month, Total = g.Sum(x => x.Net), Count = g.Count() })
                .ToList();

            for (int i = 0; i < 12; i++)
            {
                var m = chartStartLocal.AddMonths(i);
                var hit = monthlyRaw.FirstOrDefault(x => x.Year == m.Year && x.Month == m.Month);
                dto.MonthlySales.Add(new MonthlySalesPoint
                {
                    Year = m.Year,
                    Month = m.Month,
                    Total = hit?.Total ?? 0,
                    Count = hit?.Count ?? 0
                });
            }

            var recentQ = _db.Sales.AsNoTracking();
            if (branchId.HasValue) recentQ = recentQ.Where(s => s.BranchId == branchId.Value);
            dto.RecentTransactions = await recentQ
                .OrderByDescending(s => s.SaleDate)
                .Take(8)
                .Select(SalesService.ToSummary())
                .ToListAsync();

            var topQ =
                from si in _db.SaleItems.AsNoTracking()
                join s in _db.Sales.AsNoTracking() on si.SaleId equals s.SaleId
                where s.Status != SaleStatus.Voided && (!branchId.HasValue || s.BranchId == branchId.Value)
                group si by si.ProductName into g
                orderby g.Sum(x => x.LineTotal) descending
                select new TopProductPoint
                {
                    ProductName = g.Key,
                    Quantity = g.Sum(x => x.Quantity),
                    Revenue = g.Sum(x => x.LineTotal)
                };
            dto.TopProducts = await topQ.Take(5).ToListAsync();

            dto.PaymentBreakdown = salesData
                .GroupBy(s => s.PaymentMethod)
                .Select(g => new PaymentMethodPoint
                {
                    PaymentMethod = g.Key,
                    Total = g.Sum(x => x.Net),
                    Count = g.Count()
                })
                .OrderByDescending(x => x.Total)
                .ToList();

            var actQ = _db.AuditLogs.AsNoTracking();
            if (branchId.HasValue) actQ = actQ.Where(a => a.BranchId == branchId.Value);
            dto.RecentActivities = await actQ
                .OrderByDescending(a => a.Timestamp)
                .Take(10)
                .Select(a => new ActivityDto
                {
                    Timestamp = a.Timestamp,
                    Action = a.Action,
                    Details = a.Details,
                    UserName = a.UserName
                })
                .ToListAsync();

            dto.TotalEmployees = await _db.Employees.CountAsync(e => e.IsActive && (!branchId.HasValue || e.BranchId == branchId.Value));
            dto.PendingOrders = await _db.PurchaseOrders.CountAsync(po =>
                (!branchId.HasValue || po.BranchId == branchId.Value) &&
                (po.Status == PurchaseOrderStatus.PendingApproval ||
                 po.Status == PurchaseOrderStatus.Approved ||
                 po.Status == PurchaseOrderStatus.PartiallyReceived));
            dto.PendingDeliveries = await _db.DeliveryOrders.CountAsync(d =>
                (!branchId.HasValue || d.BranchId == branchId.Value) &&
                (d.Status == DeliveryStatus.Pending || d.Status == DeliveryStatus.InTransit));
            dto.PendingLeaves = await _db.LeaveRequests.CountAsync(l =>
                l.Status == LeaveStatus.Pending && (!branchId.HasValue || l.BranchId == branchId.Value));
            dto.PresentToday = await _db.AttendanceRecords.CountAsync(a =>
                a.WorkDate == localNow.Date && (a.Status == "Present" || a.Status == "Half-Day"));

            dto.MonthlyExpenses = await _db.FinancialTransactions.AsNoTracking()
                .Where(f => f.TransactionType == FinancialTransactionTypes.Expense && f.TransactionDate >= monthStartUtc && (!branchId.HasValue || f.BranchId == branchId.Value))
                .SumAsync(f => (decimal?)f.Amount) ?? 0;

            var finSummary = await new FinanceService(_db).GetSummaryAsync(monthStartUtc, DateTime.UtcNow.AddDays(1), utcOffsetMinutes, branchId);
            dto.GrossProfitThisMonth = finSummary.GrossProfit;
            dto.NetProfitThisMonth = finSummary.NetProfit;

            dto.LatestPayrollTotal = await _db.PayrollPeriods.AsNoTracking()
                .Where(p => !branchId.HasValue || p.BranchId == branchId.Value)
                .OrderByDescending(p => p.EndDate)
                .Select(p => (decimal?)p.TotalNet)
                .FirstOrDefaultAsync() ?? 0;
            dto.ActiveBranches = await _db.Branches.CountAsync(b => b.IsActive);

            if (enabledModules != null)
            {
                var appSummary = await new ApprovalService().GetSummaryAsync(_db, enabledModules, isAdminOrAbove, branchId: branchId);
                dto.PendingApprovals = appSummary.Pending;
                dto.OverdueApprovals = appSummary.OverdueCount;
                dto.ApprovedApprovals = appSummary.Approved;
            }

            return dto;
        }
    }
}

