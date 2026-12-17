using Polarity.domain.entities;

namespace Polarity.domain.contracts
{
    // ---------------- POS ----------------

    public class CreateSaleRequest
    {
        /// <summary>Client-generated GUID. Re-sending the same value returns the original sale.</summary>
        public string ClientReference { get; set; } = string.Empty;

        public int? CustomerId { get; set; }
        public string? CustomerName { get; set; }

        public List<CreateSaleItemRequest> Items { get; set; } = new();

        /// <summary>Whole-order discount in currency.</summary>
        public decimal DiscountAmount { get; set; }

        /// <summary>Tax rate in percent (e.g. 12 for 12% VAT).</summary>
        public decimal TaxRate { get; set; }

        /// <summary>True when item prices already include VAT; tax is extracted instead of added on top.</summary>
        public bool IsTaxInclusive { get; set; }

        /// <summary>VAT classification: VATable, VAT-Exempt, or Zero-Rated.</summary>
        public string TaxClassification { get; set; } = TaxClassifications.Vatable;

        public string PaymentMethod { get; set; } = PaymentMethods.Cash;
        public string? PaymentReference { get; set; }
        public decimal AmountReceived { get; set; }
        public string? Notes { get; set; }
        public int? BranchId { get; set; }
    }

    public class CreateSaleItemRequest
    {
        public int ProductId { get; set; }
        public decimal Quantity { get; set; }
    }

    public class VoidSaleRequest
    {
        public string Reason { get; set; } = string.Empty;
    }

    public class CreateReturnRequest
    {
        public string Reason { get; set; } = string.Empty;
        public List<CreateReturnItemRequest> Items { get; set; } = new();
    }

    public class CreateReturnItemRequest
    {
        public int SaleItemId { get; set; }
        public decimal Quantity { get; set; }

        /// <summary>False for damaged goods that should not return to sellable stock.</summary>
        public bool Restock { get; set; } = true;
    }

    public class SaleSummaryDto
    {
        public int SaleId { get; set; }
        public string SaleNumber { get; set; } = string.Empty;
        public DateTime SaleDate { get; set; }
        public string? CustomerName { get; set; }
        public int ItemCount { get; set; }
        public decimal Total { get; set; }
        public decimal RefundedAmount { get; set; }
        public string PaymentMethod { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string CashierName { get; set; } = string.Empty;
        public string TaxClassification { get; set; } = TaxClassifications.Vatable;
        public decimal TaxAmount { get; set; }
        public bool IsTaxInclusive { get; set; }
    }

    public class SaleDetailDto
    {
        public Sale Sale { get; set; } = new();
        public List<SaleReturn> Returns { get; set; } = new();
    }

    public class PosProductDto
    {
        public int ProductId { get; set; }
        public string ProductCode { get; set; } = string.Empty;
        public string ProductName { get; set; } = string.Empty;
        public string? Barcode { get; set; }
        public int? CategoryId { get; set; }
        public string? CategoryName { get; set; }
        public decimal UnitPrice { get; set; }
        public decimal QuantityOnHand { get; set; }
        public bool HasImage { get; set; }
    }

    // ---------------- Inventory ----------------

    public class StockAdjustmentRequest
    {
        /// <summary>Signed change: positive adds stock, negative removes stock (0 allowed when updating ReorderLevel).</summary>
        public decimal QuantityChange { get; set; }
        public string Reason { get; set; } = string.Empty;
        public int? BranchId { get; set; }
        public decimal? ReorderLevel { get; set; }
    }

    public class ProductThresholdItemDto
    {
        public int ProductId { get; set; }
        public decimal ReorderLevel { get; set; }
    }

    public class BulkThresholdUpdateRequest
    {
        public int? BranchId { get; set; }
        public decimal? ApplyToAllValue { get; set; }
        public bool OnlyWhenZero { get; set; }
        public List<ProductThresholdItemDto> Items { get; set; } = new();
    }

    // ---------------- Dashboard ----------------

    public class DashboardDto
    {
        public decimal TotalSalesToday { get; set; }
        public int TransactionsToday { get; set; }
        public decimal TotalRevenue { get; set; }
        public decimal RevenueThisMonth { get; set; }
        public int TotalSalesCount { get; set; }
        public int TotalProducts { get; set; }
        public int ActiveProducts { get; set; }
        public int LowStockItems { get; set; }
        public decimal InventoryValue { get; set; }

        /// <summary>Null until the corresponding module exists in this tenant.</summary>
        public int? TotalEmployees { get; set; }
        public int? PendingOrders { get; set; }
        public int? PendingDeliveries { get; set; }
        public int? PendingLeaves { get; set; }
        public int? PresentToday { get; set; }
        public decimal? MonthlyExpenses { get; set; }
        public decimal? LatestPayrollTotal { get; set; }
        public int? ActiveBranches { get; set; }
        public int? PendingApprovals { get; set; }
        public int? OverdueApprovals { get; set; }
        public int? ApprovedApprovals { get; set; }
        public decimal? GrossProfitThisMonth { get; set; }
        public decimal? NetProfitThisMonth { get; set; }

        public List<MonthlySalesPoint> MonthlySales { get; set; } = new();
        public List<TopProductPoint> TopProducts { get; set; } = new();
        public List<PaymentMethodPoint> PaymentBreakdown { get; set; } = new();
        public List<SaleSummaryDto> RecentTransactions { get; set; } = new();
        public List<ActivityDto> RecentActivities { get; set; } = new();
        public List<LowStockDto> LowStock { get; set; } = new();
    }

    public class MonthlySalesPoint
    {
        public int Year { get; set; }
        public int Month { get; set; }
        public decimal Total { get; set; }
        public int Count { get; set; }
    }

    public class TopProductPoint
    {
        public string ProductName { get; set; } = string.Empty;
        public decimal Quantity { get; set; }
        public decimal Revenue { get; set; }
    }

    public class PaymentMethodPoint
    {
        public string PaymentMethod { get; set; } = string.Empty;
        public decimal Total { get; set; }
        public int Count { get; set; }
    }

    public class ActivityDto
    {
        public DateTime Timestamp { get; set; }
        public string Action { get; set; } = string.Empty;
        public string? Details { get; set; }
        public string? UserName { get; set; }
    }

    public class LowStockDto
    {
        public int ProductId { get; set; }
        public string ProductCode { get; set; } = string.Empty;
        public string ProductName { get; set; } = string.Empty;
        public decimal QuantityOnHand { get; set; }
        public decimal ReorderLevel { get; set; }
    }

    // ---------------- Audit Trail & Approvals ----------------

    public class AuditLogItemDto
    {
        public long AuditLogId { get; set; }
        public DateTime Timestamp { get; set; }
        public string? UserId { get; set; }
        public string? UserName { get; set; }
        public string Action { get; set; } = string.Empty;
        public string Module { get; set; } = string.Empty;
        public string EntityType { get; set; } = string.Empty;
        public string? EntityId { get; set; }
        public string? TransactionReference { get; set; }
        public string? OldValues { get; set; }
        public string? NewValues { get; set; }
        public string? Reason { get; set; }
        public int? BranchId { get; set; }
        public string? BranchName { get; set; }
        public string? Details { get; set; }
    }

    public class StockMovementTimelineItemDto
    {
        public long StockMovementId { get; set; }
        public DateTime MovementDate { get; set; }
        public string MovementType { get; set; } = string.Empty;
        public int ProductId { get; set; }
        public string ProductName { get; set; } = string.Empty;
        public decimal Quantity { get; set; }
        public decimal QuantityAfter { get; set; }
        public string? ReferenceNumber { get; set; }
        public string? PerformedBy { get; set; }
        public string? Notes { get; set; }
    }

    public class TransactionTimelineDto
    {
        public string EntityType { get; set; } = string.Empty;
        public string EntityId { get; set; } = string.Empty;
        public string? TransactionReference { get; set; }
        public List<AuditLogItemDto> AuditEntries { get; set; } = new();
        public List<ApprovalHistoryItemDto> ApprovalHistory { get; set; } = new();
        public List<StockMovementTimelineItemDto> StockMovements { get; set; } = new();
    }

    public class ApprovalDecisionRequest
    {
        public string Action { get; set; } = "Approve"; // Approve, Reject, Return
        public string? Remarks { get; set; }
    }

    public class ApprovalHistoryItemDto
    {
        public long ApprovalHistoryId { get; set; }
        public int Stage { get; set; }
        public string Action { get; set; } = string.Empty;
        public string ApproverName { get; set; } = string.Empty;
        public string ApproverRole { get; set; } = string.Empty;
        public string PreviousStatus { get; set; } = string.Empty;
        public string NewStatus { get; set; } = string.Empty;
        public string? Remarks { get; set; }
        public DateTime Timestamp { get; set; }
        public decimal DurationHours { get; set; }
    }

    public class ApprovalRequestItemDto
    {
        public int ApprovalRequestId { get; set; }
        public string Module { get; set; } = string.Empty;
        public string EntityType { get; set; } = string.Empty;
        public string EntityId { get; set; } = string.Empty;
        public string TransactionReference { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public int CurrentStage { get; set; }
        public int TotalStages { get; set; }
        public string Status { get; set; } = string.Empty;
        public string CurrentResponsibleRole { get; set; } = string.Empty;
        public string RequestedBy { get; set; } = string.Empty;
        public DateTime SubmittedAt { get; set; }
        public DateTime? DueAt { get; set; }
        public bool IsOverdue { get; set; }
        public decimal PendingHours { get; set; }
        public string? LastActionBy { get; set; }
        public DateTime? LastActionAt { get; set; }
        public string? Remarks { get; set; }
        public int? BranchId { get; set; }
        public List<ApprovalHistoryItemDto> History { get; set; } = new();
    }

    public class ApprovalBreakdownDto
    {
        public string Key { get; set; } = string.Empty;
        public int Total { get; set; }
        public int Approved { get; set; }
        public int Pending { get; set; }
        public int RejectedOrReturned { get; set; }
        public decimal AvgDurationHours { get; set; }
    }

    public class ApprovalSummaryDto
    {
        public int TotalSubmitted { get; set; }
        public int Pending { get; set; }
        public int Approved { get; set; }
        public int Rejected { get; set; }
        public int Returned { get; set; }
        public int Cancelled { get; set; }
        public int OverdueCount { get; set; }
        public decimal AverageApprovalHours { get; set; }
        public List<ApprovalBreakdownDto> ByModule { get; set; } = new();
        public List<ApprovalBreakdownDto> ByApprover { get; set; } = new();
    }

    // ---------------- Master BI ----------------

    public class MasterBiDto
    {
        public int TotalTenants { get; set; }
        public int ActiveTenants { get; set; }
        public int TrialTenants { get; set; }
        public int PastDueTenants { get; set; }
        public int SuspendedOrCancelledTenants { get; set; }
        public decimal MonthlyRecurringRevenue { get; set; }
        public decimal AnnualRunRate { get; set; }
        public int TotalUsers { get; set; }
        public int TotalSeatCapacity { get; set; }
        public decimal SeatUtilizationPercent { get; set; }
        public List<MasterPlanMetricDto> PlanBreakdown { get; set; } = new();
        public List<MasterTenantHealthDto> TenantMetrics { get; set; } = new();
    }

    public class MasterPlanMetricDto
    {
        public string PlanName { get; set; } = string.Empty;
        public int TenantCount { get; set; }
        public decimal Mrr { get; set; }
        public int ActiveUsers { get; set; }
    }

    public class MasterTenantHealthDto
    {
        public int CompanyId { get; set; }
        public string CompanyCode { get; set; } = string.Empty;
        public string CompanyName { get; set; } = string.Empty;
        public string PlanName { get; set; } = string.Empty;
        public string BillingCycle { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public decimal MonthlyPrice { get; set; }
        public int UserCount { get; set; }
        public int MaxUsers { get; set; }
        public int EnabledModuleCount { get; set; }
        public DateTime RenewalDate { get; set; }
        public bool IsActive { get; set; }
    }

    // Tenant Self-Service Subscription & Upgrades
    public class TenantSubscriptionOverviewDto
    {
        public int CompanyId { get; set; }
        public string CompanyCode { get; set; } = string.Empty;
        public string CompanyName { get; set; } = string.Empty;
        public string CurrentPlan { get; set; } = string.Empty;
        public int PlanRank { get; set; }
        public bool IsTopPlan { get; set; }
        public string BillingCycle { get; set; } = "Monthly";
        public string Status { get; set; } = "Active";
        public decimal BasePlanPrice { get; set; }
        public decimal AddOnModulesPrice { get; set; }
        public decimal MonthlyPrice { get; set; }
        public int ActiveUsers { get; set; }
        public int MaxUsers { get; set; }
        public DateTime StartDate { get; set; }
        public DateTime RenewalDate { get; set; }
        public string? Notes { get; set; }
        public decimal ProjectLibreTotalBuildCost { get; set; }
        public decimal ProjectLibreInfraBaseCost { get; set; }
        public List<string> EnabledModules { get; set; } = new();
        public List<PlanUpgradeOptionDto> Plans { get; set; } = new();
        public List<ModulePricingItemDto> ModuleBreakdown { get; set; } = new();
    }

    public class ModulePricingItemDto
    {
        public string ModuleKey { get; set; } = string.Empty;
        public string ModuleName { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string IncludedInPlan { get; set; } = string.Empty;
        public string ProjectLibreTaskName { get; set; } = string.Empty;
        public int ProjectLibreHours { get; set; }
        public decimal ProjectLibreBuildCost { get; set; }
        public decimal MonthlyAddOnPrice { get; set; }
        public bool IsCore { get; set; }
        public bool IsIncludedInCurrentPlan { get; set; }
        public bool IsEnabled { get; set; }
        public bool CanAddOptionalModule { get; set; }
        public string BillingStatus { get; set; } = string.Empty;
    }

    public class AddOptionalModuleRequest
    {
        public string ModuleKey { get; set; } = string.Empty;
        public string? PaymentReference { get; set; }
        public string? Notes { get; set; }
    }

    public class PlanUpgradeOptionDto
    {
        public string PlanName { get; set; } = string.Empty;
        public int Rank { get; set; }
        public decimal MonthlyPrice { get; set; }
        public int DefaultMaxUsers { get; set; }
        public string Description { get; set; } = string.Empty;
        public List<string> IncludedModules { get; set; } = new();
        public List<string> NewlyUnlockedModules { get; set; } = new();
        public List<string> RemovedModulesOnSwitch { get; set; } = new();
        public bool IsCurrentPlan { get; set; }
        public bool CanUpgradeTo { get; set; }
        public bool IsDowngrade { get; set; }
        public bool CanSwitchTo { get; set; }
    }

    public class UpgradeSubscriptionRequest
    {
        public string TargetPlan { get; set; } = string.Empty;
        public string BillingCycle { get; set; } = "Monthly";
        public string? PaymentReference { get; set; }
        public string? Notes { get; set; }
    }

    public class UpgradeSubscriptionResultDto
    {
        public string Message { get; set; } = string.Empty;
        public string PreviousPlan { get; set; } = string.Empty;
        public string NewPlan { get; set; } = string.Empty;
        public string Status { get; set; } = "Active";
        public string BillingCycle { get; set; } = "Monthly";
        public decimal MonthlyPrice { get; set; }
        public int MaxUsers { get; set; }
        public DateTime RenewalDate { get; set; }
        public List<string> EnabledModules { get; set; } = new();
        public List<string> NewlyUnlockedModules { get; set; } = new();
        public List<string> DisabledModules { get; set; } = new();
    }

    public class CancelSubscriptionRequest
    {
        public string Reason { get; set; } = string.Empty;
    }

    public class CancelSubscriptionResultDto
    {
        public string Message { get; set; } = string.Empty;
        public string PreviousPlan { get; set; } = string.Empty;
        public string Status { get; set; } = "Cancelled";
        public DateTime CancelledAt { get; set; }
        public string? Reason { get; set; }
        public List<string> EnabledModules { get; set; } = new();
    }
}

