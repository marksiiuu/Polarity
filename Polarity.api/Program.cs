
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Polarity.infrastructure.data;
using Microsoft.EntityFrameworkCore;
using Polarity.domain.entities;
using Polarity.infrastructure.services;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Polarity.api.Endpoints;
using Polarity.api.Security;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<MasterErpDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("MasterErp")));

builder.Services.AddDbContext<TenantErpDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("TenantErp")));

builder.Services.AddControllers();

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("TenantAccess", policy =>
    {
        policy.RequireAuthenticatedUser();

        policy.RequireAssertion(context =>
        {
            if (context.Resource is not HttpContext httpContext)
                return false;

            var routeCompanyId =
                httpContext.Request.RouteValues["companyId"]?.ToString();

            var userCompanyId =
                context.User.FindFirst("CompanyId")?.Value;

            return int.TryParse(routeCompanyId, out int requestedCompanyId)
                && int.TryParse(userCompanyId, out int assignedCompanyId)
                && requestedCompanyId == assignedCompanyId;
        });
    });

    // Role policies (AnyRole, ManagerOrAbove, AdminOrAbove)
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
        options.DefaultAuthenticateScheme =
            JwtBearerDefaults.AuthenticationScheme;

        options.DefaultChallengeScheme =
            JwtBearerDefaults.AuthenticationScheme;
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
                Encoding.UTF8.GetBytes(
                    builder.Configuration["Jwt:Key"]!))
        };
    });

builder.Services.AddOpenApi();

builder.Services.AddScoped<ITenantDbContextFactory, TenantDbContextFactory>();
builder.Services.AddScoped<ITenantDatabaseResolver, TenantDatabaseResolver>();

var app = builder.Build();

// Create roles if they do not exist
using (var scope = app.Services.CreateScope())
{
    var roleManager = scope.ServiceProvider
        .GetRequiredService<RoleManager<IdentityRole>>();

    string[] roles =
    {
        "Super Admin",
        "Administrator",
        "Manager",
        "Staff"
    };

    foreach (var role in roles)
    {
        if (!await roleManager.RoleExistsAsync(role))
        {
            var result = await roleManager.CreateAsync(
                new IdentityRole(role));

            if (!result.Succeeded)
            {
                throw new Exception(
                    $"Failed to create role {role}: " +
                    string.Join(", ", result.Errors.Select(e => e.Description)));
            }
        }
    }
}

// Optionally apply pending tenant migrations to every active tenant database.
// Enable with "TenantDatabases:AutoMigrate": true in appsettings.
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

// Configure HTTP pipeline
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();

// Translate business-rule violations into ProblemDetails responses.
app.Use(async (context, next) =>
{
    try
    {
        await next();
    }
    catch (BusinessRuleException ex) when (!context.Response.HasStarted)
    {
        context.Response.StatusCode = ex.StatusCode;
        await context.Response.WriteAsJsonAsync(new Microsoft.AspNetCore.Mvc.ProblemDetails
        {
            Status = ex.StatusCode,
            Title = ex.StatusCode switch { 404 => "Not found", 409 => "Conflict", _ => "Validation failed" },
            Detail = ex.Message
        });
    }
    catch (DbUpdateException ex) when (!context.Response.HasStarted &&
        ex.InnerException?.Message.Contains("duplicate key", StringComparison.OrdinalIgnoreCase) == true)
    {
        context.Response.StatusCode = StatusCodes.Status409Conflict;
        await context.Response.WriteAsJsonAsync(new Microsoft.AspNetCore.Mvc.ProblemDetails
        {
            Status = 409,
            Title = "Conflict",
            Detail = "A record with the same unique value (code, barcode or number) already exists."
        });
    }
});

app.MapControllers();

// New modules
app.MapSalesEndpoints();
app.MapCatalogEndpoints();
app.MapProcurementEndpoints();
app.MapFinanceEndpoints();
app.MapHrEndpoints();
app.MapPayrollEndpoints();
app.MapDeliveryEndpoints();
app.MapUserEndpoints();
app.MapReportEndpoints();

// COMPANY
app.MapPost("/companies", async (
    Company company,
    MasterErpDbContext db) =>
{
    db.Companies.Add(company);
    await db.SaveChangesAsync();

    return Results.Created(
        $"/companies/{company.CompanyId}", company);
});

// DEVICES
app.MapPost("/devices", async (
    Device device,
    MasterErpDbContext db) =>
{
    db.Devices.Add(device);
    await db.SaveChangesAsync();

    return Results.Created(
        $"/devices/{device.DeviceId}", device);
});

// COMPANY DATABASES
app.MapPost("/company-databases", async (
    CompanyDatabase companyDatabase,
    MasterErpDbContext db) =>
{
    db.CompanyDatabases.Add(companyDatabase);
    await db.SaveChangesAsync();

    return Results.Created(
        $"/company-databases/{companyDatabase.CompanyDatabaseId}",
        companyDatabase);
});

// TEST TENANT
app.MapGet("/test-tenant/{companyId:int}", async (
    int companyId,
    ITenantDbContextFactory tenantFactory) =>
{
    await using var tenantDb =
        await tenantFactory.CreateAsync(companyId);

    var productCount = await tenantDb.Products.CountAsync();

    return Results.Ok(new
    {
        companyId,
        productCount
    });
})
.RequireAuthorization("TenantAccess");

// ADD PRODUCT
app.MapPost("/tenant/{companyId:int}/products", async (
    int companyId,
    Product product,
    ClaimsPrincipal user,
    ITenantDbContextFactory tenantFactory) =>
{
    await using var tenantDb =
        await tenantFactory.CreateAsync(companyId);

    product.HasImage = false; // maintained by the image endpoints
    if (string.IsNullOrWhiteSpace(product.Barcode))
        product.Barcode = null;

    tenantDb.Products.Add(product);
    await tenantDb.SaveChangesAsync();

    StockLedger.Audit(tenantDb, user.ToActor(), "Product Created", "Product",
        product.ProductId.ToString(), $"{product.ProductCode} • {product.ProductName}");
    await tenantDb.SaveChangesAsync();

    return Results.Created(
        $"/tenant/{companyId}/products/{product.ProductId}",
        product);
})
.RequireAuthorization("TenantAccess");

// GET PRODUCTS
app.MapGet("/tenant/{companyId:int}/products", async (
    int companyId,
    ITenantDbContextFactory tenantFactory) =>
{
    await using var tenantDb =
        await tenantFactory.CreateAsync(companyId);

    var products = await tenantDb.Products
        .AsNoTracking()
        .OrderBy(x => x.ProductId)
        .ToListAsync();

    return Results.Ok(products);
})
.RequireAuthorization("TenantAccess");

// UPDATE PRODUCT
app.MapPut("/tenant/{companyId:int}/products/{productId:int}", async (
    int companyId,
    int productId,
    Product updatedProduct,
    ClaimsPrincipal user,
    ITenantDbContextFactory tenantFactory) =>
{
    await using var tenantDb =
        await tenantFactory.CreateAsync(companyId);

    var product = await tenantDb.Products
        .FirstOrDefaultAsync(x => x.ProductId == productId);

    if (product == null)
        return Results.NotFound("Product not found.");

    product.ProductCode = updatedProduct.ProductCode;
    product.ProductName = updatedProduct.ProductName;
    product.UnitPrice = updatedProduct.UnitPrice;
    product.IsActive = updatedProduct.IsActive;
    product.CategoryId = updatedProduct.CategoryId;
    product.Barcode = string.IsNullOrWhiteSpace(updatedProduct.Barcode)
        ? null : updatedProduct.Barcode.Trim();
    product.CostPrice = updatedProduct.CostPrice;

    StockLedger.Audit(tenantDb, user.ToActor(), "Product Updated", "Product",
        productId.ToString(), $"{product.ProductCode} • {product.ProductName}");

    await tenantDb.SaveChangesAsync();

    return Results.Ok(product);
})
.RequireAuthorization("TenantAccess");

// DEACTIVATE PRODUCT
app.MapPut("/tenant/{companyId:int}/products/{productId:int}/deactivate", async (
    int companyId,
    int productId,
    ITenantDbContextFactory tenantFactory) =>
{
    await using var tenantDb =
        await tenantFactory.CreateAsync(companyId);

    var product = await tenantDb.Products
        .FirstOrDefaultAsync(x => x.ProductId == productId);

    if (product == null)
        return Results.NotFound("Product not found.");

    product.IsActive = false;

    await tenantDb.SaveChangesAsync();

    return Results.Ok(product);
})
.RequireAuthorization("TenantAccess");

// REACTIVATE PRODUCT
app.MapPut("/tenant/{companyId:int}/products/{productId:int}/reactivate", async (
    int companyId,
    int productId,
    ITenantDbContextFactory tenantFactory) =>
{
    await using var tenantDb =
        await tenantFactory.CreateAsync(companyId);

    var product = await tenantDb.Products
        .FirstOrDefaultAsync(x => x.ProductId == productId);

    if (product == null)
        return Results.NotFound("Product not found.");

    product.IsActive = true;

    await tenantDb.SaveChangesAsync();

    return Results.Ok(product);
})
.RequireAuthorization("TenantAccess");

// ADD CUSTOMER
app.MapPost("/tenant/{companyId:int}/customers", async (
    int companyId,
    Customer customer,
    ITenantDbContextFactory tenantFactory) =>
{
    await using var tenantDb =
        await tenantFactory.CreateAsync(companyId);

    tenantDb.Customers.Add(customer);
    await tenantDb.SaveChangesAsync();

    return Results.Created(
        $"/tenant/{companyId}/customers/{customer.CustomerId}",
        customer);
})
.RequireAuthorization("TenantAccess");

// GET CUSTOMERS
app.MapGet("/tenant/{companyId:int}/customers", async (
    int companyId,
    ITenantDbContextFactory tenantFactory) =>
{
    await using var tenantDb =
        await tenantFactory.CreateAsync(companyId);

    var customers = await tenantDb.Customers
        .AsNoTracking()
        .OrderBy(x => x.CustomerId)
        .ToListAsync();

    return Results.Ok(customers);
})
.RequireAuthorization("TenantAccess");

// ADD SUPPLIER
app.MapPost("/tenant/{companyId:int}/suppliers", async (
    int companyId,
    Supplier supplier,
    ITenantDbContextFactory tenantFactory) =>
{
    await using var tenantDb =
        await tenantFactory.CreateAsync(companyId);

    tenantDb.Suppliers.Add(supplier);
    await tenantDb.SaveChangesAsync();

    return Results.Created(
        $"/tenant/{companyId}/suppliers/{supplier.SupplierId}",
        supplier);
})
.RequireAuthorization("TenantAccess");

// GET SUPPLIERS
app.MapGet("/tenant/{companyId:int}/suppliers", async (
    int companyId,
    ITenantDbContextFactory tenantFactory) =>
{
    await using var tenantDb =
        await tenantFactory.CreateAsync(companyId);

    var suppliers = await tenantDb.Suppliers
        .AsNoTracking()
        .OrderBy(x => x.SupplierId)
        .ToListAsync();

    return Results.Ok(suppliers);
})
.RequireAuthorization("TenantAccess");

// ADD INVENTORY
app.MapPost("/tenant/{companyId:int}/inventory", async (
    int companyId,
    Inventory inventory,
    ClaimsPrincipal user,
    ITenantDbContextFactory tenantFactory) =>
{
    await using var tenantDb =
        await tenantFactory.CreateAsync(companyId);

    if (inventory.QuantityOnHand < 0 || inventory.ReorderLevel < 0)
        return Results.BadRequest("Stock values cannot be negative.");

    tenantDb.Inventories.Add(inventory);

    if (inventory.QuantityOnHand != 0)
    {
        tenantDb.StockMovements.Add(new StockMovement
        {
            ProductId = inventory.ProductId,
            MovementType = StockMovementTypes.InitialStock,
            Quantity = inventory.QuantityOnHand,
            QuantityAfter = inventory.QuantityOnHand,
            PerformedByUserId = user.ToActor().UserId,
            PerformedBy = user.ToActor().Name
        });
    }

    await tenantDb.SaveChangesAsync();

    return Results.Created(
        $"/tenant/{companyId}/inventory/{inventory.InventoryId}",
        inventory);
})
.RequireAuthorization("TenantAccess");

// GET INVENTORY
app.MapGet("/tenant/{companyId:int}/inventory", async (
    int companyId,
    ITenantDbContextFactory tenantFactory) =>
{
    await using var tenantDb =
        await tenantFactory.CreateAsync(companyId);

    var inventories = await tenantDb.Inventories
        .AsNoTracking()
        .Include(x => x.Product)
        .OrderBy(x => x.InventoryId)
        .ToListAsync();

    return Results.Ok(inventories);
})
.RequireAuthorization("TenantAccess");

// UPDATE INVENTORY
app.MapPut("/tenant/{companyId:int}/inventory/{productId:int}", async (
    int companyId,
    int productId,
    Inventory updatedInventory,
    ClaimsPrincipal user,
    ITenantDbContextFactory tenantFactory) =>
{
    await using var tenantDb =
        await tenantFactory.CreateAsync(companyId);

    var inventory = await tenantDb.Inventories
        .FirstOrDefaultAsync(x => x.ProductId == productId);

    if (inventory == null)
        return Results.NotFound("Inventory record not found.");

    if (updatedInventory.QuantityOnHand < 0 ||
        updatedInventory.ReorderLevel < 0)
    {
        return Results.BadRequest("Stock values cannot be negative.");
    }

    decimal difference = updatedInventory.QuantityOnHand - inventory.QuantityOnHand;

    inventory.QuantityOnHand = updatedInventory.QuantityOnHand;
    inventory.ReorderLevel = updatedInventory.ReorderLevel;
    inventory.LastUpdatedAt = DateTime.UtcNow;

    var actor = user.ToActor();
    if (difference != 0)
    {
        tenantDb.StockMovements.Add(new StockMovement
        {
            ProductId = productId,
            MovementType = StockMovementTypes.Adjustment,
            Quantity = difference,
            QuantityAfter = inventory.QuantityOnHand,
            Notes = "Edited from product form",
            PerformedByUserId = actor.UserId,
            PerformedBy = actor.Name
        });
    }
    StockLedger.Audit(tenantDb, actor, "Inventory Updated", "Inventory", productId.ToString(),
        $"Qty {inventory.QuantityOnHand:0.##} ({difference:+0.##;-0.##;0}), reorder level {inventory.ReorderLevel:0.##}");

    await tenantDb.SaveChangesAsync();

    return Results.Ok(inventory);
})
.RequireAuthorization("TenantAccess");

// LOGIN
app.MapPost("/auth/login", async (
    LoginRequest request,
    UserManager<ApplicationUser> userManager,
    IConfiguration configuration) =>
{
    if (string.IsNullOrWhiteSpace(request.Email) ||
        string.IsNullOrWhiteSpace(request.Password))
    {
        return Results.BadRequest("Email and password are required.");
    }

    var user = await userManager.FindByEmailAsync(request.Email);

    if (user == null || !user.IsActive)
        return Results.Unauthorized();

    bool passwordValid = await userManager.CheckPasswordAsync(
        user, request.Password);

    if (!passwordValid)
        return Results.Unauthorized();

    string? jwtKey = configuration["Jwt:Key"];

    if (string.IsNullOrWhiteSpace(jwtKey))
        return Results.Problem("JWT key is not configured.");

    var roles = await userManager.GetRolesAsync(user);

    var claims = new List<Claim>
    {
        new Claim(ClaimTypes.NameIdentifier, user.Id),
        new Claim(ClaimTypes.Email, user.Email ?? ""),
        new Claim("FullName", user.FullName)
    };

    if (user.CompanyId.HasValue)
    {
        claims.Add(new Claim(
            "CompanyId",
            user.CompanyId.Value.ToString()));
    }

    foreach (var role in roles)
    {
        claims.Add(new Claim(ClaimTypes.Role, role));
    }

    var key = new SymmetricSecurityKey(
        Encoding.UTF8.GetBytes(jwtKey));

    var credentials = new SigningCredentials(
        key,
        SecurityAlgorithms.HmacSha256);

    var expiration = DateTime.UtcNow.AddHours(8);

    var token = new JwtSecurityToken(
        issuer: configuration["Jwt:Issuer"],
        audience: configuration["Jwt:Audience"],
        claims: claims,
        expires: expiration,
        signingCredentials: credentials);

    string tokenString = new JwtSecurityTokenHandler()
        .WriteToken(token);

    return Results.Ok(new
    {
        token = tokenString,
        expiration,
        userId = user.Id,
        fullName = user.FullName,
        email = user.Email,
        companyId = user.CompanyId,
        roles
    });
});

app.Run();

public record LoginRequest(
    string Email,
    string Password);
