using System;
using System.Collections.Generic;
using System.Text;

namespace Polarity.domain.entities
{
    public class Supplier
    {
        public int SupplierId { get; set; }



        public string SupplierCode { get; set; } = string.Empty;



        public string SupplierName { get; set; } = string.Empty;



        public string? ContactPerson { get; set; }



        public string? ContactNumber { get; set; }



        public string? EmailAddress { get; set; }



        public string? Address { get; set; }



        public bool IsActive { get; set; } = true;

        public bool IsVatRegistered { get; set; } = true;

        public string? TinNumber { get; set; }

        public decimal CreditLimit { get; set; }
        public int PaymentTermsDays { get; set; } = 30;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
