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

        public static void InvalidateCache(int? companyId = null)
        {
            if (companyId.HasValue)
                _cache.TryRemove(companyId.Value, out _);
            else
                _cache.Clear();
        }

        public async Task<TenantDatabaseInfo> GetDatabaseInfoAsync(int companyId)
        {
            if (_cache.TryGetValue(companyId, out var cached))
                return cached;

            var tenantDatabase = await _masterDb.CompanyDatabases
                .AsNoTracking()
                .Include(x => x.Company)
                .FirstOrDefaultAsync(x => x.CompanyId == companyId && x.IsActive && x.Company != null && x.Company.IsActive);

            if (tenantDatabase == null)
            {
                throw new BusinessRuleException(
                    $"No active tenant database is configured for Company #{companyId}.",
                    404);
            }

            var sub = await _masterDb.TenantSubscriptions
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.CompanyId == companyId);
            if (sub != null && (sub.Status.Equals("Suspended", StringComparison.OrdinalIgnoreCase) ||
                                sub.Status.Equals("Cancelled", StringComparison.OrdinalIgnoreCase)))
            {
                throw new BusinessRuleException(
                    $"Access denied: this company's subscription is '{sub.Status}'. Contact Super Admin.", 403);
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
