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
        public bool CompanyIsActive { get; set; }
        public string PlanName { get; set; } = "";
        public string BillingCycle { get; set; } = "";
        public decimal MonthlyPrice { get; set; }
        public string Status { get; set; } = "";
        public DateTime StartDate { get; set; }
        public DateTime RenewalDate { get; set; }
        public int MaxUsers { get; set; }
        public string? Notes { get; set; }
        public string[] EnabledModules { get; set; } = Array.Empty<string>();
        public int EnabledModuleCount { get; set; }
    }

    public class TermsDto
    {
        public string Title { get; set; } = "Terms & Conditions";
        public string Content { get; set; } = "";
        public DateTime UpdatedAt { get; set; }
        public string? UpdatedBy { get; set; }
        public string VersionLabel { get; set; } = "v1";
        public string VersionStamp { get; set; } = "";
        public bool RequiresAcknowledgment { get; set; }
    }

    public class TermsVersionDto
    {
        public int PlatformSettingId { get; set; }
        public string VersionLabel { get; set; } = "v1";
        public string Title { get; set; } = "Terms & Conditions";
        public string Content { get; set; } = "";
        public DateTime UpdatedAt { get; set; }
        public string? UpdatedBy { get; set; }
        public bool IsActive { get; set; }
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
            string status, DateTime renewalDate, int maxUsers, string? notes,
            bool? companyIsActive = null, string[]? enabledModuleKeys = null) =>
            SendAsync<object>(HttpMethod.Put, $"admin/subscriptions/{companyId}",
                new
                {
                    PlanName = plan,
                    BillingCycle = cycle,
                    MonthlyPrice = price,
                    Status = status,
                    RenewalDate = renewalDate,
                    MaxUsers = maxUsers,
                    Notes = notes,
                    CompanyIsActive = companyIsActive,
                    EnabledModuleKeys = enabledModuleKeys
                });

        public Task<TermsDto> GetTermsAsync() =>
            GetAsync<TermsDto>("admin/terms");

        public Task AcknowledgeTermsAsync(string? versionStamp = null) =>
            SendAsync<object>(HttpMethod.Post, "admin/terms/acknowledge", new { VersionStamp = versionStamp });

        public Task<List<TermsVersionDto>> GetTermsVersionsAsync() =>
            GetAsync<List<TermsVersionDto>>("admin/terms/versions");

        public Task<TermsVersionDto> CreateTermsVersionAsync(string title, string content, bool setAsActive) =>
            SendAsync<TermsVersionDto>(HttpMethod.Post, "admin/terms",
                new { Title = title, Content = content, SetAsActive = setAsActive });

        public Task<TermsVersionDto> ActivateTermsVersionAsync(int settingId) =>
            SendAsync<TermsVersionDto>(HttpMethod.Put, $"admin/terms/{settingId}/activate", new { });

        public Task<TermsVersionDto> SaveTermsAsync(string title, string content, int? platformSettingId = null) =>
            SendAsync<TermsVersionDto>(HttpMethod.Put, "admin/terms",
                new { PlatformSettingId = platformSettingId, Title = title, Content = content });

        public Task<CloudBackupStatusDto> GetMasterCloudBackupStatusAsync(bool checkConnection = false) =>
            GetAsync<CloudBackupStatusDto>($"admin/backup/cloud-status?checkConnection={checkConnection}");

        public Task<CloudBackupSyncResultDto> SyncMasterToCloudAsync() =>
            SendLongAsync<CloudBackupSyncResultDto>(HttpMethod.Post, "admin/backup/sync-master", new { });

        public Task<MasterBiDto> GetMasterBiAsync() =>
            GetAsync<MasterBiDto>("admin/bi");

        public Task<List<Polarity.domain.entities.MasterAuditLog>> GetMasterAuditLogsAsync(
            DateTime? from = null, DateTime? to = null, string? search = null, int take = 250) =>
            GetAsync<List<Polarity.domain.entities.MasterAuditLog>>("admin/audit-logs" + Query(
                ("from", from?.ToUniversalTime()),
                ("to", to?.ToUniversalTime()),
                ("search", search),
                ("take", take)));

        public Task<TenantDbHealthDto> TestTenantDbAsync(int companyId) =>
            GetAsync<TenantDbHealthDto>($"test-tenant/{companyId}");
    }

    public class TenantDbHealthDto
    {
        public int CompanyId { get; set; }
        public bool Healthy { get; set; }
        public int ProductCount { get; set; }
        public int BranchCount { get; set; }
        public int SalesCount { get; set; }
    }
}

