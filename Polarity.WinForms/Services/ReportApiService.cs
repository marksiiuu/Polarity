using System.Text.Json;

namespace Polarity.WinForms.Services
{
    public class ReportColumnDto { public string Key { get; set; } = ""; public string Header { get; set; } = ""; }
    public class ReportSummaryCardDto { public string Label { get; set; } = ""; public string Value { get; set; } = ""; }
    public class ReportChartBarDto { public string Label { get; set; } = ""; public decimal Value { get; set; } }

    public class ReportDataDto
    {
        public string Title { get; set; } = "";
        public List<ReportSummaryCardDto> Cards { get; set; } = new();
        public List<ReportChartBarDto> Chart { get; set; } = new();
        public List<ReportColumnDto> Columns { get; set; } = new();
        public List<Dictionary<string, string>> Rows { get; set; } = new();
    }

    public class ReportApiService : ApiClientBase
    {
        public Task<ReportDataDto> GetReportAsync(string type, DateTime fromLocal, DateTime toLocal, string? search) =>
            GetAsync<ReportDataDto>(Tenant($"reports/{type}") + Query(
                ("from", fromLocal.Date.ToUniversalTime()),
                ("to", toLocal.Date.AddDays(1).ToUniversalTime()),
                ("search", search)));

        public Task<JsonElement> ExportBackupAsync() =>
            GetAsync<JsonElement>(Tenant("backup/export"));
    }
}

