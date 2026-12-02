namespace Polarity.domain.entities
{
    public static class EmploymentStatus
    {
        public const string Active = "Active";
        public const string OnLeave = "On Leave";
        public const string Inactive = "Inactive";
        public const string Terminated = "Terminated";
        public static readonly string[] All = { Active, OnLeave, Inactive, Terminated };
    }

    public class Department
    {
        public int DepartmentId { get; set; }
        public string DepartmentCode { get; set; } = string.Empty;
        public string DepartmentName { get; set; } = string.Empty;
        public string? Description { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }

    public class Employee
    {
        public int EmployeeId { get; set; }
        public string EmployeeCode { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string? ContactNumber { get; set; }
        public string? EmailAddress { get; set; }
        public string? Address { get; set; }

        public int? DepartmentId { get; set; }
        public string? DepartmentName { get; set; }
        public string Position { get; set; } = string.Empty;
        public string EmploymentStatus { get; set; } = entities.EmploymentStatus.Active;
        public DateTime DateHired { get; set; } = DateTime.UtcNow;

        // Salary information (used by Payroll)
        public decimal BasicSalary { get; set; }
        public decimal DefaultAllowance { get; set; }
        public decimal DefaultDeduction { get; set; }

        public bool IsActive { get; set; } = true;
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }

    public class EmploymentHistory
    {
        public int EmploymentHistoryId { get; set; }
        public int EmployeeId { get; set; }
        public DateTime EventDate { get; set; } = DateTime.UtcNow;
        public string EventType { get; set; } = string.Empty; // Hired, Promotion, Transfer, Salary Change, Deactivated, Reactivated
        public string? DepartmentName { get; set; }
        public string? Position { get; set; }
        public decimal? BasicSalary { get; set; }
        public string? Notes { get; set; }
        public string? RecordedBy { get; set; }
    }

    public static class LeaveStatus
    {
        public const string Pending = "Pending";
        public const string Approved = "Approved";
        public const string Rejected = "Rejected";
    }

    public class LeaveRequest
    {
        public int LeaveRequestId { get; set; }
        public int EmployeeId { get; set; }
        public string EmployeeCode { get; set; } = string.Empty;
        public string EmployeeName { get; set; } = string.Empty;
        public string? DepartmentName { get; set; }
        public string LeaveType { get; set; } = "Vacation Leave"; // Vacation Leave, Sick Leave, Emergency Leave, Unpaid Leave
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public decimal DaysCount { get; set; }
        public string Reason { get; set; } = string.Empty;
        public string Status { get; set; } = LeaveStatus.Pending;
        public string? ApprovedBy { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}

