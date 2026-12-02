using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.AspNetCore.Identity;

namespace Polarity.domain.entities
{
    public class ApplicationUser : IdentityUser
    {
        public int? CompanyId { get; set; }

        public Company? Company { get; set; }

        public string FullName { get; set; } = string.Empty;

        public int? EmployeeId { get; set; }

        public bool MustChangePassword { get; set; }

        public bool IsActive { get; set; } = true;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
