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
}

