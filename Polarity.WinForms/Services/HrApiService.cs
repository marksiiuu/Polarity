using Polarity.domain.entities;

namespace Polarity.WinForms.Services
{
    public class HrApiService : ApiClientBase
    {
        public Task<List<Department>> GetDepartmentsAsync() =>
            GetAsync<List<Department>>(Tenant("departments"));

        public Task<Department> CreateDepartmentAsync(Department dept) =>
            SendAsync<Department>(HttpMethod.Post, Tenant("departments"), dept);

        public Task<Department> UpdateDepartmentAsync(int id, Department dept) =>
            SendAsync<Department>(HttpMethod.Put, Tenant($"departments/{id}"), dept);

        public Task<List<Employee>> GetEmployeesAsync(string? search = null, int? departmentId = null, bool activeOnly = false) =>
            GetAsync<List<Employee>>(Tenant("employees") + Query(
                ("search", search), ("departmentId", departmentId), ("activeOnly", activeOnly ? "true" : null)));

        public Task<Employee> CreateEmployeeAsync(Employee emp) =>
            SendAsync<Employee>(HttpMethod.Post, Tenant("employees"), emp);

        public Task<Employee> UpdateEmployeeAsync(int id, Employee emp) =>
            SendAsync<Employee>(HttpMethod.Put, Tenant($"employees/{id}"), emp);

        public Task<Employee> ToggleEmployeeActiveAsync(int id) =>
            SendAsync<Employee>(HttpMethod.Put, Tenant($"employees/{id}/toggle-active"));

        public Task<List<EmploymentHistory>> GetEmployeeHistoryAsync(int id) =>
            GetAsync<List<EmploymentHistory>>(Tenant($"employees/{id}/history"));
    }
}

