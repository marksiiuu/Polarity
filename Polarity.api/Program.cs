using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Polarity.api.Middleware;
using Polarity.api.Security;
using Polarity.domain.entities;
using Polarity.infrastructure.data;
using Polarity.infrastructure.DependencyInjection;
using Polarity.infrastructure.services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddControllers();

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(Policies.TenantAccess, policy =>
    {
        policy.RequireAuthenticatedUser();
        policy.RequireAssertion(context =>
        {
            if (context.Resource is not HttpContext httpContext)
                return false;

            var routeCompanyId = httpContext.Request.RouteValues["companyId"]?.ToString();
            var userCompanyId = context.User.FindFirst("CompanyId")?.Value;

            return int.TryParse(routeCompanyId, out int requestedCompanyId)
                && int.TryParse(userCompanyId, out int assignedCompanyId)
                && requestedCompanyId == assignedCompanyId;
        });
    });

    options.AddRolePolicies();
});

builder.Services
    .AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        options.Password.RequiredLength = 8;
        options.Password.RequireDigit = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireNonAlphanumeric = true;
        options.User.RequireUniqueEmail = true;
    })
    .AddEntityFrameworkStores<MasterErpDbContext>()
    .AddDefaultTokenProviders();

builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Key"]!))
        };
    });

builder.Services.AddOpenApi();

var app = builder.Build();

// Seed default roles in a single query
using (var scope = app.Services.CreateScope())
{
    var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
    var existingRoles = await roleManager.Roles.Select(r => r.Name).ToListAsync();
    foreach (var role in Roles.All)
    {
        if (!existingRoles.Contains(role))
        {
            var result = await roleManager.CreateAsync(new IdentityRole(role));
            if (!result.Succeeded)
                throw new Exception($"Failed to create role {role}: " + string.Join(", ", result.Errors.Select(e => e.Description)));
        }
    }

    // Seed per-tenant module configuration (e.g. Tenant B Small Enterprise without Branch Management)
    await scope.ServiceProvider.GetRequiredService<TenantModuleService>().EnsureSeededAsync();
}

// Optionally apply pending tenant migrations when TenantDatabases:AutoMigrate = true
if (app.Configuration.GetValue<bool>("TenantDatabases:AutoMigrate"))
{
    using var scope = app.Services.CreateScope();
    var master = scope.ServiceProvider.GetRequiredService<MasterErpDbContext>();
    var factory = scope.ServiceProvider.GetRequiredService<ITenantDbContextFactory>();
    var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("TenantMigrations");

    var companyIds = await master.CompanyDatabases
        .Where(x => x.IsActive)
        .Select(x => x.CompanyId)
        .Distinct()
        .ToListAsync();

    foreach (var companyId in companyIds)
    {
        try
        {
            await using var tenantDb = await factory.CreateAsync(companyId);
            await tenantDb.Database.MigrateAsync();
            logger.LogInformation("Tenant database for company {CompanyId} is up to date.", companyId);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to migrate tenant database for company {CompanyId}.", companyId);
        }
    }
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<ExceptionHandlingMiddleware>();

app.MapControllers();

app.Run();
