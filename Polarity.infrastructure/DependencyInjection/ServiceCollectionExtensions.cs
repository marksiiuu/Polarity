using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Polarity.infrastructure.data;
using Polarity.infrastructure.services;

namespace Polarity.infrastructure.DependencyInjection
{
    public static class ServiceCollectionExtensions
    {
        public static IServiceCollection AddInfrastructure(
            this IServiceCollection services,
            IConfiguration configuration)
        {
            services.AddDbContext<MasterErpDbContext>(options =>
                options.UseSqlServer(configuration.GetConnectionString("MasterErp")));

            services.AddDbContext<TenantErpDbContext>(options =>
                options.UseSqlServer(configuration.GetConnectionString("TenantErp")));

            services.AddScoped<ITenantDbContextFactory, TenantDbContextFactory>();
            services.AddScoped<ITenantDatabaseResolver, TenantDatabaseResolver>();
            services.AddScoped<TenantModuleService>();
            services.AddScoped<CloudBackupService>();
            services.AddScoped<AuditTrailService>();
            services.AddScoped<ApprovalService>();

            return services;
        }
    }
}

