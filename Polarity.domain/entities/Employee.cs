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
}

