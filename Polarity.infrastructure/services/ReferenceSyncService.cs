using Microsoft.EntityFrameworkCore;
using Polarity.domain.entities;
using Polarity.infrastructure.data;

namespace Polarity.infrastructure.services
{
    /// <summary>
    /// Validates optional/required foreign keys at API boundaries and cascades
    /// live parent display names cleanly to dependent operational records while
    /// preserving closed/released accounting and audit snapshots.
    /// </summary>
    public static class ReferenceSyncService
    {
        public static int? NormalizePositiveId(int? id) => id.HasValue && id.Value > 0 ? id.Value : null;

        public static async Task<int?> ResolveEffectiveBranchIdAsync(
            TenantErpDbContext db,
            int? requestedBranchId,
            int? fallbackBranchId = null)
        {
            int? explicitId = NormalizePositiveId(requestedBranchId);
            if (explicitId.HasValue)
            {
                bool exists = await db.Branches.AsNoTracking().AnyAsync(b => b.BranchId == explicitId.Value);
                if (!exists)
                    throw BusinessRuleException.NotFound($"Branch #{explicitId.Value} was not found.");
                return explicitId.Value;
            }

            int? fallbackId = NormalizePositiveId(fallbackBranchId);
            if (fallbackId.HasValue)
            {
                bool exists = await db.Branches.AsNoTracking().AnyAsync(b => b.BranchId == fallbackId.Value);
                if (exists)
                    return fallbackId.Value;
            }

            return null;
        }

        public static async Task<Department?> ResolveOptionalDepartmentAsync(TenantErpDbContext db, int? departmentId)
        {
            int? normalized = NormalizePositiveId(departmentId);
            if (!normalized.HasValue) return null;
            return await db.Departments.AsNoTracking().FirstOrDefaultAsync(d => d.DepartmentId == normalized.Value)
                ?? throw BusinessRuleException.NotFound($"Department #{normalized.Value} was not found.");
        }

        public static async Task<Branch?> ResolveOptionalBranchAsync(TenantErpDbContext db, int? branchId)
        {
            int? normalized = NormalizePositiveId(branchId);
            if (!normalized.HasValue) return null;
            return await db.Branches.AsNoTracking().FirstOrDefaultAsync(b => b.BranchId == normalized.Value)
                ?? throw BusinessRuleException.NotFound($"Branch #{normalized.Value} was not found.");
        }

        public static async Task<ProductCategory?> ResolveOptionalCategoryAsync(TenantErpDbContext db, int? categoryId)
        {
            int? normalized = NormalizePositiveId(categoryId);
            if (!normalized.HasValue) return null;
            return await db.ProductCategories.AsNoTracking().FirstOrDefaultAsync(c => c.CategoryId == normalized.Value)
                ?? throw BusinessRuleException.NotFound($"Product category #{normalized.Value} was not found.");
        }

        public static async Task SyncDepartmentNameAsync(TenantErpDbContext db, int departmentId, string departmentName)
        {
            await db.Employees
                .Where(e => e.DepartmentId == departmentId && e.DepartmentName != departmentName)
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.DepartmentName, departmentName));

            var empIds = await db.Employees.AsNoTracking()
                .Where(e => e.DepartmentId == departmentId)
                .Select(e => e.EmployeeId)
                .ToListAsync();
            if (empIds.Count == 0) return;

            await db.LeaveRequests
                .Where(l => empIds.Contains(l.EmployeeId) && l.DepartmentName != departmentName)
                .ExecuteUpdateAsync(s => s.SetProperty(l => l.DepartmentName, departmentName));

            var openPeriodIds = await db.PayrollPeriods.AsNoTracking()
                .Where(p => p.Status != PayrollStatus.Released)
                .Select(p => p.PayrollPeriodId)
                .ToListAsync();
            if (openPeriodIds.Count > 0)
            {
                await db.PayrollRecords
                    .Where(r => empIds.Contains(r.EmployeeId) && r.Status != PayrollStatus.Released && openPeriodIds.Contains(r.PayrollPeriodId) && r.DepartmentName != departmentName)
                    .ExecuteUpdateAsync(s => s.SetProperty(r => r.DepartmentName, departmentName));
            }
        }

        public static async Task SyncBranchNameAsync(TenantErpDbContext db, Branch branch)
        {
            await db.Employees
                .Where(e => e.BranchId == branch.BranchId && e.BranchName != branch.BranchName)
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.BranchName, branch.BranchName));

            await db.BranchExpenseAllocationRules
                .Where(r => r.BranchId == branch.BranchId && r.BranchName != branch.BranchName)
                .ExecuteUpdateAsync(s => s.SetProperty(r => r.BranchName, branch.BranchName));

            await db.PayrollPeriods
                .Where(p => p.BranchId == branch.BranchId && p.Status != PayrollStatus.Released && p.BranchName != branch.BranchName)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.BranchName, branch.BranchName));

            string sourceLabel = $"{branch.BranchCode} — {branch.BranchName}" + (branch.IsHeadOffice ? " (Main Branch)" : "");
            string targetLabel = $"{branch.BranchCode} — {branch.BranchName}";

            await db.DeliveryOrders
                .Where(d => d.DeliveryType == DeliveryTypes.BranchTransfer &&
                            d.Status != DeliveryStatus.Delivered &&
                            d.Status != DeliveryStatus.Cancelled &&
                            d.SourceBranchId == branch.BranchId)
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.SupplierName, sourceLabel));

            await db.DeliveryOrders
                .Where(d => d.DeliveryType == DeliveryTypes.BranchTransfer &&
                            d.Status != DeliveryStatus.Delivered &&
                            d.Status != DeliveryStatus.Cancelled &&
                            d.TargetBranchId == branch.BranchId)
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.CustomerName, targetLabel));
        }

        public static async Task SyncEmployeeSnapshotAsync(TenantErpDbContext db, Employee emp)
        {
            await db.LeaveRequests
                .Where(l => l.EmployeeId == emp.EmployeeId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(l => l.EmployeeCode, emp.EmployeeCode)
                    .SetProperty(l => l.EmployeeName, emp.FullName)
                    .SetProperty(l => l.DepartmentName, emp.DepartmentName));

            await db.AttendanceRecords
                .Where(a => a.EmployeeId == emp.EmployeeId && a.EmployeeName != emp.FullName)
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.EmployeeName, emp.FullName));

            await db.EmployeeLoans
                .Where(l => l.EmployeeId == emp.EmployeeId && l.EmployeeName != emp.FullName)
                .ExecuteUpdateAsync(s => s.SetProperty(l => l.EmployeeName, emp.FullName));

            var openPeriodIds = await db.PayrollPeriods.AsNoTracking()
                .Where(p => p.Status != PayrollStatus.Released)
                .Select(p => p.PayrollPeriodId)
                .ToListAsync();
            if (openPeriodIds.Count > 0)
            {
                await db.PayrollRecords
                    .Where(r => r.EmployeeId == emp.EmployeeId && r.Status != PayrollStatus.Released && openPeriodIds.Contains(r.PayrollPeriodId))
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(r => r.EmployeeCode, emp.EmployeeCode)
                        .SetProperty(r => r.EmployeeName, emp.FullName)
                        .SetProperty(r => r.DepartmentName, emp.DepartmentName)
                        .SetProperty(r => r.Position, emp.Position));
            }
        }

        public static async Task SyncSupplierNameAsync(TenantErpDbContext db, int supplierId, string supplierName)
        {
            await db.PurchaseOrders
                .Where(p => p.SupplierId == supplierId &&
                            p.Status != PurchaseOrderStatus.Received &&
                            p.Status != PurchaseOrderStatus.Cancelled &&
                            p.Status != PurchaseOrderStatus.Rejected &&
                            p.SupplierName != supplierName)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.SupplierName, supplierName));

            await db.AccountsPayable
                .Where(ap => ap.SupplierId == supplierId && ap.Status != BalanceStatus.Paid && ap.SupplierName != supplierName)
                .ExecuteUpdateAsync(s => s.SetProperty(ap => ap.SupplierName, supplierName));

            await db.DeliveryOrders
                .Where(d => d.SupplierId == supplierId &&
                            d.DeliveryType == DeliveryTypes.InboundProcurement &&
                            d.Status != DeliveryStatus.Delivered &&
                            d.Status != DeliveryStatus.Cancelled)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(d => d.SupplierName, supplierName)
                    .SetProperty(d => d.CustomerName, supplierName));
        }

        public static async Task SyncCustomerNameAsync(TenantErpDbContext db, int customerId, string customerName)
        {
            await db.AccountsReceivable
                .Where(ar => ar.CustomerId == customerId && ar.Status != BalanceStatus.Paid && ar.CustomerName != customerName)
                .ExecuteUpdateAsync(s => s.SetProperty(ar => ar.CustomerName, customerName));

            await db.DeliveryOrders
                .Where(d => d.CustomerId == customerId &&
                            d.DeliveryType == DeliveryTypes.OutboundCustomer &&
                            d.Status != DeliveryStatus.Delivered &&
                            d.Status != DeliveryStatus.Cancelled &&
                            d.CustomerName != customerName)
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.CustomerName, customerName));
        }

        public static async Task SyncProductNameAsync(TenantErpDbContext db, Product product)
        {
            var openPrIds = await db.PurchaseRequests.AsNoTracking()
                .Where(pr => pr.Status == PurchaseRequestStatus.Pending || pr.Status == PurchaseRequestStatus.Returned)
                .Select(pr => pr.PurchaseRequestId)
                .ToListAsync();
            if (openPrIds.Count > 0)
            {
                await db.PurchaseRequestItems
                    .Where(i => i.ProductId == product.ProductId && openPrIds.Contains(i.PurchaseRequestId) && i.ProductName != product.ProductName)
                    .ExecuteUpdateAsync(s => s.SetProperty(i => i.ProductName, product.ProductName));
            }

            var openPoIds = await db.PurchaseOrders.AsNoTracking()
                .Where(po => po.Status == PurchaseOrderStatus.PendingApproval || po.Status == PurchaseOrderStatus.Approved || po.Status == PurchaseOrderStatus.Returned)
                .Select(po => po.PurchaseOrderId)
                .ToListAsync();
            if (openPoIds.Count > 0)
            {
                await db.PurchaseOrderItems
                    .Where(i => i.ProductId == product.ProductId && openPoIds.Contains(i.PurchaseOrderId) && i.ProductName != product.ProductName)
                    .ExecuteUpdateAsync(s => s.SetProperty(i => i.ProductName, product.ProductName));
            }

            string transferLabel = $"{product.ProductCode} — {product.ProductName}";
            await db.DeliveryOrders
                .Where(d => d.TransferProductId == product.ProductId &&
                            d.DeliveryType == DeliveryTypes.BranchTransfer &&
                            d.Status != DeliveryStatus.Delivered &&
                            d.Status != DeliveryStatus.Cancelled &&
                            d.TransferProductName != transferLabel)
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.TransferProductName, transferLabel));
        }

        public static async Task SyncExpenseCategoryNameAsync(TenantErpDbContext db, int categoryId, string categoryName)
        {
            await db.FinancialTransactions
                .Where(t => t.CategoryId == categoryId && t.Category != categoryName)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.Category, categoryName));
        }
    }
}

