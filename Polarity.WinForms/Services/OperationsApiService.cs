using Polarity.domain.entities;

namespace Polarity.WinForms.Services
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
        public Task<List<DeliveryOrder>> GetDeliveriesAsync(string? status = null, string? search = null) =>
            GetAsync<List<DeliveryOrder>>(Tenant("deliveries") + Query(("status", status), ("search", search)));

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

        public Task<UserAccountDto> CreateUserAsync(string fullName, string email, string password, string role, int? companyId, string? branch) =>
            SendAsync<UserAccountDto>(HttpMethod.Post, "users",
                new { FullName = fullName, Email = email, Password = password, Role = role, CompanyId = companyId, Branch = branch });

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

