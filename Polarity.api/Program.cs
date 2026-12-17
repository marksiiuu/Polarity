using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Polarity.api.Middleware;
using Polarity.api.Security;
using Polarity.api.Services;
using Polarity.domain.entities;
using Polarity.infrastructure.data;
using Polarity.infrastructure.DependencyInjection;
using Polarity.infrastructure.services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHostedService<CloudBackupHostedService>();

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
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async ctx =>
            {
                var uid = ctx.Principal?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
                if (string.IsNullOrWhiteSpace(uid))
                {
                    ctx.Fail("Invalid token subject.");
                    return;
                }
                var mdb = ctx.HttpContext.RequestServices.GetRequiredService<MasterErpDbContext>();
                var usr = await mdb.Users.AsNoTracking()
                    .Where(u => u.Id == uid)
                    .Select(u => new { u.IsActive, u.CompanyId })
                    .FirstOrDefaultAsync();
                if (usr == null || !usr.IsActive)
                {
                    ctx.Fail("User account is inactive.");
                    return;
                }
                if (usr.CompanyId.HasValue)
                {
                    var co = await mdb.Companies.AsNoTracking()
                        .Where(c => c.CompanyId == usr.CompanyId.Value)
                        .Select(c => new { c.IsActive })
                        .FirstOrDefaultAsync();
                    var sub = await mdb.TenantSubscriptions.AsNoTracking()
                        .Where(s => s.CompanyId == usr.CompanyId.Value)
                        .Select(s => new { s.Status })
                        .FirstOrDefaultAsync();
                    if (co == null || !co.IsActive ||
                        (sub != null && sub.Status.Equals("Suspended", StringComparison.OrdinalIgnoreCase)))
                    {
                        ctx.Fail("Tenant subscription is inactive or suspended.");
                    }
                    else if (sub != null && sub.Status.Equals("Cancelled", StringComparison.OrdinalIgnoreCase))
                    {
                        bool isAdmin = ctx.Principal?.IsInRole(Roles.Administrator) == true;
                        var reqPath = ctx.HttpContext.Request.Path;
                        bool isSubscriptionPath = reqPath.StartsWithSegments($"/tenant/{usr.CompanyId.Value}/subscription", StringComparison.OrdinalIgnoreCase);
                        bool isPasswordPath = reqPath.StartsWithSegments("/auth/change-password", StringComparison.OrdinalIgnoreCase);
                        if (!isAdmin || (!isSubscriptionPath && !isPasswordPath))
                        {
                            ctx.Fail("Tenant subscription is cancelled. Reactivate a plan in Subscription Plan to restore access.");
                        }
                    }
                }
            }
        };
    });

builder.Services.AddOpenApi();

var app = builder.Build();

// Seed default roles & tenant modules in background so Kestrel starts listening immediately
_ = Task.Run(async () =>
{
    try
    {
        using var scope = app.Services.CreateScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var existingRoles = await roleManager.Roles.Select(r => r.Name).ToListAsync();
        foreach (var role in Roles.All)
        {
            if (!existingRoles.Contains(role))
            {
                await roleManager.CreateAsync(new IdentityRole(role));
            }
        }

        await scope.ServiceProvider.GetRequiredService<TenantModuleService>().EnsureSeededAsync();
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning(ex, "Background startup seeding skipped or failed.");
    }
});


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

app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();
