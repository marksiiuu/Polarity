using System;
using System.Collections.Generic;
using System.Text;

namespace Polarity.infrastructure.services
{
     public class TenantDatabaseInfo
    {
        public string ServerName { get; set; } = string.Empty;



        public string DatabaseName { get; set; } = string.Empty;



        public string CredentialKey { get; set; } = string.Empty;
    }
}
