namespace Polarity.domain.entities
{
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

