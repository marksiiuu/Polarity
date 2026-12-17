namespace Polarity.domain.entities
{
    public class CompensationSetting
    {
        public int CompensationSettingId { get; set; }
        public decimal DefaultBasicSalary { get; set; } = 22000m;
        public decimal DefaultAllowance { get; set; } = 2000m;
        public decimal DefaultDeduction { get; set; } = 1000m;
        public decimal CorporateTaxRatePercent { get; set; } = 20m;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}

