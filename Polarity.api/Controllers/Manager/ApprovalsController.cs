using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Polarity.api.Security;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.infrastructure.services;

namespace Polarity.api.Controllers
{
    [ApiController]
    [Route("tenant/{companyId:int}/approvals")]
    [Authorize(Policy = Policies.TenantAccess)]
    [Authorize(Policy = Policies.ManagerOrAbove)]
    public class ApprovalsController : ControllerBase
    {
        private readonly ITenantDbContextFactory _factory;
        private readonly TenantModuleService _moduleService;
        private readonly ApprovalService _approvals;

        public ApprovalsController(
            ITenantDbContextFactory factory,
            TenantModuleService moduleService,
            ApprovalService approvals)
        {
            _factory = factory;
            _moduleService = moduleService;
            _approvals = approvals;
        }

        [HttpGet("inbox")]
        public async Task<IActionResult> GetInbox(
            int companyId,
            [FromQuery] string? module,
            [FromQuery] string? status,
            [FromQuery] int? branchId,
            [FromQuery] bool overdueOnly = false)
        {
            var enabled = await _moduleService.GetEnabledModulesAsync(companyId);
            bool isAdminOrAbove = User.IsInRole(Roles.Administrator) || User.IsInRole(Roles.SuperAdmin);
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await _approvals.GetInboxAsync(db, enabled, isAdminOrAbove, module, status, branchId, overdueOnly));
        }

        [HttpGet("summary")]
        public async Task<IActionResult> GetSummary(
            int companyId, [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int? branchId)
        {
            var enabled = await _moduleService.GetEnabledModulesAsync(companyId);
            bool isAdminOrAbove = User.IsInRole(Roles.Administrator) || User.IsInRole(Roles.SuperAdmin);
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await _approvals.GetSummaryAsync(
                db, enabled, isAdminOrAbove,
                from?.ToUniversalTime(), to?.ToUniversalTime(), branchId));
        }

        [HttpGet("{entityType}/{entityId}/history")]
        public async Task<IActionResult> GetHistory(int companyId, string entityType, string entityId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var req = await db.ApprovalRequests.AsNoTracking()
                .Include(r => r.History)
                .FirstOrDefaultAsync(r => r.EntityType == entityType && r.EntityId == entityId);

            if (req != null)
            {
                return Ok(req.History.OrderBy(h => h.Timestamp).Select(h => new ApprovalHistoryItemDto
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
                }));
            }

            return Ok(new List<ApprovalHistoryItemDto>());
        }

        [HttpPost("{entityType}/{entityId}/decide")]
        public async Task<IActionResult> Decide(
            int companyId, string entityType, string entityId, [FromBody] ApprovalDecisionRequest req)
        {
            if (string.IsNullOrWhiteSpace(req.Action))
                throw new BusinessRuleException("Decision action is required (Approve, Reject, or Return).");
            if (!int.TryParse(entityId, out int id))
                throw new BusinessRuleException("Invalid entity identifier.");

            var actor = User.ToActor();
            var act = req.Action.Trim();
            bool isReject = act.Equals("Reject", StringComparison.OrdinalIgnoreCase) ||
                            act.Equals("Rejected", StringComparison.OrdinalIgnoreCase);
            bool isReturn = act.Equals("Return", StringComparison.OrdinalIgnoreCase) ||
                            act.Equals("Returned", StringComparison.OrdinalIgnoreCase) ||
                            act.Equals("Return for Correction", StringComparison.OrdinalIgnoreCase);
            bool isApprove = act.Equals("Approve", StringComparison.OrdinalIgnoreCase) ||
                             act.Equals("Approved", StringComparison.OrdinalIgnoreCase);

            await using var db = await _factory.CreateAsync(companyId);

            switch (entityType)
            {
                case "PurchaseRequest":
                    if (!await _moduleService.IsModuleEnabledAsync(companyId, ErpModules.Procurement))
                        throw new BusinessRuleException("The 'procurement' module is not enabled.", 403);
                    string prTarget = isApprove ? PurchaseRequestStatus.Approved
                        : (isReturn ? PurchaseRequestStatus.Returned
                        : (isReject ? PurchaseRequestStatus.Rejected
                        : throw new BusinessRuleException("Unsupported action for Purchase Request.")));
                    return Ok(await new ProcurementService(db).UpdatePrStatusAsync(id, prTarget, actor, req.Remarks));

                case "PurchaseOrder":
                    if (!await _moduleService.IsModuleEnabledAsync(companyId, ErpModules.Procurement))
                        throw new BusinessRuleException("The 'procurement' module is not enabled.", 403);
                    if (isApprove)
                        return Ok(await new ProcurementService(db).ApprovePurchaseOrderAsync(id, actor, new ApprovePurchaseOrderDto { DelayReason = req.Remarks }));
                    return Ok(await new ProcurementService(db).DecidePurchaseOrderAsync(id, act, req.Remarks, actor));

                case "LeaveRequest":
                    if (!await _moduleService.IsModuleEnabledAsync(companyId, ErpModules.LeaveAttendance))
                        throw new BusinessRuleException("The 'leave_attendance' module is not enabled.", 403);
                    return Ok(await ProcessLeaveDecisionAsync(db, id, act, req.Remarks, actor));

                default:
                    throw new BusinessRuleException($"Direct centralized decision for '{entityType}' should be invoked via its dedicated module workflow or Payroll screen.");
            }
        }

        private async Task<LeaveRequest> ProcessLeaveDecisionAsync(
            Polarity.infrastructure.data.TenantErpDbContext db, int leaveId, string action, string? remarks, Actor actor)
        {
            var entity = await db.LeaveRequests.FindAsync(leaveId)
                ?? throw BusinessRuleException.NotFound("Leave request not found.");
            if (entity.Status != LeaveStatus.Pending && entity.Status != LeaveStatus.Returned)
                throw BusinessRuleException.Conflict($"Leave request is already '{entity.Status}'.");

            bool isApprove = action.Equals("Approve", StringComparison.OrdinalIgnoreCase);
            bool isReturn = action.StartsWith("Return", StringComparison.OrdinalIgnoreCase);
            bool isReject = action.Equals("Reject", StringComparison.OrdinalIgnoreCase);
            if (!isApprove && !isReturn && !isReject)
                throw new BusinessRuleException("Action must be Approve, Reject, or Return.");

            string newStatus = isApprove ? LeaveStatus.Approved : (isReturn ? LeaveStatus.Returned : LeaveStatus.Rejected);

            await using var tx = await db.Database.BeginTransactionAsync();
            await _approvals.RecordDecisionAsync(
                db, "Leave & Attendance", "LeaveRequest", entity.LeaveRequestId.ToString(),
                $"LR-{entity.LeaveRequestId:D4}", $"{entity.EmployeeName} • {entity.LeaveType}",
                action, remarks, actor,
                requireRemarksOnRejectOrReturn: true,
                requestedByNameFallback: entity.EmployeeName,
                submittedAtFallback: entity.SubmittedAt ?? entity.CreatedAt,
                branchId: entity.BranchId);

            entity.Status = newStatus;
            entity.ReviewerRemarks = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim();
            entity.ReviewedAt = DateTime.UtcNow;
            if (isApprove)
            {
                entity.ApprovedBy = actor.Name;
                DateTime start = entity.StartDate.Date;
                DateTime end = entity.EndDate.Date;
                if ((end - start).TotalDays > 365)
                    throw new BusinessRuleException("Leave span cannot exceed 365 days.");

                var existingDates = (await db.AttendanceRecords.AsNoTracking()
                    .Where(a => a.EmployeeId == entity.EmployeeId && a.WorkDate >= start && a.WorkDate <= end)
                    .Select(a => a.WorkDate)
                    .ToListAsync()).ToHashSet();

                for (var d = start; d <= end; d = d.AddDays(1))
                {
                    if (!existingDates.Contains(d))
                    {
                        db.AttendanceRecords.Add(new AttendanceRecord
                        {
                            EmployeeId = entity.EmployeeId,
                            EmployeeName = entity.EmployeeName,
                            WorkDate = d,
                            HoursWorked = 0,
                            OvertimeHours = 0,
                            Status = "On Leave",
                            Notes = $"{entity.LeaveType}: {entity.Reason}"
                        });
                    }
                }
            }

            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return entity;
        }
    }
}

