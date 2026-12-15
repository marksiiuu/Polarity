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
        public int? BranchId { get; set; }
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
        public int? BranchId { get; set; }
        public string? BranchName { get; set; }
        public string Position { get; set; } = string.Empty;
        public string EmploymentType { get; set; } = "Regular"; // Regular, Probationary, Contractual, Part-Time
        public string EmploymentStatus { get; set; } = entities.EmploymentStatus.Active;
        public DateTime DateHired { get; set; } = DateTime.UtcNow;
        public string? RecordedBy { get; set; }
        public DateTime? SeparationDate { get; set; }
        public string? TerminationReason { get; set; }

        // Statutory Government IDs (for Payroll Remittance Reports)
        public string? SssNumber { get; set; }
        public string? PhilHealthNumber { get; set; }
        public string? PagIbigNumber { get; set; }
        public string? TinNumber { get; set; }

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
        public string EventType { get; set; } = string.Empty; // Hired, Promotion, Demotion, Department Transfer, Position Change, Salary Adjustment, Resignation, Termination, Deactivated, Reactivated
        public string? PreviousDepartmentName { get; set; }
        public string? DepartmentName { get; set; }
        public string? PreviousPosition { get; set; }
        public string? Position { get; set; }
        public string? PreviousBranchName { get; set; }
        public string? BranchName { get; set; }
        public decimal? PreviousBasicSalary { get; set; }
        public decimal? BasicSalary { get; set; }
        public string? TerminationReason { get; set; }
        public string? Explanation { get; set; }
        public string? Notes { get; set; }
        public string? RecordedBy { get; set; }
        public string? ProcessedBy { get; set; }
        public string? ApprovedBy { get; set; }
        public DateTime? ApprovedAt { get; set; }
        public string? SupportingDocumentName { get; set; }
    }

    public static class LeaveStatus
    {
        public const string Pending = "Pending";
        public const string Approved = "Approved";
        public const string Rejected = "Rejected";
        public const string Returned = "Returned for Correction";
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
        public string? ReviewerRemarks { get; set; }
        public int? BranchId { get; set; }
        public DateTime? SubmittedAt { get; set; }
        public DateTime? DueAt { get; set; }
        public DateTime? ReviewedAt { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}

