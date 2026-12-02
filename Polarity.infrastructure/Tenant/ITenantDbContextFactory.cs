using Polarity.infrastructure.data;
using System;
using System.Collections.Generic;
using System.Text;

namespace Polarity.infrastructure.services
{
    public interface ITenantDbContextFactory
    {
        Task<TenantErpDbContext> CreateAsync(int companyId);
    }
}
