using Polarity.domain.contracts;
using Polarity.domain.entities;

namespace Polarity.Services
{
    public class ContributionConfigBundleDto
    {
        public PayrollContributionConfig Active { get; set; } = new();
        public List<PayrollContributionConfig> History { get; set; } = new();
    }

    public class RemittanceLineDto
    {
        public int PayrollPeriodId { get; set; }
        public string PeriodCode { get; set; } = "";
        public DateTime EndDate { get; set; }
        public string Status { get; set; } = "";
        public int EmployeeId { get; set; }
        public string EmployeeCode { get; set; } = "";
        public string EmployeeName { get; set; } = "";
        public string SssNumber { get; set; } = "";
        public string PhilHealthNumber { get; set; } = "";
        public string PagIbigNumber { get; set; } = "";
        public string TinNumber { get; set; } = "";
        public decimal GrossSalary { get; set; }
        public decimal SssEmployee { get; set; }
        public decimal SssEmployer { get; set; }
        public decimal EcEmployer { get; set; }
        public decimal SssTotal { get; set; }
        public decimal PhilHealthEmployee { get; set; }
        public decimal PhilHealthEmployer { get; set; }
        public decimal PhilHealthTotal { get; set; }
        public decimal PagIbigEmployee { get; set; }
        public decimal PagIbigEmployer { get; set; }
        public decimal PagIbigTotal { get; set; }
        public decimal WithholdingTax { get; set; }
        public decimal LoanDeductions { get; set; }
        public decimal NetSalary { get; set; }
    }

    public class RemittanceReportDto
    {
        public int PeriodCount { get; set; }
        public decimal TotalSssEmployee { get; set; }
        public decimal TotalSssEmployer { get; set; }
        public decimal TotalEcEmployer { get; set; }
        public decimal TotalSssRemittance { get; set; }
        public decimal TotalPhilHealthEmployee { get; set; }
        public decimal TotalPhilHealthEmployer { get; set; }
        public decimal TotalPhilHealthRemittance { get; set; }
        public decimal TotalPagIbigEmployee { get; set; }
        public decimal TotalPagIbigEmployer { get; set; }
        public decimal TotalPagIbigRemittance { get; set; }
        public decimal TotalWithholdingTax { get; set; }
        public List<RemittanceLineDto> Lines { get; set; } = new();
    }

    public class ComputeAllBranchesResultDto
    {
        public List<PayrollPeriod> Periods { get; set; } = new();
        public int Count { get; set; }
        public List<string> Skipped { get; set; } = new();
        public string Message { get; set; } = "";
    }

    public class PayrollApiService : ApiClientBase
    {
        public Task<List<PayrollPeriod>> GetPeriodsAsync(int? branchId = null) =>
            GetAsync<List<PayrollPeriod>>(Tenant("payroll/periods") + Query(("branchId", branchId)));

        public Task<PayrollPeriod> ComputePeriodAsync(DateTime start, DateTime end, string payFrequency = "Biweekly", int? branchId = null) =>
            SendAsync<PayrollPeriod>(HttpMethod.Post, Tenant("payroll/periods"),
                new { StartDate = start.Date, EndDate = end.Date, PayFrequency = payFrequency, BranchId = branchId });

        public Task<ComputeAllBranchesResultDto> ComputeAllBranchPeriodsAsync(DateTime start, DateTime end, string payFrequency = "Biweekly") =>
            SendAsync<ComputeAllBranchesResultDto>(HttpMethod.Post, Tenant("payroll/periods/compute-all-branches"),
                new { StartDate = start.Date, EndDate = end.Date, PayFrequency = payFrequency });

        public Task<PayrollPeriod> SubmitPeriodAsync(int periodId) =>
            SendAsync<PayrollPeriod>(HttpMethod.Post, Tenant($"payroll/periods/{periodId}/submit"));

        public Task<PayrollPeriod> AdminReviewPeriodAsync(int periodId, string action, string? remarks) =>
            SendAsync<PayrollPeriod>(HttpMethod.Post, Tenant($"payroll/periods/{periodId}/admin-review"),
                new { Action = action, Remarks = remarks });

        public Task<PayrollPeriod> ReleasePeriodAsync(int periodId, ReleasePayrollDto req) =>
            SendAsync<PayrollPeriod>(HttpMethod.Post, Tenant($"payroll/periods/{periodId}/release"), req);

        public Task<PayrollPeriod> ApprovePeriodAsync(int periodId) =>
            SendAsync<PayrollPeriod>(HttpMethod.Post, Tenant($"payroll/periods/{periodId}/approve"));

        public Task<PayrollPeriod> FinalizePeriodAsync(int periodId) =>
            SendAsync<PayrollPeriod>(HttpMethod.Post, Tenant($"payroll/periods/{periodId}/finalize"));

        public Task DeleteUnreleasedPeriodAsync(int periodId) =>
            SendAsync(HttpMethod.Delete, Tenant($"payroll/periods/{periodId}"));

        public Task<ContributionConfigBundleDto> GetContributionConfigAsync() =>
            GetAsync<ContributionConfigBundleDto>(Tenant("payroll/contribution-config"));

        public Task<PayrollContributionConfig> SaveContributionConfigAsync(PayrollContributionConfig cfg) =>
            SendAsync<PayrollContributionConfig>(HttpMethod.Put, Tenant("payroll/contribution-config"), cfg);

        public Task<List<EmployeeLoan>> GetLoansAsync(int? employeeId = null, int? branchId = null) =>
            GetAsync<List<EmployeeLoan>>(Tenant("payroll/loans") + Query(("employeeId", employeeId), ("branchId", branchId)));

        public Task<EmployeeLoan> CreateLoanAsync(CreateEmployeeLoanDto req) =>
            SendAsync<EmployeeLoan>(HttpMethod.Post, Tenant("payroll/loans"), req);

        public Task<EmployeeLoan> CancelLoanAsync(int loanId) =>
            SendAsync<EmployeeLoan>(HttpMethod.Put, Tenant($"payroll/loans/{loanId}/cancel"));

        public Task<RemittanceReportDto> GetRemittanceReportAsync(DateTime? from = null, DateTime? to = null, int? branchId = null) =>
            GetAsync<RemittanceReportDto>(Tenant("payroll/remittance-report") + Query(("from", from), ("to", to), ("branchId", branchId)));

        public Task<List<AttendanceRecord>> GetAttendanceAsync(DateTime? from = null, DateTime? to = null, int? branchId = null) =>
            GetAsync<List<AttendanceRecord>>(Tenant("payroll/attendance") + Query(("from", from), ("to", to), ("branchId", branchId)));

        public Task<AttendanceRecord> LogAttendanceAsync(AttendanceRecord rec) =>
            SendAsync<AttendanceRecord>(HttpMethod.Post, Tenant("payroll/attendance"), rec);
    }
}
