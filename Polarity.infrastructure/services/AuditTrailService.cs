using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.infrastructure.data;

namespace Polarity.infrastructure.services
{
    /// <summary>
    /// Centralized immutable audit logging and transaction history inspection service.
    /// Kept cleanly separated from StockLedger inventory stock movements.
    /// </summary>
    public class AuditTrailService
    {
        private static readonly JsonSerializerOptions _jsonOpts = new()
        {
            WriteIndented = false
        };

        public static string ResolveModule(string entityType) => entityType switch
        {
            "Sale" or "SaleReturn" => "Sales & POS",
            "Customer" => "Customers",
            "Product" or "ProductCategory" or "Inventory" or "StockMovement" => "Inventory",
            "Supplier" => "Suppliers",
            "PurchaseOrder" or "PurchaseRequest" or "GoodsReceipt" => "Procurement",
            "DeliveryOrder" => "Deliveries",
            "FinancialTransaction" or "AccountPayable" or "AccountReceivable" or "PaymentRecord"
                or "TaxConfiguration" or "TaxAdjustment" or "TaxPayment" or "TaxManagement"
                or "ExpenseCategory" or "BranchExpenseAllocationRule" => "Finance & Tax",
            "PayrollPeriod" or "PayrollRecord" or "EmployeeLoan"
                or "PayrollContributionConfig" or "PayrollContributionSetting" => "Payroll",
            "Employee" or "Department" or "LeaveRequest" or "AttendanceRecord" or "CompensationSetting"
                or "EmploymentHistory" => "HR & Attendance",
            "Branch" or "BranchInventory" => "Branch Management",
            "ApplicationUser" => "User Management",
            "ApprovalRequest" => "Approval Workflow",
            "TenantSubscription" or "TenantModule" or "Company" or "CompanyDatabase" or "Device"
                or "PlatformSetting" => "Master Admin",
            "System" => "Backup & System",
            _ => "General"
        };

        /// <summary>
        /// Excludes routine sign-in events and background auto-backup syncs from audit reports
        /// so operational and administrative system movements remain clear and signal-focused.
        /// </summary>
        public static bool IsExcludedSystemNoise(AuditLog entry) =>
            IsExcludedSystemNoise(entry.Action, entry.UserId, entry.UserName);

        public static bool IsExcludedSystemNoise(string? action, string? userId, string? userName)
        {
            if (string.Equals(userId, "system-auto-backup", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(userName, "Auto Cloud Backup", StringComparison.OrdinalIgnoreCase))
                return true;

            if (string.IsNullOrWhiteSpace(action)) return false;
            string act = action.Trim();
            return act.Equals("User Signed In", StringComparison.OrdinalIgnoreCase) ||
                   act.Equals("Signed In", StringComparison.OrdinalIgnoreCase) ||
                   act.Equals("Sign In", StringComparison.OrdinalIgnoreCase) ||
                   act.Equals("Login", StringComparison.OrdinalIgnoreCase) ||
                   (act.Contains("Auto", StringComparison.OrdinalIgnoreCase) &&
                    act.Contains("Backup", StringComparison.OrdinalIgnoreCase));
        }

        public static string? Snapshot(object? value)
        {
            if (value == null) return null;
            string json = JsonSerializer.Serialize(value, _jsonOpts);
            return json.Length > 2000 ? json[..2000] : json;
        }

        public static void Record(
            TenantErpDbContext db,
            Actor actor,
            string action,
            string entityType,
            string? entityId,
            string? details = null,
            string? module = null,
            string? transactionReference = null,
            string? oldValues = null,
            string? newValues = null,
            string? reason = null,
            int? branchId = null)
        {
            var resolvedModule = string.IsNullOrWhiteSpace(module) ? ResolveModule(entityType) : module.Trim();
            var resolvedBranch = branchId ?? actor.BranchId;

            // Avoid duplicate audit logs emitted within the exact same unit-of-work for the same entity & action
            bool alreadyQueued = db.ChangeTracker.Entries<AuditLog>()
                .Any(e => e.State == EntityState.Added &&
                          string.Equals(e.Entity.Action, action, StringComparison.OrdinalIgnoreCase) &&
                          string.Equals(e.Entity.EntityType, entityType, StringComparison.OrdinalIgnoreCase) &&
                          string.Equals(e.Entity.EntityId, entityId, StringComparison.OrdinalIgnoreCase));
            if (alreadyQueued)
                return;

            db.AuditLogs.Add(new AuditLog
            {
                Timestamp = DateTime.UtcNow,
                UserId = actor.UserId,
                UserName = actor.Name,
                Action = Trunc(action, 100) ?? "Action",
                Module = Trunc(resolvedModule, 60) ?? "General",
                EntityType = Trunc(entityType, 60) ?? "General",
                EntityId = Trunc(entityId, 60),
                TransactionReference = Trunc(transactionReference, 80),
                OldValues = Trunc(oldValues, 2000),
                NewValues = Trunc(newValues, 2000),
                Reason = Trunc(reason, 500),
                BranchId = resolvedBranch,
                Details = Trunc(details, 2000)
            });
        }

        public static void RecordMaster(
            MasterErpDbContext masterDb,
            Actor actor,
            string action,
            string module,
            string entityType,
            string? entityId,
            string? transactionReference = null,
            string? oldValues = null,
            string? newValues = null,
            string? reason = null)
        {
            masterDb.MasterAuditLogs.Add(new MasterAuditLog
            {
                Timestamp = DateTime.UtcNow,
                UserId = actor.UserId,
                UserName = actor.Name,
                Action = Trunc(action, 100) ?? "Action",
                Module = Trunc(module, 60) ?? "Master Admin",
                EntityType = Trunc(entityType, 60) ?? "System",
                EntityId = Trunc(entityId, 60),
                TransactionReference = Trunc(transactionReference, 80),
                OldValues = Trunc(oldValues, 2000),
                NewValues = Trunc(newValues, 2000),
                Reason = Trunc(reason, 500)
            });
        }

        public async Task<List<AuditLogItemDto>> QueryAsync(
            TenantErpDbContext db,
            DateTime? fromUtc = null,
            DateTime? toUtc = null,
            string? user = null,
            string? module = null,
            string? action = null,
            int? branchId = null,
            string? transactionRef = null,
            string? search = null,
            int take = 500,
            bool includeSystemNoise = false)
        {
            var q = db.AuditLogs.AsNoTracking().AsQueryable();

            if (!includeSystemNoise)
            {
                q = q.Where(a =>
                    a.UserId != "system-auto-backup" &&
                    a.UserName != "Auto Cloud Backup" &&
                    a.Action != "User Signed In" &&
                    a.Action != "Signed In" &&
                    a.Action != "Sign In" &&
                    a.Action != "Login");
            }

            if (fromUtc.HasValue)
                q = q.Where(a => a.Timestamp >= fromUtc.Value);
            if (toUtc.HasValue)
                q = q.Where(a => a.Timestamp < toUtc.Value);
            if (!string.IsNullOrWhiteSpace(user))
            {
                var u = user.Trim();
                q = q.Where(a => (a.UserName != null && a.UserName.Contains(u)) ||
                                 (a.UserId != null && a.UserId.Contains(u)));
            }
            if (!string.IsNullOrWhiteSpace(action))
            {
                var act = action.Trim();
                q = q.Where(a => a.Action.Contains(act));
            }
            if (branchId.HasValue)
                q = q.Where(a => a.BranchId == branchId.Value);
            if (!string.IsNullOrWhiteSpace(transactionRef))
            {
                var r = transactionRef.Trim();
                q = q.Where(a => (a.TransactionReference != null && a.TransactionReference.Contains(r)) ||
                                 (a.EntityId != null && a.EntityId.Contains(r)) ||
                                 (a.Details != null && a.Details.Contains(r)));
            }
            if (!string.IsNullOrWhiteSpace(search))
            {
                var s = search.Trim();
                q = q.Where(a => a.Action.Contains(s) ||
                                 a.EntityType.Contains(s) ||
                                 (a.EntityId != null && a.EntityId.Contains(s)) ||
                                 (a.TransactionReference != null && a.TransactionReference.Contains(s)) ||
                                 (a.UserName != null && a.UserName.Contains(s)) ||
                                 (a.Reason != null && a.Reason.Contains(s)) ||
                                 (a.Details != null && a.Details.Contains(s)));
            }

            if (!string.IsNullOrWhiteSpace(module))
            {
                string mod = module.Trim();
                var aliases = ResolveModuleAliases(mod);
                var entityTypes = ResolveEntityTypesForModule(mod);
                q = q.Where(a => aliases.Contains(a.Module) || a.Module.Contains(mod) ||
                                 ((a.Module == "General" || a.Module == "") && entityTypes.Contains(a.EntityType)));
            }

            // Module can either be stored or inferred cleanly for historical logs
            var list = await q
                .OrderByDescending(a => a.Timestamp)
                .ThenByDescending(a => a.AuditLogId)
                .Take(Math.Clamp(take, 1, 2000))
                .ToListAsync();
            if (!includeSystemNoise)
                list = list.Where(a => !IsExcludedSystemNoise(a)).ToList();

            var branches = await db.Branches.AsNoTracking()
                .ToDictionaryAsync(b => b.BranchId, b => b.BranchName);

            return list.Select(a =>
            {
                string mod = string.IsNullOrWhiteSpace(a.Module) ? ResolveModule(a.EntityType) : a.Module;
                string? bName = a.BranchId.HasValue && branches.TryGetValue(a.BranchId.Value, out var bn) ? bn : null;
                return new AuditLogItemDto
                {
                    AuditLogId = a.AuditLogId,
                    Timestamp = a.Timestamp,
                    UserId = a.UserId,
                    UserName = a.UserName,
                    Action = a.Action,
                    Module = mod,
                    EntityType = a.EntityType,
                    EntityId = a.EntityId,
                    TransactionReference = a.TransactionReference,
                    OldValues = a.OldValues,
                    NewValues = a.NewValues,
                    Reason = a.Reason,
                    BranchId = a.BranchId,
                    BranchName = bName,
                    Details = a.Details
                };
            }).ToList();
        }

        private static string[] ResolveModuleAliases(string filter) => filter.ToLowerInvariant() switch
        {
            "sales & pos" or "sales" or "pos" => new[] { "Sales & POS", "Sales", "POS" },
            "finance & tax" or "finance" => new[] { "Finance & Tax", "Finance", "Tax" },
            "hr & attendance" or "hr" or "leave & attendance" => new[] { "HR & Attendance", "HR", "Leave & Attendance", "Attendance" },
            "branch management" or "branches" => new[] { "Branch Management", "Branches" },
            "user management" or "users" or "security" => new[] { "User Management", "Users", "Security" },
            "approval workflow" or "approvals" => new[] { "Approval Workflow", "Approvals" },
            _ => new[] { filter }
        };

        private static string[] ResolveEntityTypesForModule(string filter) => filter.ToLowerInvariant() switch
        {
            "sales & pos" or "sales" or "pos" => new[] { "Sale", "SaleReturn" },
            "inventory" => new[] { "Product", "ProductCategory", "Inventory", "StockMovement" },
            "customers" => new[] { "Customer" },
            "suppliers" => new[] { "Supplier" },
            "procurement" => new[] { "PurchaseOrder", "PurchaseRequest", "GoodsReceipt" },
            "deliveries" => new[] { "DeliveryOrder" },
            "finance & tax" or "finance" => new[] { "FinancialTransaction", "AccountPayable", "AccountReceivable", "PaymentRecord", "TaxConfiguration", "TaxAdjustment", "TaxPayment", "ExpenseCategory" },
            "payroll" => new[] { "PayrollPeriod", "PayrollRecord", "EmployeeLoan", "PayrollContributionSetting" },
            "hr & attendance" or "hr" or "leave & attendance" => new[] { "Employee", "Department", "LeaveRequest", "AttendanceRecord", "EmploymentHistory", "CompensationSetting" },
            "branch management" or "branches" => new[] { "Branch", "BranchInventory" },
            "user management" or "users" or "security" => new[] { "ApplicationUser", "TenantSubscription" },
            "approval workflow" or "approvals" => new[] { "ApprovalRequest", "PurchaseOrder", "PurchaseRequest", "LeaveRequest", "PayrollPeriod" },
            _ => Array.Empty<string>()
        };

        public async Task<TransactionTimelineDto> GetTimelineAsync(
            TenantErpDbContext db, string entityType, string entityId, string? transactionReference = null)
        {
            var eType = entityType.Trim();
            var eId = entityId.Trim();
            var txRef = transactionReference?.Trim();

            var auditLogs = await db.AuditLogs.AsNoTracking()
                .Where(a => (a.EntityType == eType && a.EntityId == eId) ||
                            (!string.IsNullOrEmpty(txRef) && a.TransactionReference == txRef) ||
                            (!string.IsNullOrEmpty(eId) && a.TransactionReference == eId))
                .OrderBy(a => a.Timestamp)
                .ThenBy(a => a.AuditLogId)
                .ToListAsync();

            var branches = await db.Branches.AsNoTracking()
                .ToDictionaryAsync(b => b.BranchId, b => b.BranchName);

            var approvalReq = await db.ApprovalRequests.AsNoTracking()
                .Include(r => r.History)
                .FirstOrDefaultAsync(r => r.EntityType == eType && r.EntityId == eId);

            var stockMoves = new List<StockMovementTimelineItemDto>();
            if (int.TryParse(eId, out int intId))
            {
                bool isProdType = eType == "Product" || eType == "Inventory";
                var smQuery = db.StockMovements.AsNoTracking().Where(m =>
                    (isProdType && m.ProductId == intId) ||
                    (m.ReferenceType == eType && m.ReferenceId == intId));

                if (eType == "PurchaseOrder")
                {
                    var grIds = await db.GoodsReceipts.AsNoTracking()
                        .Where(g => g.PurchaseOrderId == intId)
                        .Select(g => g.GoodsReceiptId)
                        .ToListAsync();
                    smQuery = db.StockMovements.AsNoTracking().Where(m =>
                        m.ReferenceType == "GoodsReceipt" && m.ReferenceId.HasValue && grIds.Contains(m.ReferenceId.Value));
                }

                var rawMoves = await smQuery.OrderBy(m => m.MovementDate).ToListAsync();
                if (rawMoves.Count > 0)
                {
                    var pIds = rawMoves.Select(m => m.ProductId).Distinct().ToList();
                    var pNames = await db.Products.AsNoTracking()
                        .Where(p => pIds.Contains(p.ProductId))
                        .ToDictionaryAsync(p => p.ProductId, p => p.ProductName);
                    stockMoves = rawMoves.Select(m => new StockMovementTimelineItemDto
                    {
                        StockMovementId = m.StockMovementId,
                        MovementDate = m.MovementDate,
                        MovementType = m.MovementType,
                        ProductId = m.ProductId,
                        ProductName = pNames.TryGetValue(m.ProductId, out var pn) ? pn : $"#{m.ProductId}",
                        Quantity = m.Quantity,
                        QuantityAfter = m.QuantityAfter,
                        ReferenceNumber = m.ReferenceNumber,
                        PerformedBy = m.PerformedBy,
                        Notes = m.Notes
                    }).ToList();
                }
            }

            return new TransactionTimelineDto
            {
                EntityType = eType,
                EntityId = eId,
                TransactionReference = txRef ?? approvalReq?.TransactionReference ?? auditLogs.FirstOrDefault(a => a.TransactionReference != null)?.TransactionReference,
                AuditEntries = auditLogs.Select(a => new AuditLogItemDto
                {
                    AuditLogId = a.AuditLogId,
                    Timestamp = a.Timestamp,
                    UserId = a.UserId,
                    UserName = a.UserName,
                    Action = a.Action,
                    Module = string.IsNullOrWhiteSpace(a.Module) ? ResolveModule(a.EntityType) : a.Module,
                    EntityType = a.EntityType,
                    EntityId = a.EntityId,
                    TransactionReference = a.TransactionReference,
                    OldValues = a.OldValues,
                    NewValues = a.NewValues,
                    Reason = a.Reason,
                    BranchId = a.BranchId,
                    BranchName = a.BranchId.HasValue && branches.TryGetValue(a.BranchId.Value, out var bn) ? bn : null,
                    Details = a.Details
                }).ToList(),
                ApprovalHistory = approvalReq?.History
                    .OrderBy(h => h.Timestamp)
                    .Select(h => new ApprovalHistoryItemDto
                    {
                        ApprovalHistoryId = h.ApprovalHistoryId,
                        Stage = h.Stage,
                        Action = h.Action,
                        ApproverName = h.ApproverName,
                        ApproverRole = h.ApproverRole,
                        PreviousStatus = h.PreviousStatus,
                        NewStatus = h.NewStatus,
                        Remarks = h.Remarks,
                        Timestamp = h.Timestamp,
                        DurationHours = h.DurationHours
                    }).ToList() ?? new(),
                StockMovements = stockMoves
            };
        }

        private static string? Trunc(string? s, int max) =>
            string.IsNullOrEmpty(s) ? s : (s.Length > max ? s[..max] : s);
    }
}

