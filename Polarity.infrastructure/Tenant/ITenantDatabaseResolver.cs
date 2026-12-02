using System;
using System.Collections.Generic;
using System.Text;

namespace Polarity.infrastructure.services
{
    public interface ITenantDatabaseResolver
    {
        Task<TenantDatabaseInfo> GetDatabaseInfoAsync(int companyId);
    }
}
