using System.Text.Json;
using Polarity.domain.contracts;

namespace Polarity.Services
{
    public class ReportColumnDto { public string Key { get; set; } = ""; public string Header { get; set; } = ""; }
    public class ReportSummaryCardDto { public string Label { get; set; } = ""; public string Value { get; set; } = ""; }
    public class ReportChartBarDto { public string Label { get; set; } = ""; public decimal Value { get; set; } }

    public class ReportExecutiveSummaryDto
    {
        public bool IncludeFinancials { get; set; }
        public decimal Income { get; set; }
        public decimal Expenses { get; set; }
        public decimal Profit { get; set; }
        public decimal ProductsSoldUnits { get; set; }
        public int SalesTransactions { get; set; }
        public int ApprovedProductsCount { get; set; }
        public int ApprovedOrdersCount { get; set; }
        public int PendingApprovalsCount { get; set; }
        public string QuickSummaryText { get; set; } = "";
    }

    public class ReportDataDto
    {
        public string Title { get; set; } = "";
        public List<ReportSummaryCardDto> Cards { get; set; } = new();
        public List<ReportChartBarDto> Chart { get; set; } = new();
        public List<ReportColumnDto> Columns { get; set; } = new();
        public List<Dictionary<string, string>> Rows { get; set; } = new();
        public ReportExecutiveSummaryDto? ExecutiveSummary { get; set; }
        public string? SummarySectionTitle { get; set; }
        public List<string> SummaryLines { get; set; } = new();
    }

    public class ReportApiService : ApiClientBase
    {
        public Task<ReportDataDto> GetReportAsync(string type, DateTime fromLocal, DateTime toLocal, string? search, int? branchId = null) =>
            GetAsync<ReportDataDto>(Tenant($"reports/{type}") + Query(
                ("from", fromLocal.Date.ToUniversalTime()),
                ("to", toLocal.Date.AddDays(1).ToUniversalTime()),
                ("search", search),
                ("branchId", branchId)));

        public Task<JsonElement> ExportBackupAsync() =>
            GetAsync<JsonElement>(Tenant("backup/export"));

        public Task<CloudBackupStatusDto> GetCloudBackupStatusAsync(bool checkConnection = false) =>
            GetAsync<CloudBackupStatusDto>(Tenant($"backup/cloud-status?checkConnection={checkConnection}"));

        public Task<CloudBackupSyncResultDto> SyncToCloudBackupAsync() =>
            SendLongAsync<CloudBackupSyncResultDto>(HttpMethod.Post, Tenant("backup/sync-to-cloud"), new { });

        public Task<CloudBackupSyncResultDto> RestoreFromCloudBackupAsync() =>
            SendLongAsync<CloudBackupSyncResultDto>(HttpMethod.Post, Tenant("backup/restore-from-cloud"), new { });
    }
}

