using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Polarity.infrastructure.data;

namespace Polarity.infrastructure.services
{
    public class TenantDatabaseResolver : ITenantDatabaseResolver
    {
        private static readonly ConcurrentDictionary<int, TenantDatabaseInfo> _cache = new();
        private readonly MasterErpDbContext _masterDb;

        public TenantDatabaseResolver(MasterErpDbContext masterDb)
        {
            _masterDb = masterDb;
        }

        public async Task<TenantDatabaseInfo> GetDatabaseInfoAsync(int companyId)
        {
            if (_cache.TryGetValue(companyId, out var cached))
                return cached;

            var tenantDatabase = await _masterDb.CompanyDatabases
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.CompanyId == companyId && x.IsActive);

            if (tenantDatabase == null)
            {
                throw new InvalidOperationException(
                    $"No active tenant database found for CompanyId {companyId}.");
            }

            var info = new TenantDatabaseInfo
            {
                ServerName = tenantDatabase.ServerName,
                DatabaseName = tenantDatabase.DatabaseName,
                CredentialKey = tenantDatabase.CredentialKey
            };
            _cache[companyId] = info;
            return info;
        }
    }
}
