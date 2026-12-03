namespace Polarity.domain.entities
{
    public static class PayrollStatus
    {
        public const string Draft = "Draft";
        public const string Computed = "Computed";
        public const string Approved = "Approved";
        public const string Finalized = "Finalized";
    }

    public class PayrollPeriod
    {
        public int PayrollPeriodId { get; set; }
        public string PeriodCode { get; set; } = string.Empty;
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public string Status { get; set; } = PayrollStatus.Draft;
        public decimal TotalGross { get; set; }
        public decimal TotalNet { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? ApprovedAt { get; set; }
        public string? ApprovedBy { get; set; }
        public DateTime? FinalizedAt { get; set; }
        public string? FinalizedBy { get; set; }
        public List<PayrollRecord> Records { get; set; } = new();
    }

    public class PayrollRecord
    {
        public int PayrollRecordId { get; set; }
        public int PayrollPeriodId { get; set; }
        public int EmployeeId { get; set; }
        public string EmployeeCode { get; set; } = string.Empty;
        public string EmployeeName { get; set; } = string.Empty;
        public string? DepartmentName { get; set; }
        public string Position { get; set; } = string.Empty;

        public decimal DaysWorked { get; set; }
        public decimal OvertimeHours { get; set; }
        public decimal BasicSalary { get; set; }
        public decimal Allowances { get; set; }
        public decimal OvertimePay { get; set; }
        public decimal Deductions { get; set; }
        public decimal GrossSalary { get; set; }
        public decimal NetSalary { get; set; }
        public string Status { get; set; } = PayrollStatus.Draft;
    }

    public class AttendanceRecord
    {
        public int AttendanceRecordId { get; set; }
        public int EmployeeId { get; set; }
        public string EmployeeName { get; set; } = string.Empty;
        public DateTime WorkDate { get; set; }
        public DateTime? TimeIn { get; set; }
        public DateTime? TimeOut { get; set; }
        public decimal HoursWorked { get; set; } = 8m;
        public decimal OvertimeHours { get; set; }
        public string Status { get; set; } = "Present"; // Present, Absent, Leave, Half-Day
        public string? Notes { get; set; }
    }
}

