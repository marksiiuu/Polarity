using System;
using System.Collections.Generic;
using System.Text;

namespace Polarity.domain.entities
{
    public class Company
    {
        public int CompanyId { get; set; }



        public string CompanyCode { get; set; } = string.Empty;



        public string CompanyName { get; set; } = string.Empty;



        public bool IsActive { get; set; } = true;

        public string EnterpriseTier { get; set; } = "Standard";

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        public ICollection<Device> Devices { get; set; } = new List<Device>();
    }
}
