using Polarity.domain.contracts;

namespace Polarity.Services
{
    public class TenantOverviewDto
    {
        public int CompanyId { get; set; }
        public string CompanyCode { get; set; } = "";
        public string CompanyName { get; set; } = "";
        public string EnterpriseTier { get; set; } = "";
        public bool IsActive { get; set; }
        public DateTime CreatedAt { get; set; }
        public string ServerName { get; set; } = "";
        public string DatabaseName { get; set; } = "";
        public string CredentialKey { get; set; } = "";
        public string PlanName { get; set; } = "";
        public string SubscriptionStatus { get; set; } = "";
        public decimal MonthlyPrice { get; set; }
        public DateTime? RenewalDate { get; set; }
        public int UserCount { get; set; }
    }

    public class TenantSubscriptionDto
    {
        public int TenantSubscriptionId { get; set; }
        public int CompanyId { get; set; }
        public string CompanyCode { get; set; } = "";
        public string CompanyName { get; set; } = "";
        public string PlanName { get; set; } = "";
        public string BillingCycle { get; set; } = "";
        public decimal MonthlyPrice { get; set; }
        public string Status { get; set; } = "";
        public DateTime StartDate { get; set; }
        public DateTime RenewalDate { get; set; }
        public int MaxUsers { get; set; }
        public string? Notes { get; set; }
    }

    public class TermsDto
    {
        public string Title { get; set; } = "Terms & Conditions";
        public string Content { get; set; } = "";
        public DateTime UpdatedAt { get; set; }
        public string? UpdatedBy { get; set; }
    }

    public class MasterAdminApiService : ApiClientBase
    {
        public Task<List<TenantOverviewDto>> GetTenantsAsync() =>
            GetAsync<List<TenantOverviewDto>>("admin/tenants");

        public Task CreateTenantAsync(object payload) =>
            SendAsync<object>(HttpMethod.Post, "admin/tenants", payload);

        public Task UpdateTenantAsync(int companyId, string name, string tier, bool isActive) =>
            SendAsync<object>(HttpMethod.Put, $"admin/tenants/{companyId}",
                new { CompanyName = name, EnterpriseTier = tier, IsActive = isActive });

        public Task<List<TenantSubscriptionDto>> GetSubscriptionsAsync() =>
            GetAsync<List<TenantSubscriptionDto>>("admin/subscriptions");

        public Task UpdateSubscriptionAsync(int companyId, string plan, string cycle, decimal price,
            string status, DateTime renewalDate, int maxUsers, string? notes) =>
            SendAsync<object>(HttpMethod.Put, $"admin/subscriptions/{companyId}",
                new
                {
                    PlanName = plan,
                    BillingCycle = cycle,
                    MonthlyPrice = price,
                    Status = status,
                    RenewalDate = renewalDate,
                    MaxUsers = maxUsers,
                    Notes = notes
                });

        public Task<TermsDto> GetTermsAsync() =>
            GetAsync<TermsDto>("admin/terms");

        public Task<TermsDto> SaveTermsAsync(string title, string content) =>
            SendAsync<TermsDto>(HttpMethod.Put, "admin/terms", new { Title = title, Content = content });

        public Task<CloudBackupStatusDto> GetMasterCloudBackupStatusAsync(bool checkConnection = false) =>
            GetAsync<CloudBackupStatusDto>($"admin/backup/cloud-status?checkConnection={checkConnection}");

        public Task<CloudBackupSyncResultDto> SyncMasterToCloudAsync() =>
            SendAsync<CloudBackupSyncResultDto>(HttpMethod.Post, "admin/backup/sync-master", new { });
    }
}

