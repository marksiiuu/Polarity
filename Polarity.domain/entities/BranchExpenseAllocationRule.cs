namespace Polarity.domain.entities
{
    /// <summary>Configurable percentage weight for allocating shared / head-office expenses across branches.</summary>
    public class BranchExpenseAllocationRule
    {
        public int BranchExpenseAllocationRuleId { get; set; }
        public int BranchId { get; set; }
        public string BranchName { get; set; } = string.Empty;
        public decimal AllocationPercent { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }
}

