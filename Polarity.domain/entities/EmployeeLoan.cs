namespace Polarity.domain.entities
{
    /// <summary>Authorized employee loan or cash advance deducted cleanly across payroll runs.</summary>
    public class EmployeeLoan
    {
        public int EmployeeLoanId { get; set; }
        public string LoanNumber { get; set; } = string.Empty;
        public int EmployeeId { get; set; }
        public string EmployeeName { get; set; } = string.Empty;
        public string LoanType { get; set; } = "Cash Advance"; // Cash Advance, Company Loan, SSS Loan, Pag-IBIG Loan
        public decimal PrincipalAmount { get; set; }
        public decimal RemainingBalance { get; set; }
        public decimal InstallmentAmount { get; set; }
        public string Status { get; set; } = "Active"; // Active, Paid, Cancelled
        public DateTime GrantedDate { get; set; } = DateTime.UtcNow;
        public string? Notes { get; set; }
    }
}

