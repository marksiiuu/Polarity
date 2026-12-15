using Microsoft.EntityFrameworkCore;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.infrastructure.data;

namespace Polarity.infrastructure.services
{
    /// <summary>
    /// Centralized multi-stage approval workflow engine shared across Procurement, HR/Leaves, and Payroll.
    /// Avoids duplicated status transition checks, enforces remarks on rejection/return, and tracks SLAs.
    /// </summary>
    public class ApprovalService
    {
        public async Task<ApprovalRequest> EnsureSubmittedAsync(
            TenantErpDbContext db,
            string module,
            string entityType,
            string entityId,
            string transactionReference,
            string title,
            Actor requester,
            int totalStages = 1,
            string responsibleRole = "Manager",
            DateTime? dueAt = null,
            int? branchId = null,
            string? remarks = null)
        {
            var now = DateTime.UtcNow;
            var existing = await db.ApprovalRequests
                .Include(r => r.History)
                .FirstOrDefaultAsync(r => r.EntityType == entityType && r.EntityId == entityId);

            if (existing == null)
            {
                existing = new ApprovalRequest
                {
                    Module = module,
                    EntityType = entityType,
                    EntityId = entityId,
                    TransactionReference = transactionReference,
                    Title = title,
                    CurrentStage = 1,
                    TotalStages = Math.Max(1, totalStages),
                    Status = ApprovalStatuses.Pending,
                    CurrentResponsibleRole = responsibleRole,
                    RequestedByUserId = requester.UserId,
                    RequestedBy = requester.Name,
                    SubmittedAt = now,
                    DueAt = dueAt ?? now.AddHours(48),
                    Remarks = remarks,
                    BranchId = branchId ?? requester.BranchId
                };
                existing.History.Add(new ApprovalHistory
                {
                    Stage = 1,
                    Action = "Submitted",
                    ApproverUserId = requester.UserId,
                    ApproverName = requester.Name,
                    ApproverRole = string.IsNullOrWhiteSpace(requester.Role) ? "User" : requester.Role,
                    PreviousStatus = ApprovalStatuses.Draft,
                    NewStatus = ApprovalStatuses.Pending,
                    Remarks = remarks,
                    Timestamp = now,
                    DurationHours = 0m
                });
                db.ApprovalRequests.Add(existing);
            }
            else
            {
                string prev = existing.Status;
                existing.TransactionReference = transactionReference;
                existing.Title = title;
                existing.TotalStages = Math.Max(1, totalStages);
                existing.CurrentStage = 1;
                existing.Status = ApprovalStatuses.Pending;
                existing.CurrentResponsibleRole = responsibleRole;
                existing.SubmittedAt = now;
                existing.DueAt = dueAt ?? now.AddHours(48);
                existing.Remarks = remarks ?? existing.Remarks;
                existing.BranchId ??= branchId ?? requester.BranchId;

                existing.History.Add(new ApprovalHistory
                {
                    Stage = 1,
                    Action = "Resubmitted",
                    ApproverUserId = requester.UserId,
                    ApproverName = requester.Name,
                    ApproverRole = string.IsNullOrWhiteSpace(requester.Role) ? "User" : requester.Role,
                    PreviousStatus = prev,
                    NewStatus = ApprovalStatuses.Pending,
                    Remarks = remarks,
                    Timestamp = now,
                    DurationHours = ComputeDurationHours(existing.LastActionAt ?? existing.SubmittedAt, now)
                });
            }

            return existing;
        }

        public async Task<ApprovalRequest> RecordDecisionAsync(
            TenantErpDbContext db,
            string module,
            string entityType,
            string entityId,
            string transactionReference,
            string title,
            string action,
            string? remarks,
            Actor actor,
            bool requireRemarksOnRejectOrReturn = true,
            bool enforceSeparateUser = false,
            string? requestedByUserIdFallback = null,
            string? requestedByNameFallback = null,
            DateTime? submittedAtFallback = null,
            int totalStages = 1,
            int nextStage = 1,
            string? nextResponsibleRole = null,
            string? explicitNewStatus = null,
            int? branchId = null)
        {
            var act = action.Trim();
            bool isRejectOrReturn = act.Equals("Reject", StringComparison.OrdinalIgnoreCase) ||
                                    act.Equals("Rejected", StringComparison.OrdinalIgnoreCase) ||
                                    act.Equals("Return", StringComparison.OrdinalIgnoreCase) ||
                                    act.Equals("Returned", StringComparison.OrdinalIgnoreCase) ||
                                    act.Equals("Return for Correction", StringComparison.OrdinalIgnoreCase);

            if (requireRemarksOnRejectOrReturn && isRejectOrReturn && string.IsNullOrWhiteSpace(remarks))
                throw new BusinessRuleException("Remarks/reason are required when rejecting or returning an item for correction.");

            var req = await db.ApprovalRequests
                .Include(r => r.History)
                .FirstOrDefaultAsync(r => r.EntityType == entityType && r.EntityId == entityId);

            var now = DateTime.UtcNow;
            if (req == null)
            {
                var subAt = submittedAtFallback ?? now;
                req = new ApprovalRequest
                {
                    Module = module,
                    EntityType = entityType,
                    EntityId = entityId,
                    TransactionReference = transactionReference,
                    Title = title,
                    CurrentStage = 1,
                    TotalStages = Math.Max(1, totalStages),
                    Status = ApprovalStatuses.Pending,
                    CurrentResponsibleRole = "Manager",
                    RequestedByUserId = requestedByUserIdFallback ?? string.Empty,
                    RequestedBy = requestedByNameFallback ?? "System",
                    SubmittedAt = subAt,
                    DueAt = subAt.AddHours(48),
                    BranchId = branchId
                };
                db.ApprovalRequests.Add(req);
            }

            if (enforceSeparateUser &&
                !string.IsNullOrWhiteSpace(req.RequestedByUserId) &&
                string.Equals(req.RequestedByUserId, actor.UserId, StringComparison.OrdinalIgnoreCase) &&
                !isRejectOrReturn &&
                !act.Equals("Cancel", StringComparison.OrdinalIgnoreCase))
            {
                throw new BusinessRuleException(
                    "Separation of duties violation: the same user who submitted this item cannot approve or release it.", 403);
            }

            string prevStatus = req.Status;
            string newStatus = !string.IsNullOrWhiteSpace(explicitNewStatus)
                ? explicitNewStatus
                : act.ToLowerInvariant() switch
                {
                    "approve" or "approved" => ApprovalStatuses.Approved,
                    "reject" or "rejected" => ApprovalStatuses.Rejected,
                    "return" or "returned" or "return for correction" => ApprovalStatuses.ReturnedForCorrection,
                    "cancel" or "cancelled" => ApprovalStatuses.Cancelled,
                    "release" or "released" or "complete" or "completed" => ApprovalStatuses.Completed,
                    _ => ApprovalStatuses.Approved
                };

            int actionStage = req.CurrentStage;
            DateTime baselineTime = req.LastActionAt ?? req.SubmittedAt;
            decimal durationHrs = ComputeDurationHours(baselineTime, now);

            req.Status = newStatus;
            req.CurrentStage = Math.Clamp(nextStage, 1, Math.Max(1, req.TotalStages));
            req.CurrentResponsibleRole = nextResponsibleRole ?? (newStatus is ApprovalStatuses.Approved or ApprovalStatuses.Rejected or ApprovalStatuses.Cancelled or ApprovalStatuses.Completed
                ? "Completed"
                : "Manager");
            req.LastActionByUserId = actor.UserId;
            req.LastActionBy = actor.Name;
            req.LastActionAt = now;
            if (!string.IsNullOrWhiteSpace(remarks))
                req.Remarks = remarks.Trim();

            req.History.Add(new ApprovalHistory
            {
                Stage = actionStage,
                Action = NormalizeHistoryAction(act),
                ApproverUserId = actor.UserId,
                ApproverName = actor.Name,
                ApproverRole = string.IsNullOrWhiteSpace(actor.Role) ? "Approver" : actor.Role,
                PreviousStatus = prevStatus,
                NewStatus = newStatus,
                Remarks = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim(),
                Timestamp = now,
                DurationHours = durationHrs
            });

            AuditTrailService.Record(
                db, actor,
                action: $"{entityType} {NormalizeHistoryAction(act)}",
                entityType: entityType,
                entityId: entityId,
                details: $"{transactionReference} ({prevStatus} -> {newStatus})" +
                         (string.IsNullOrWhiteSpace(remarks) ? "" : $" • Remarks: {remarks.Trim()}"),
                module: module,
                transactionReference: transactionReference,
                oldValues: AuditTrailService.Snapshot(new { Status = prevStatus, Stage = actionStage }),
                newValues: AuditTrailService.Snapshot(new { Status = newStatus, Stage = req.CurrentStage, Remarks = remarks?.Trim() }),
                reason: remarks?.Trim(),
                branchId: branchId ?? req.BranchId);

            return req;
        }

        public async Task<List<ApprovalRequestItemDto>> GetInboxAsync(
            TenantErpDbContext db,
            string[] enabledModules,
            bool isAdminOrAbove,
            string? module = null,
            string? status = null,
            int? branchId = null,
            bool overdueOnly = false)
        {
            var enabledSet = enabledModules.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var now = DateTime.UtcNow;

            var stored = await db.ApprovalRequests.AsNoTracking()
                .Include(r => r.History)
                .OrderByDescending(r => r.SubmittedAt)
                .ToListAsync();

            var seenKeys = stored
                .Select(r => $"{r.EntityType}:{r.EntityId}")
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var list = stored.Select(r => ToDto(r, now)).ToList();

            // Backfill legacy/pre-existing workflow items that were created before ApprovalRequest tracking
            if (enabledSet.Contains(ErpModules.Procurement))
            {
                var prs = await db.PurchaseRequests.AsNoTracking().Include(x => x.Items).ToListAsync();
                foreach (var pr in prs.Where(p => !seenKeys.Contains($"PurchaseRequest:{p.PurchaseRequestId}")))
                {
                    list.Add(new ApprovalRequestItemDto
                    {
                        ApprovalRequestId = -pr.PurchaseRequestId,
                        Module = "Procurement",
                        EntityType = "PurchaseRequest",
                        EntityId = pr.PurchaseRequestId.ToString(),
                        TransactionReference = pr.RequestNumber,
                        Title = $"PR • {pr.Items.Count} item(s)",
                        CurrentStage = 1,
                        TotalStages = 1,
                        Status = MapPrStatus(pr.Status),
                        CurrentResponsibleRole = pr.Status == PurchaseRequestStatus.Pending ? "Manager" : "Completed",
                        RequestedBy = pr.RequestedBy,
                        SubmittedAt = pr.SubmittedAt ?? pr.RequestDate,
                        DueAt = pr.DueAt ?? (pr.SubmittedAt ?? pr.RequestDate).AddHours(48),
                        IsOverdue = pr.Status == PurchaseRequestStatus.Pending && (pr.DueAt ?? pr.RequestDate.AddHours(48)) < now,
                        PendingHours = ComputeDurationHours(pr.SubmittedAt ?? pr.RequestDate, pr.ApprovedAt ?? pr.RejectedAt ?? now),
                        LastActionBy = pr.ApprovedBy ?? pr.RejectedBy,
                        LastActionAt = pr.ApprovedAt ?? pr.RejectedAt,
                        Remarks = pr.RejectionReason ?? pr.Remarks ?? pr.Notes,
                        BranchId = pr.BranchId
                    });
                }

                var pos = await db.PurchaseOrders.AsNoTracking().Include(x => x.Items).ToListAsync();
                foreach (var po in pos.Where(p => !seenKeys.Contains($"PurchaseOrder:{p.PurchaseOrderId}")))
                {
                    string mapped = MapPoStatus(po.Status);
                    var subAt = po.SubmittedAt ?? po.OrderDate;
                    var dueAt = po.DueAt ?? subAt.AddHours(48);
                    list.Add(new ApprovalRequestItemDto
                    {
                        ApprovalRequestId = -100000 - po.PurchaseOrderId,
                        Module = "Procurement",
                        EntityType = "PurchaseOrder",
                        EntityId = po.PurchaseOrderId.ToString(),
                        TransactionReference = po.PoNumber,
                        Title = $"PO • {po.SupplierName} (₱{po.TotalAmount:#,##0.00})",
                        CurrentStage = 1,
                        TotalStages = 1,
                        Status = mapped,
                        CurrentResponsibleRole = po.Status == PurchaseOrderStatus.PendingApproval ? "Manager" : "Completed",
                        RequestedBy = po.CreatedBy,
                        SubmittedAt = subAt,
                        DueAt = dueAt,
                        IsOverdue = po.Status == PurchaseOrderStatus.PendingApproval && dueAt < now,
                        PendingHours = ComputeDurationHours(subAt, po.ApprovedAt ?? now),
                        LastActionBy = po.ApprovedBy,
                        LastActionAt = po.ApprovedAt,
                        Remarks = po.RejectionReason ?? po.Notes,
                        BranchId = po.BranchId
                    });
                }
            }

            if (enabledSet.Contains(ErpModules.LeaveAttendance))
            {
                var leaves = await db.LeaveRequests.AsNoTracking().ToListAsync();
                foreach (var l in leaves.Where(x => !seenKeys.Contains($"LeaveRequest:{x.LeaveRequestId}")))
                {
                    var subAt = l.SubmittedAt ?? l.CreatedAt;
                    var dueAt = l.DueAt ?? subAt.AddHours(48);
                    list.Add(new ApprovalRequestItemDto
                    {
                        ApprovalRequestId = -200000 - l.LeaveRequestId,
                        Module = "Leave & Attendance",
                        EntityType = "LeaveRequest",
                        EntityId = l.LeaveRequestId.ToString(),
                        TransactionReference = $"LR-{l.LeaveRequestId:D4}",
                        Title = $"{l.EmployeeName} • {l.LeaveType} ({l.DaysCount:0.##}d)",
                        CurrentStage = 1,
                        TotalStages = 1,
                        Status = MapLeaveStatus(l.Status),
                        CurrentResponsibleRole = l.Status == LeaveStatus.Pending ? "Manager" : "Completed",
                        RequestedBy = l.EmployeeName,
                        SubmittedAt = subAt,
                        DueAt = dueAt,
                        IsOverdue = l.Status == LeaveStatus.Pending && dueAt < now,
                        PendingHours = ComputeDurationHours(subAt, l.ReviewedAt ?? now),
                        LastActionBy = l.ApprovedBy,
                        LastActionAt = l.ReviewedAt,
                        Remarks = l.ReviewerRemarks ?? l.Reason,
                        BranchId = l.BranchId
                    });
                }
            }

            if (enabledSet.Contains(ErpModules.Payroll))
            {
                var periods = await db.PayrollPeriods.AsNoTracking().ToListAsync();
                foreach (var pp in periods.Where(x => !seenKeys.Contains($"PayrollPeriod:{x.PayrollPeriodId}")))
                {
                    string mapped = MapPayrollStatus(pp.Status);
                    list.Add(new ApprovalRequestItemDto
                    {
                        ApprovalRequestId = -300000 - pp.PayrollPeriodId,
                        Module = "Payroll",
                        EntityType = "PayrollPeriod",
                        EntityId = pp.PayrollPeriodId.ToString(),
                        TransactionReference = pp.PeriodCode,
                        Title = $"Payroll {pp.PeriodCode} (Net ₱{pp.TotalNet:#,##0.00})",
                        CurrentStage = pp.Status is PayrollStatus.Finalized ? 3 : (pp.Status == PayrollStatus.Approved ? 2 : 1),
                        TotalStages = 3,
                        Status = mapped,
                        CurrentResponsibleRole = pp.Status == PayrollStatus.Approved ? "Administrator" : (mapped == ApprovalStatuses.Pending ? "Administrator" : "Completed"),
                        RequestedBy = "Payroll Manager",
                        SubmittedAt = pp.CreatedAt,
                        DueAt = pp.CreatedAt.AddHours(48),
                        IsOverdue = mapped == ApprovalStatuses.Pending && pp.CreatedAt.AddHours(48) < now,
                        PendingHours = ComputeDurationHours(pp.CreatedAt, pp.FinalizedAt ?? pp.ApprovedAt ?? now),
                        LastActionBy = pp.FinalizedBy ?? pp.ApprovedBy,
                        LastActionAt = pp.FinalizedAt ?? pp.ApprovedAt,
                        Remarks = $"Status: {pp.Status}"
                    });
                }
            }

            // Respect module access & role boundaries
            list = list.Where(item => IsModuleVisible(item.Module, enabledSet, isAdminOrAbove)).ToList();

            if (!string.IsNullOrWhiteSpace(module) && !module.Equals("All", StringComparison.OrdinalIgnoreCase))
                list = list.Where(x => x.Module.Equals(module.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
            if (!string.IsNullOrWhiteSpace(status) && !status.Equals("All", StringComparison.OrdinalIgnoreCase))
                list = list.Where(x => x.Status.Equals(status.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
            if (branchId.HasValue)
                list = list.Where(x => x.BranchId == branchId.Value).ToList();
            if (overdueOnly)
                list = list.Where(x => x.IsOverdue).ToList();

            return list.OrderByDescending(x => x.SubmittedAt).ToList();
        }

        public async Task<ApprovalSummaryDto> GetSummaryAsync(
            TenantErpDbContext db, string[] enabledModules, bool isAdminOrAbove,
            DateTime? fromUtc = null, DateTime? toUtc = null, int? branchId = null)
        {
            var items = await GetInboxAsync(db, enabledModules, isAdminOrAbove, branchId: branchId);
            if (fromUtc.HasValue) items = items.Where(x => x.SubmittedAt >= fromUtc.Value).ToList();
            if (toUtc.HasValue) items = items.Where(x => x.SubmittedAt < toUtc.Value).ToList();

            var completedDurations = items
                .Where(x => x.LastActionAt.HasValue)
                .Select(x => ComputeDurationHours(x.SubmittedAt, x.LastActionAt!.Value))
                .ToList();

            var byModule = items.GroupBy(x => x.Module)
                .Select(g => new ApprovalBreakdownDto
                {
                    Key = g.Key,
                    Total = g.Count(),
                    Approved = g.Count(x => x.Status is ApprovalStatuses.Approved or ApprovalStatuses.Completed),
                    Pending = g.Count(x => x.Status is ApprovalStatuses.Pending or ApprovalStatuses.UnderReview),
                    RejectedOrReturned = g.Count(x => x.Status is ApprovalStatuses.Rejected or ApprovalStatuses.ReturnedForCorrection),
                    AvgDurationHours = g.Any(x => x.LastActionAt.HasValue)
                        ? Math.Round(g.Where(x => x.LastActionAt.HasValue).Average(x => ComputeDurationHours(x.SubmittedAt, x.LastActionAt!.Value)), 2)
                        : 0m
                }).OrderByDescending(x => x.Total).ToList();

            var byApprover = items
                .Where(x => !string.IsNullOrWhiteSpace(x.LastActionBy))
                .GroupBy(x => x.LastActionBy!)
                .Select(g => new ApprovalBreakdownDto
                {
                    Key = g.Key,
                    Total = g.Count(),
                    Approved = g.Count(x => x.Status is ApprovalStatuses.Approved or ApprovalStatuses.Completed),
                    Pending = g.Count(x => x.Status is ApprovalStatuses.Pending or ApprovalStatuses.UnderReview),
                    RejectedOrReturned = g.Count(x => x.Status is ApprovalStatuses.Rejected or ApprovalStatuses.ReturnedForCorrection),
                    AvgDurationHours = g.Any(x => x.LastActionAt.HasValue)
                        ? Math.Round(g.Where(x => x.LastActionAt.HasValue).Average(x => ComputeDurationHours(x.SubmittedAt, x.LastActionAt!.Value)), 2)
                        : 0m
                }).OrderByDescending(x => x.Total).ToList();

            return new ApprovalSummaryDto
            {
                TotalSubmitted = items.Count,
                Pending = items.Count(x => x.Status is ApprovalStatuses.Pending or ApprovalStatuses.UnderReview),
                Approved = items.Count(x => x.Status is ApprovalStatuses.Approved or ApprovalStatuses.Completed),
                Rejected = items.Count(x => x.Status == ApprovalStatuses.Rejected),
                Returned = items.Count(x => x.Status == ApprovalStatuses.ReturnedForCorrection),
                Cancelled = items.Count(x => x.Status == ApprovalStatuses.Cancelled),
                OverdueCount = items.Count(x => x.IsOverdue),
                AverageApprovalHours = completedDurations.Count > 0 ? Math.Round(completedDurations.Average(), 2) : 0m,
                ByModule = byModule,
                ByApprover = byApprover
            };
        }

        private static ApprovalRequestItemDto ToDto(ApprovalRequest r, DateTime now)
        {
            bool isPending = r.Status is ApprovalStatuses.Pending or ApprovalStatuses.UnderReview;
            return new ApprovalRequestItemDto
            {
                ApprovalRequestId = r.ApprovalRequestId,
                Module = r.Module,
                EntityType = r.EntityType,
                EntityId = r.EntityId,
                TransactionReference = r.TransactionReference,
                Title = r.Title,
                CurrentStage = r.CurrentStage,
                TotalStages = r.TotalStages,
                Status = r.Status,
                CurrentResponsibleRole = r.CurrentResponsibleRole,
                RequestedBy = r.RequestedBy,
                SubmittedAt = r.SubmittedAt,
                DueAt = r.DueAt,
                IsOverdue = isPending && r.DueAt.HasValue && r.DueAt.Value < now,
                PendingHours = ComputeDurationHours(r.SubmittedAt, isPending ? now : (r.LastActionAt ?? now)),
                LastActionBy = r.LastActionBy,
                LastActionAt = r.LastActionAt,
                Remarks = r.Remarks,
                BranchId = r.BranchId,
                History = r.History.OrderBy(h => h.Timestamp).Select(h => new ApprovalHistoryItemDto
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
                }).ToList()
            };
        }

        private static decimal ComputeDurationHours(DateTime fromUtc, DateTime toUtc) =>
            Math.Max(0m, Math.Round((decimal)(toUtc - fromUtc).TotalHours, 2));

        private static string NormalizeHistoryAction(string raw) => raw.ToLowerInvariant() switch
        {
            "approve" or "approved" => "Approved",
            "reject" or "rejected" => "Rejected",
            "return" or "returned" or "return for correction" => "Returned for Correction",
            "cancel" or "cancelled" => "Cancelled",
            "release" or "released" => "Released",
            _ => raw
        };

        private static string MapPrStatus(string s) => s switch
        {
            PurchaseRequestStatus.Pending => ApprovalStatuses.Pending,
            PurchaseRequestStatus.Approved or PurchaseRequestStatus.Converted => ApprovalStatuses.Approved,
            PurchaseRequestStatus.Rejected => ApprovalStatuses.Rejected,
            PurchaseRequestStatus.Returned => ApprovalStatuses.ReturnedForCorrection,
            _ => ApprovalStatuses.Pending
        };

        private static string MapPoStatus(string s) => s switch
        {
            PurchaseOrderStatus.PendingApproval => ApprovalStatuses.Pending,
            PurchaseOrderStatus.Approved or PurchaseOrderStatus.PartiallyReceived or PurchaseOrderStatus.Received => ApprovalStatuses.Approved,
            PurchaseOrderStatus.Cancelled => ApprovalStatuses.Cancelled,
            PurchaseOrderStatus.Rejected => ApprovalStatuses.Rejected,
            PurchaseOrderStatus.Returned => ApprovalStatuses.ReturnedForCorrection,
            _ => ApprovalStatuses.Pending
        };

        private static string MapLeaveStatus(string s) => s switch
        {
            LeaveStatus.Pending => ApprovalStatuses.Pending,
            LeaveStatus.Approved => ApprovalStatuses.Approved,
            LeaveStatus.Rejected => ApprovalStatuses.Rejected,
            LeaveStatus.Returned => ApprovalStatuses.ReturnedForCorrection,
            _ => ApprovalStatuses.Pending
        };

        private static string MapPayrollStatus(string s) => s switch
        {
            PayrollStatus.Finalized => ApprovalStatuses.Completed,
            PayrollStatus.Approved => ApprovalStatuses.UnderReview,
            PayrollStatus.Computed or PayrollStatus.Draft => ApprovalStatuses.Pending,
            _ => s
        };

        private static bool IsModuleVisible(string module, HashSet<string> enabled, bool isAdminOrAbove) => module switch
        {
            "Procurement" => enabled.Contains(ErpModules.Procurement),
            "Leave & Attendance" => enabled.Contains(ErpModules.LeaveAttendance),
            "Payroll" => enabled.Contains(ErpModules.Payroll),
            _ => isAdminOrAbove || true
        };
    }
}

