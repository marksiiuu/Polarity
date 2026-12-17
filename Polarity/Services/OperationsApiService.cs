using Polarity.domain.contracts;
using Polarity.domain.entities;

namespace Polarity.Services
{
    public class UserAccountDto
    {
        public string Id { get; set; } = "";
        public string FullName { get; set; } = "";
        public string Email { get; set; } = "";
        public int? CompanyId { get; set; }
        public string? Branch { get; set; }
        public bool IsActive { get; set; }
        public string[] Roles { get; set; } = Array.Empty<string>();
        public DateTime CreatedAt { get; set; }
        public int? EmployeeId { get; set; }
        public bool MustChangePassword { get; set; }
        public bool CanReleaseFinance { get; set; }
    }

    public class BranchStockRowDto
    {
        public int BranchInventoryId { get; set; }
        public int BranchId { get; set; }
        public string BranchCode { get; set; } = "";
        public string BranchName { get; set; } = "";
        public int ProductId { get; set; }
        public string ProductCode { get; set; } = "";
        public string ProductName { get; set; } = "";
        public decimal QuantityOnHand { get; set; }
        public decimal ReorderLevel { get; set; }
        public decimal AverageCost { get; set; }
        public decimal UnitPrice { get; set; }
        public DateTime LastUpdatedAt { get; set; }
    }

    public class BranchSummaryRowDto
    {
        public int BranchId { get; set; }
        public string BranchCode { get; set; } = "";
        public string BranchName { get; set; } = "";
        public string? ManagerName { get; set; }
        public bool IsHeadOffice { get; set; }
        public bool IsActive { get; set; }
        public int SalesCount { get; set; }
        public decimal SalesTotal { get; set; }
        public int EmployeeCount { get; set; }
        public decimal StockUnits { get; set; }
        public int DeliveryCount { get; set; }
    }

    public class EmployeeAccountStatusDto
    {
        public int EmployeeId { get; set; }
        public string EmployeeCode { get; set; } = "";
        public string FullName { get; set; } = "";
        public string? DepartmentName { get; set; }
        public string Position { get; set; } = "";
        public string? EmailAddress { get; set; }
        public bool HasAccount { get; set; }
        public string? UserId { get; set; }
        public string? AccountEmail { get; set; }
        public string? Role { get; set; }
        public bool AccountIsActive { get; set; }
        public bool MustChangePassword { get; set; }
    }

    public class TenantModuleInfoDto
    {
        public string ModuleKey { get; set; } = "";
        public bool IsCore { get; set; }
        public bool IsEnabled { get; set; }
    }

    public class CompanyModulesDto
    {
        public int CompanyId { get; set; }
        public string CompanyCode { get; set; } = "";
        public string CompanyName { get; set; } = "";
        public string EnterpriseTier { get; set; } = "";
        public List<TenantModuleInfoDto> Modules { get; set; } = new();
    }

    public class CompanyOptionDto
    {
        public int CompanyId { get; set; }
        public string CompanyCode { get; set; } = "";
        public string CompanyName { get; set; } = "";
    }

    public class OperationsApiService : ApiClientBase
    {
        // Deliveries
        public Task<List<DeliveryOrder>> GetDeliveriesAsync(string? status = null, string? search = null, string? deliveryType = null, int? branchId = null) =>
            GetAsync<List<DeliveryOrder>>(Tenant("deliveries") + Query(("status", status), ("search", search), ("deliveryType", deliveryType), ("branchId", branchId)));

        public Task<DeliveryDetailDto> GetDeliveryDetailAsync(int deliveryId) =>
            GetAsync<DeliveryDetailDto>(Tenant($"deliveries/{deliveryId}"));

        public Task<DeliveryReceiveResultDto> ReceivePoDeliveryAsync(int deliveryId, ReceiveGoodsDto req) =>
            SendAsync<DeliveryReceiveResultDto>(HttpMethod.Post, Tenant($"deliveries/{deliveryId}/receive-po"), req);

        public Task<DeliveryOrder> ReceiveBranchTransferAsync(int deliveryId, ReceiveBranchTransferDto req) =>
            SendAsync<DeliveryOrder>(HttpMethod.Post, Tenant($"deliveries/{deliveryId}/receive-transfer"), req);

        public Task<DeliveryOrder> CreateDeliveryAsync(DeliveryOrder order) =>
            SendAsync<DeliveryOrder>(HttpMethod.Post, Tenant("deliveries"), order);

        public Task<DeliveryOrder> UpdateDeliveryStatusAsync(int id, string status, string? proof, string? personnel) =>
            SendAsync<DeliveryOrder>(HttpMethod.Put, Tenant($"deliveries/{id}/status"),
                new { Status = status, ProofOfDelivery = proof, AssignedPersonnel = personnel });

        // Branches
        public Task<List<Branch>> GetBranchesAsync() =>
            GetAsync<List<Branch>>(Tenant("branches"));

        public Task<Branch> CreateBranchAsync(Branch b) =>
            SendAsync<Branch>(HttpMethod.Post, Tenant("branches"), b);

        public Task<Branch> UpdateBranchAsync(int id, Branch b) =>
            SendAsync<Branch>(HttpMethod.Put, Tenant($"branches/{id}"), b);

        public Task<Branch> ToggleBranchActiveAsync(int id) =>
            SendAsync<Branch>(HttpMethod.Put, Tenant($"branches/{id}/toggle-active"), new { });

        public Task DeleteBranchAsync(int id) =>
            SendAsync(HttpMethod.Delete, Tenant($"branches/{id}"));

        public Task<List<BranchStockRowDto>> GetBranchStockAsync(int? branchId = null) =>
            GetAsync<List<BranchStockRowDto>>(Tenant("branches/stock") + Query(("branchId", branchId)));

        public async Task<decimal> GetAvailableSourceStockAsync(int fromBranchId, int productId)
        {
            var res = await GetSourceStockInfoAsync(fromBranchId, productId);
            return res.AvailableQuantity;
        }

        public async Task<BranchAvailableStockDto> GetSourceStockInfoAsync(int fromBranchId, int productId)
        {
            var res = await GetAsync<BranchAvailableStockDto>(Tenant("branches/available-stock") + Query(("fromBranchId", fromBranchId), ("productId", productId)));
            return res ?? new BranchAvailableStockDto { FromBranchId = fromBranchId, ProductId = productId };
        }

        public Task<BranchTransferResponseDto> TransferBranchStockAsync(
            int fromBranchId, int toBranchId, int productId, decimal quantity, string? notes,
            bool viaDelivery = false, string? assignedPersonnel = null, DateTime? scheduledDate = null, int? purchaseRequestId = null) =>
            SendAsync<BranchTransferResponseDto>(HttpMethod.Post, Tenant("branches/transfer-stock"),
                new
                {
                    FromBranchId = fromBranchId,
                    ToBranchId = toBranchId,
                    ProductId = productId,
                    Quantity = quantity,
                    Notes = notes,
                    ViaDelivery = viaDelivery,
                    AssignedPersonnel = assignedPersonnel,
                    ScheduledDate = scheduledDate,
                    PurchaseRequestId = purchaseRequestId
                });

        public Task<SupplyBranchResultDto> SupplyBranchFromSupplierAsync(SupplyBranchFromSupplierDto req) =>
            SendAsync<SupplyBranchResultDto>(HttpMethod.Post, Tenant("branches/supply-from-supplier"), req);

        public class BranchAvailableStockDto
        {
            public int FromBranchId { get; set; }
            public int ProductId { get; set; }
            public decimal AvailableQuantity { get; set; }
            public decimal OnHandQuantity { get; set; }
            public decimal ReservedOutQuantity { get; set; }
            public decimal ReorderLevel { get; set; }
            public decimal UnallocatedWarehouseQuantity { get; set; }
        }

        public class BranchTransferResponseDto
        {
            public bool ViaDelivery { get; set; }
            public int DeliveryOrderId { get; set; }
            public string? DeliveryNumber { get; set; }
            public string? Message { get; set; }
            public string? FromBranch { get; set; }
            public string? ToBranch { get; set; }
            public string? ProductName { get; set; }
            public decimal Quantity { get; set; }
            public decimal SourceAfter { get; set; }
            public decimal DestAfter { get; set; }
        }

        public Task<List<BranchSummaryRowDto>> GetBranchSummaryAsync() =>
            GetAsync<List<BranchSummaryRowDto>>(Tenant("branches/summary"));

        // Users (Master DB)
        public Task<List<UserAccountDto>> GetUsersAsync() =>
            GetAsync<List<UserAccountDto>>("users");

        public Task<List<CompanyOptionDto>> GetCompaniesAsync() =>
            GetAsync<List<CompanyOptionDto>>("users/companies");

        public Task<UserAccountDto> CreateUserAsync(string fullName, string email, string password, string role, int? companyId, string? branch, int? employeeId = null, bool canReleaseFinance = false) =>
            SendAsync<UserAccountDto>(HttpMethod.Post, "users",
                new { FullName = fullName, Email = email, Password = password, Role = role, CompanyId = companyId, Branch = branch, EmployeeId = employeeId, CanReleaseFinance = canReleaseFinance });

        public Task<List<EmployeeAccountStatusDto>> GetEmployeeAccountsStatusAsync(int? companyId = null) =>
            GetAsync<List<EmployeeAccountStatusDto>>("users/employees-status" + Query(("companyId", companyId)));

        public Task<List<CompanyModulesDto>> GetAllTenantModulesAsync() =>
            GetAsync<List<CompanyModulesDto>>("admin/modules");

        public Task SetTenantModuleAsync(int companyId, string moduleKey, bool isEnabled) =>
            SendAsync(HttpMethod.Put, $"admin/modules/{companyId}", new { ModuleKey = moduleKey, IsEnabled = isEnabled });

        public Task<UserAccountDto> UpdateUserAsync(string userId, string fullName, string role, int? companyId, string? branch, bool isActive, bool canReleaseFinance = false) =>
            SendAsync<UserAccountDto>(HttpMethod.Put, $"users/{userId}",
                new { FullName = fullName, Role = role, CompanyId = companyId, Branch = branch, IsActive = isActive, CanReleaseFinance = canReleaseFinance });

        public Task ResetPasswordAsync(string userId, string newPassword) =>
            SendAsync(HttpMethod.Post, $"users/{userId}/reset-password", new { NewPassword = newPassword });

        // Audit / Activity Logs
        public Task<List<AuditLogItemDto>> GetAuditLogsAsync(
            int take = 500,
            DateTime? from = null,
            DateTime? to = null,
            string? user = null,
            string? module = null,
            string? action = null,
            int? branchId = null,
            string? transactionRef = null,
            string? search = null) =>
            GetAsync<List<AuditLogItemDto>>(Tenant("audit-logs") + Query(
                ("take", take),
                ("from", from?.ToUniversalTime()),
                ("to", to?.ToUniversalTime()),
                ("user", user),
                ("module", module),
                ("action", action),
                ("branchId", branchId),
                ("transactionRef", transactionRef),
                ("search", search)));

        public Task<TransactionTimelineDto> GetTransactionTimelineAsync(
            string entityType, string entityId, string? transactionRef = null) =>
            GetAsync<TransactionTimelineDto>(
                Tenant($"audit-logs/entity/{Uri.EscapeDataString(entityType)}/{Uri.EscapeDataString(entityId)}") +
                Query(("transactionRef", transactionRef)));

        // Centralized Approval Workflow
        public Task<List<ApprovalRequestItemDto>> GetApprovalsInboxAsync(
            string? module = null, string? status = null, int? branchId = null, bool overdueOnly = false) =>
            GetAsync<List<ApprovalRequestItemDto>>(Tenant("approvals/inbox") + Query(
                ("module", module),
                ("status", status),
                ("branchId", branchId),
                ("overdueOnly", overdueOnly ? true : (bool?)null)));

        public Task<ApprovalSummaryDto> GetApprovalsSummaryAsync(DateTime? from = null, DateTime? to = null, int? branchId = null) =>
            GetAsync<ApprovalSummaryDto>(Tenant("approvals/summary") + Query(
                ("from", from?.ToUniversalTime()),
                ("to", to?.ToUniversalTime()),
                ("branchId", branchId)));

        public Task<List<ApprovalHistoryItemDto>> GetApprovalHistoryAsync(string entityType, string entityId) =>
            GetAsync<List<ApprovalHistoryItemDto>>(Tenant($"approvals/{Uri.EscapeDataString(entityType)}/{Uri.EscapeDataString(entityId)}/history"));

        public Task DecideApprovalAsync(string entityType, string entityId, string action, string? remarks) =>
            SendAsync<object>(HttpMethod.Post, Tenant($"approvals/{Uri.EscapeDataString(entityType)}/{Uri.EscapeDataString(entityId)}/decide"),
                new ApprovalDecisionRequest { Action = action, Remarks = remarks });

        // Tenant Subscription & Upgrades
        public Task<TenantSubscriptionOverviewDto> GetTenantSubscriptionAsync() =>
            GetAsync<TenantSubscriptionOverviewDto>(Tenant("subscription"));

        public Task<UpgradeSubscriptionResultDto> UpgradeTenantSubscriptionAsync(UpgradeSubscriptionRequest req) =>
            SendAsync<UpgradeSubscriptionResultDto>(HttpMethod.Post, Tenant("subscription/upgrade"), req);

        public Task<UpgradeSubscriptionResultDto> SwitchTenantSubscriptionAsync(UpgradeSubscriptionRequest req) =>
            SendAsync<UpgradeSubscriptionResultDto>(HttpMethod.Post, Tenant("subscription/switch"), req);

        public Task<CancelSubscriptionResultDto> CancelTenantSubscriptionAsync(CancelSubscriptionRequest req) =>
            SendAsync<CancelSubscriptionResultDto>(HttpMethod.Post, Tenant("subscription/cancel"), req);

        public Task<UpgradeSubscriptionResultDto> AddOptionalModuleAsync(AddOptionalModuleRequest req) =>
            SendAsync<UpgradeSubscriptionResultDto>(HttpMethod.Post, Tenant("subscription/add-module"), req);
    }
}

