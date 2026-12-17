namespace Polarity.domain.entities
{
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

