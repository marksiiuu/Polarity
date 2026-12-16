using Polarity.domain.entities;

namespace Polarity.Services
{
    public class HrApiService : ApiClientBase
    {
        public Task<List<Department>> GetDepartmentsAsync() =>
            GetAsync<List<Department>>(Tenant("departments"));

        public Task<Department> CreateDepartmentAsync(Department dept) =>
            SendAsync<Department>(HttpMethod.Post, Tenant("departments"), dept);

        public Task<Department> UpdateDepartmentAsync(int id, Department dept) =>
            SendAsync<Department>(HttpMethod.Put, Tenant($"departments/{id}"), dept);

        public Task<Department> ToggleDepartmentActiveAsync(int id) =>
            SendAsync<Department>(HttpMethod.Put, Tenant($"departments/{id}/toggle-active"));

        public Task<List<Employee>> GetEmployeesAsync(string? search = null, int? departmentId = null, bool activeOnly = false) =>
            GetAsync<List<Employee>>(Tenant("employees") + Query(
                ("search", search), ("departmentId", departmentId), ("activeOnly", activeOnly ? "true" : null)));

        public Task<Employee> CreateEmployeeAsync(Employee emp) =>
            SendAsync<Employee>(HttpMethod.Post, Tenant("employees"), emp);

        public Task<Employee> UpdateEmployeeAsync(int id, Employee emp) =>
            SendAsync<Employee>(HttpMethod.Put, Tenant($"employees/{id}"), emp);

        public Task<Employee> ToggleEmployeeActiveAsync(int id) =>
            SendAsync<Employee>(HttpMethod.Put, Tenant($"employees/{id}/toggle-active"));

        public Task<Employee> TerminateEmployeeAsync(
            int id, string eventType, DateTime separationDate, string reason, string explanation,
            string? approvedBy = null, string? supportingDoc = null) =>
            SendAsync<Employee>(HttpMethod.Post, Tenant($"employees/{id}/terminate"), new
            {
                EventType = eventType,
                SeparationDate = separationDate,
                TerminationReason = reason,
                Explanation = explanation,
                ApprovedBy = approvedBy,
                SupportingDocumentName = supportingDoc
            });

        public Task<List<EmploymentHistory>> GetEmployeeHistoryAsync(int id) =>
            GetAsync<List<EmploymentHistory>>(Tenant($"employees/{id}/history"));

        public Task<CompensationSetting> GetCompensationDefaultsAsync() =>
            GetAsync<CompensationSetting>(Tenant("employees/compensation-defaults"));

        public Task<CompensationSetting> UpdateCompensationDefaultsAsync(CompensationSetting setting) =>
            SendAsync<CompensationSetting>(HttpMethod.Put, Tenant("employees/compensation-defaults"), setting);

        public Task<List<AttendanceRecord>> GetHrAttendanceAsync(DateTime? from = null, DateTime? to = null, int? employeeId = null) =>
            GetAsync<List<AttendanceRecord>>(Tenant("hr/attendance") + Query(
                ("from", from?.ToString("yyyy-MM-dd")),
                ("to", to?.ToString("yyyy-MM-dd")),
                ("employeeId", employeeId)));

        public Task<AttendanceRecord> LogHrAttendanceAsync(AttendanceRecord rec) =>
            SendAsync<AttendanceRecord>(HttpMethod.Post, Tenant("hr/attendance"), rec);

        public Task<List<LeaveRequest>> GetLeaveRequestsAsync(string? status = null, int? employeeId = null) =>
            GetAsync<List<LeaveRequest>>(Tenant("hr/leaves") + Query(
                ("status", status), ("employeeId", employeeId)));

        public Task<LeaveRequest> CreateLeaveRequestAsync(LeaveRequest req) =>
            SendAsync<LeaveRequest>(HttpMethod.Post, Tenant("hr/leaves"), req);

        public Task<LeaveRequest> ApproveLeaveRequestAsync(int leaveId) =>
            SendAsync<LeaveRequest>(HttpMethod.Post, Tenant($"hr/leaves/{leaveId}/approve"));

        public Task<LeaveRequest> RejectLeaveRequestAsync(int leaveId) =>
            SendAsync<LeaveRequest>(HttpMethod.Post, Tenant($"hr/leaves/{leaveId}/reject"));

        public Task<MyAttendanceStatusDto> GetMyAttendanceAsync()
        {
            int offset = (int)TimeZoneInfo.Local.GetUtcOffset(DateTime.UtcNow).TotalMinutes;
            return GetAsync<MyAttendanceStatusDto>(Tenant($"my-attendance?utcOffsetMinutes={offset}"));
        }

        public Task<AttendanceRecord> TimeInAsync()
        {
            int offset = (int)TimeZoneInfo.Local.GetUtcOffset(DateTime.UtcNow).TotalMinutes;
            return SendAsync<AttendanceRecord>(HttpMethod.Post, Tenant($"my-attendance/time-in?utcOffsetMinutes={offset}"));
        }

        public Task<AttendanceRecord> TimeOutAsync()
        {
            int offset = (int)TimeZoneInfo.Local.GetUtcOffset(DateTime.UtcNow).TotalMinutes;
            return SendAsync<AttendanceRecord>(HttpMethod.Post, Tenant($"my-attendance/time-out?utcOffsetMinutes={offset}"));
        }

        public Task<List<LeaveRequest>> GetMyLeavesAsync() =>
            GetAsync<List<LeaveRequest>>(Tenant("my-leaves"));

        public Task<LeaveRequest> SubmitMyLeaveAsync(LeaveRequest req) =>
            SendAsync<LeaveRequest>(HttpMethod.Post, Tenant("my-leaves"), req);
    }

    public class MyAttendanceStatusDto
    {
        public int EmployeeId { get; set; }
        public string EmployeeName { get; set; } = string.Empty;
        public DateTime TodayDate { get; set; }
        public bool HasTimedIn { get; set; }
        public bool HasTimedOut { get; set; }
        public AttendanceRecord? TodayRecord { get; set; }
        public List<AttendanceRecord> Records { get; set; } = new();
    }
}

