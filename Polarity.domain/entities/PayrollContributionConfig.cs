namespace Polarity.domain.entities
{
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
}

