namespace Polarity.domain.entities
{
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
}

