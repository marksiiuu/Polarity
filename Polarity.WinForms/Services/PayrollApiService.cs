using Polarity.domain.entities;

namespace Polarity.WinForms.Services
{
    public class PayrollApiService : ApiClientBase
    {
        public Task<List<PayrollPeriod>> GetPeriodsAsync() =>
            GetAsync<List<PayrollPeriod>>(Tenant("payroll/periods"));

        public Task<PayrollPeriod> ComputePeriodAsync(DateTime start, DateTime end) =>
            SendAsync<PayrollPeriod>(HttpMethod.Post, Tenant("payroll/periods"),
                new { StartDate = start.Date, EndDate = end.Date });

        public Task<PayrollPeriod> ApprovePeriodAsync(int periodId) =>
            SendAsync<PayrollPeriod>(HttpMethod.Post, Tenant($"payroll/periods/{periodId}/approve"));

        public Task<PayrollPeriod> FinalizePeriodAsync(int periodId) =>
            SendAsync<PayrollPeriod>(HttpMethod.Post, Tenant($"payroll/periods/{periodId}/finalize"));

        public Task<List<AttendanceRecord>> GetAttendanceAsync(DateTime? from = null, DateTime? to = null) =>
            GetAsync<List<AttendanceRecord>>(Tenant("payroll/attendance") + Query(("from", from), ("to", to)));

        public Task<AttendanceRecord> LogAttendanceAsync(AttendanceRecord rec) =>
            SendAsync<AttendanceRecord>(HttpMethod.Post, Tenant("payroll/attendance"), rec);
    }
}

