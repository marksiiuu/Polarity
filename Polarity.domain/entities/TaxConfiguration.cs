namespace Polarity.domain.entities
{
    public class TaxConfiguration
    {
        public int TaxConfigurationId { get; set; }
        public string VatRegistrationStatus { get; set; } = VatRegistrationStatuses.VatRegistered;
        public decimal VatRatePercent { get; set; } = 12m;
        public decimal CorporateTaxRatePercent { get; set; } = 20m;
        public bool DefaultIsTaxInclusive { get; set; } = true;
        public string DefaultTaxClassification { get; set; } = TaxClassifications.Vatable;
        public string? TinNumber { get; set; }
        public DateTime EffectiveFrom { get; set; } = DateTime.UtcNow;
        public bool IsActive { get; set; } = true;
        public string UpdatedBy { get; set; } = "System";
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public string? Notes { get; set; }
    }
}

