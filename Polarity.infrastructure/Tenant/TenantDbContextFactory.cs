using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Polarity.infrastructure.data;
using System;
using System.Collections.Generic;
using System.Text;

namespace Polarity.infrastructure.services
{
    public class TenantDbContextFactory : ITenantDbContextFactory
    {
        private readonly ITenantDatabaseResolver _resolver;
        private readonly IConfiguration _configuration;

        public TenantDbContextFactory(
            ITenantDatabaseResolver resolver,
            IConfiguration configuration)
        {
            _resolver = resolver;
            _configuration = configuration;
        }

        public static bool IsLocalServer(string? serverName)
        {
            if (string.IsNullOrWhiteSpace(serverName)) return false;
            var s = serverName.Trim();
            return s.StartsWith("(localdb)", StringComparison.OrdinalIgnoreCase)
                || s.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                || s.StartsWith("localhost\\", StringComparison.OrdinalIgnoreCase)
                || s.StartsWith("127.0.0.1", StringComparison.OrdinalIgnoreCase)
                || s == "."
                || s.StartsWith(".\\", StringComparison.OrdinalIgnoreCase);
        }

        public async Task<TenantErpDbContext> CreateAsync(int companyId)
        {
            var databaseInfo = await _resolver.GetDatabaseInfoAsync(companyId);

            string connectionString;
            if (IsLocalServer(databaseInfo.ServerName))
            {
                connectionString =
                    $"Server={databaseInfo.ServerName};" +
                    $"Database={databaseInfo.DatabaseName};" +
                    $"Trusted_Connection=True;" +
                    $"TrustServerCertificate=True;" +
                    $"Encrypt=False;" +
                    $"MultipleActiveResultSets=True;";
            }
            else
            {
                var userId = _configuration[$"TenantCredentials:{databaseInfo.CredentialKey}:UserId"];
                var password = _configuration[$"TenantCredentials:{databaseInfo.CredentialKey}:Password"];

                if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(password))
                {
                    throw new BusinessRuleException(
                        "Database credentials for this tenant environment are not configured on the server.",
                        503);
                }

                connectionString =
                    $"Server={databaseInfo.ServerName};" +
                    $"Database={databaseInfo.DatabaseName};" +
                    $"User Id={userId};" +
                    $"Password={password};" +
                    $"Encrypt=True;" +
                    $"TrustServerCertificate=True;" +
                    $"MultipleActiveResultSets=True;";
            }

            var options = new DbContextOptionsBuilder<TenantErpDbContext>()
                .UseSqlServer(connectionString)
                .Options;

            return new TenantErpDbContext(options);
        }
    }
}
