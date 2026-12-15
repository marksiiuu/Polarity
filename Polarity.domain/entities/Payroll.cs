namespace Polarity.domain.entities
{
    public static class PayrollStatus
    {
        public const string Draft = "Draft";
        public const string Computed = "Computed";
        public const string PendingAdminApproval = "Pending Admin Approval";
        public const string Returned = "Returned";
        public const string Rejected = "Rejected";
        public const string PendingFinanceRelease = "Pending Finance Release";
        public const string Released = "Released";

        // Legacy statuses preserved for existing records
        public const string Approved = "Approved";
        public const string Finalized = "Finalized";
    }

    public class PayrollPeriod
    {
        public int PayrollPeriodId { get; set; }
        public string PeriodCode { get; set; } = string.Empty;
        public string PayFrequency { get; set; } = "Biweekly"; // Biweekly, SemiMonthly, Monthly
        public DateTime StartDate { get; set; }
        public DateTime EndDate { get; set; }
        public string Status { get; set; } = PayrollStatus.Draft;
        public int? BranchId { get; set; }
        public string? BranchName { get; set; }

        public decimal TotalGross { get; set; }
        public decimal TotalEmployeeContributions { get; set; }
        public decimal TotalEmployerContributions { get; set; }
        public decimal TotalWithholdingTax { get; set; }
        public decimal TotalLoanDeductions { get; set; }
        public decimal TotalNet { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public string? ComputedByUserId { get; set; }
        public string? ComputedBy { get; set; }
        public DateTime? SubmittedAt { get; set; }
        public string? SubmittedByUserId { get; set; }
        public string? SubmittedBy { get; set; }

        public DateTime? ApprovedAt { get; set; }
        public string? ApprovedByUserId { get; set; }
        public string? ApprovedBy { get; set; }

        public DateTime? ReturnedAt { get; set; }
        public string? ReturnedBy { get; set; }
        public string? ReturnRemarks { get; set; }

        public DateTime? RejectedAt { get; set; }
        public string? RejectedBy { get; set; }
        public string? RejectionReason { get; set; }

        public DateTime? FinalizedAt { get; set; }
        public string? FinalizedBy { get; set; }
        public DateTime? ReleasedAt { get; set; }
        public string? ReleasedByUserId { get; set; }
        public string? ReleasedBy { get; set; }
        public string? ReleasePaymentMethod { get; set; }
        public string? ReleaseReference { get; set; }
        public string? ReleaseNotes { get; set; }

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

        // Individual statutory & authorized deductions
        public decimal SssEmployee { get; set; }
        public decimal SssEmployer { get; set; }
        public decimal EcEmployer { get; set; }
        public decimal PhilHealthEmployee { get; set; }
        public decimal PhilHealthEmployer { get; set; }
        public decimal PagIbigEmployee { get; set; }
        public decimal PagIbigEmployer { get; set; }
        public decimal WithholdingTax { get; set; }
        public decimal LoanDeductions { get; set; }
        public decimal OtherDeductions { get; set; }
        public decimal TotalEmployeeContributions { get; set; }
        public decimal TotalEmployerContributions { get; set; }

        public decimal Deductions { get; set; }
        public decimal GrossSalary { get; set; }
        public decimal NetSalary { get; set; }
        public string? AppliedRatesSummary { get; set; }
        public string Status { get; set; } = PayrollStatus.Draft;
    }

    /// <summary>Effective-dated Philippine statutory contribution & tax rules (zero hardcoded percentages in service).</summary>
    public class PayrollContributionConfig
    {
        public int PayrollContributionConfigId { get; set; }
        public DateTime EffectiveFrom { get; set; } = DateTime.UtcNow;
        public bool IsActive { get; set; } = true;

        public decimal SssEmployeeRatePercent { get; set; } = 4.5m;
        public decimal SssEmployerRatePercent { get; set; } = 9.5m;
        public decimal SssMinSalaryCredit { get; set; } = 4000m;
        public decimal SssMaxSalaryCredit { get; set; } = 30000m;
        public decimal SssEcMonthlyAmount { get; set; } = 30m;

        public decimal PhilHealthTotalRatePercent { get; set; } = 5.0m;
        public decimal PhilHealthFloor { get; set; } = 10000m;
        public decimal PhilHealthCeiling { get; set; } = 100000m;

        public decimal PagIbigEmployeeRatePercent { get; set; } = 2.0m;
        public decimal PagIbigEmployerRatePercent { get; set; } = 2.0m;
        public decimal PagIbigSalaryCap { get; set; } = 10000m;

        public decimal MonthlyTaxExemptThreshold { get; set; } = 20833.33m;
        public string UpdatedBy { get; set; } = "System";
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public string? Notes { get; set; }
    }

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

