namespace Polarity.domain.entities
{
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
}

