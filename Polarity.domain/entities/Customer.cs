using System;
using System.Collections.Generic;
using System.Text;

using System.ComponentModel.DataAnnotations.Schema;

namespace Polarity.domain.entities
{
    public class Customer
    {
        public int CustomerId { get; set; }
        public string CustomerCode { get; set; } = string.Empty;
        public string CustomerName { get; set; } = string.Empty;
        public string? ContactNumber { get; set; }
        public string? EmailAddress { get; set; }
        public string? Address { get; set; }
        public bool IsActive { get; set; } = true;

        public decimal CreditLimit { get; set; }
        public int PaymentTermsDays { get; set; } = 30;
        public bool CreditHold { get; set; }

        [NotMapped]
        public decimal OpenArBalance { get; set; }

        [NotMapped]
        public decimal OverdueArBalance { get; set; }

        [NotMapped]
        public int OverdueArCount { get; set; }

        [NotMapped]
        public decimal AvailableCredit => CreditLimit > 0m ? Math.Max(0m, CreditLimit - OpenArBalance) : 0m;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
