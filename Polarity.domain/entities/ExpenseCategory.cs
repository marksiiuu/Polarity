namespace Polarity.domain.entities
{
    public class ExpenseCategory
    {
        public int ExpenseCategoryId { get; set; }
        public string CategoryName { get; set; } = string.Empty;
        public string CategoryType { get; set; } = "Expense"; // Income or Expense
        public bool IsOperating { get; set; } = true;
        public bool IsSystem { get; set; }
        public string? Description { get; set; }
        public bool IsActive { get; set; } = true;
    }
}

