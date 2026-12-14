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
        public Task<List<DeliveryOrder>> GetDeliveriesAsync(string? status = null, string? search = null, string? deliveryType = null) =>
            GetAsync<List<DeliveryOrder>>(Tenant("deliveries") + Query(("status", status), ("search", search), ("deliveryType", deliveryType)));

        public Task<DeliveryDetailDto> GetDeliveryDetailAsync(int deliveryId) =>
            GetAsync<DeliveryDetailDto>(Tenant($"deliveries/{deliveryId}"));

        public Task<DeliveryReceiveResultDto> ReceivePoDeliveryAsync(int deliveryId, ReceiveGoodsDto req) =>
            SendAsync<DeliveryReceiveResultDto>(HttpMethod.Post, Tenant($"deliveries/{deliveryId}/receive-po"), req);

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

        // Users (Master DB)
        public Task<List<UserAccountDto>> GetUsersAsync() =>
            GetAsync<List<UserAccountDto>>("users");

        public Task<List<CompanyOptionDto>> GetCompaniesAsync() =>
            GetAsync<List<CompanyOptionDto>>("users/companies");

        public Task<UserAccountDto> CreateUserAsync(string fullName, string email, string password, string role, int? companyId, string? branch, int? employeeId = null) =>
            SendAsync<UserAccountDto>(HttpMethod.Post, "users",
                new { FullName = fullName, Email = email, Password = password, Role = role, CompanyId = companyId, Branch = branch, EmployeeId = employeeId });

        public Task<List<EmployeeAccountStatusDto>> GetEmployeeAccountsStatusAsync(int? companyId = null) =>
            GetAsync<List<EmployeeAccountStatusDto>>("users/employees-status" + Query(("companyId", companyId)));

        public Task<List<CompanyModulesDto>> GetAllTenantModulesAsync() =>
            GetAsync<List<CompanyModulesDto>>("admin/modules");

        public Task SetTenantModuleAsync(int companyId, string moduleKey, bool isEnabled) =>
            SendAsync(HttpMethod.Put, $"admin/modules/{companyId}", new { ModuleKey = moduleKey, IsEnabled = isEnabled });

        public Task<UserAccountDto> UpdateUserAsync(string userId, string fullName, string role, int? companyId, string? branch, bool isActive) =>
            SendAsync<UserAccountDto>(HttpMethod.Put, $"users/{userId}",
                new { FullName = fullName, Role = role, CompanyId = companyId, Branch = branch, IsActive = isActive });

        public Task ResetPasswordAsync(string userId, string newPassword) =>
            SendAsync(HttpMethod.Post, $"users/{userId}/reset-password", new { NewPassword = newPassword });

        // Audit / Activity Logs
        public Task<List<AuditLog>> GetAuditLogsAsync(int take = 500) =>
            GetAsync<List<AuditLog>>(Tenant("audit-logs") + Query(("take", take)));
    }
}

