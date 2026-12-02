using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Polarity.api.Security;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.infrastructure.services;

namespace Polarity.api.Endpoints
{
    /// <summary>Product categories, product images, stock adjustments and movement history.</summary>
    public static class CatalogEndpoints
    {
        private const int MaxImageBytes = 2 * 1024 * 1024;
        private static readonly string[] AllowedImageTypes = { "image/jpeg", "image/png", "image/gif", "image/bmp" };

        public static void MapCatalogEndpoints(this IEndpointRouteBuilder app)
        {
            var tenant = app.MapGroup("/tenant/{companyId:int}");

            // ---------------- Categories ----------------
            tenant.MapGet("/categories", async (int companyId, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                return Results.Ok(await db.ProductCategories.AsNoTracking()
                    .OrderBy(c => c.CategoryName).ToListAsync());
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.AnyRole);

            tenant.MapPost("/categories", async (
                int companyId, ProductCategory category, ClaimsPrincipal user, ITenantDbContextFactory factory) =>
            {
                if (string.IsNullOrWhiteSpace(category.CategoryName))
                    throw new BusinessRuleException("Category name is required.");

                await using var db = await factory.CreateAsync(companyId);
                var name = category.CategoryName.Trim();
                if (await db.ProductCategories.AnyAsync(c => c.CategoryName == name))
                    throw BusinessRuleException.Conflict($"Category '{name}' already exists.");

                var entity = new ProductCategory
                {
                    CategoryName = name,
                    Description = category.Description?.Trim(),
                    IsActive = true
                };
                db.ProductCategories.Add(entity);
                await db.SaveChangesAsync();
                StockLedger.Audit(db, user.ToActor(), "Category Created", "ProductCategory",
                    entity.CategoryId.ToString(), name);
                await db.SaveChangesAsync();
                return Results.Created($"/tenant/{companyId}/categories/{entity.CategoryId}", entity);
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);

            tenant.MapPut("/categories/{categoryId:int}", async (
                int companyId, int categoryId, ProductCategory update, ClaimsPrincipal user,
                ITenantDbContextFactory factory) =>
            {
                if (string.IsNullOrWhiteSpace(update.CategoryName))
                    throw new BusinessRuleException("Category name is required.");

                await using var db = await factory.CreateAsync(companyId);
                var entity = await db.ProductCategories.FindAsync(categoryId)
                    ?? throw BusinessRuleException.NotFound("Category not found.");
                var name = update.CategoryName.Trim();
                if (await db.ProductCategories.AnyAsync(c => c.CategoryName == name && c.CategoryId != categoryId))
                    throw BusinessRuleException.Conflict($"Category '{name}' already exists.");

                entity.CategoryName = name;
                entity.Description = update.Description?.Trim();
                entity.IsActive = update.IsActive;
                StockLedger.Audit(db, user.ToActor(), "Category Updated", "ProductCategory",
                    categoryId.ToString(), name);
                await db.SaveChangesAsync();
                return Results.Ok(entity);
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);

            // ---------------- Product images ----------------
            tenant.MapGet("/products/{productId:int}/image", async (
                int companyId, int productId, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                var img = await db.ProductImages.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.ProductId == productId);
                return img == null ? Results.NotFound() : Results.File(img.Data, img.ContentType);
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.AnyRole);

            // Body = raw image bytes; Content-Type header = image MIME type.
            tenant.MapPut("/products/{productId:int}/image", async (
                int companyId, int productId, HttpRequest request, ClaimsPrincipal user,
                ITenantDbContextFactory factory) =>
            {
                var contentType = request.ContentType?.Split(';')[0].Trim().ToLowerInvariant() ?? "";
                if (!AllowedImageTypes.Contains(contentType))
                    throw new BusinessRuleException("Only JPEG, PNG, GIF or BMP images are allowed.");

                using var ms = new MemoryStream();
                await request.Body.CopyToAsync(ms);
                if (ms.Length == 0)
                    throw new BusinessRuleException("The image is empty.");
                if (ms.Length > MaxImageBytes)
                    throw new BusinessRuleException("Images must be 2 MB or smaller.");

                await using var db = await factory.CreateAsync(companyId);
                var product = await db.Products.FindAsync(productId)
                    ?? throw BusinessRuleException.NotFound("Product not found.");

                var img = await db.ProductImages.FindAsync(productId);
                if (img == null)
                {
                    img = new ProductImage { ProductId = productId };
                    db.ProductImages.Add(img);
                }
                img.ContentType = contentType;
                img.Data = ms.ToArray();
                img.UpdatedAt = DateTime.UtcNow;
                product.HasImage = true;

                StockLedger.Audit(db, user.ToActor(), "Product Image Updated", "Product",
                    productId.ToString(), product.ProductName);
                await db.SaveChangesAsync();
                return Results.NoContent();
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.AnyRole);

            tenant.MapDelete("/products/{productId:int}/image", async (
                int companyId, int productId, ClaimsPrincipal user, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                var product = await db.Products.FindAsync(productId)
                    ?? throw BusinessRuleException.NotFound("Product not found.");
                var img = await db.ProductImages.FindAsync(productId);
                if (img != null) db.ProductImages.Remove(img);
                product.HasImage = false;
                StockLedger.Audit(db, user.ToActor(), "Product Image Removed", "Product",
                    productId.ToString(), product.ProductName);
                await db.SaveChangesAsync();
                return Results.NoContent();
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.AnyRole);

            // ---------------- Stock adjustments & movements ----------------
            tenant.MapPost("/inventory/{productId:int}/adjust", async (
                int companyId, int productId, StockAdjustmentRequest request, ClaimsPrincipal user,
                ITenantDbContextFactory factory) =>
            {
                if (request.QuantityChange == 0)
                    throw new BusinessRuleException("Adjustment quantity cannot be zero.");
                if (string.IsNullOrWhiteSpace(request.Reason))
                    throw new BusinessRuleException("A reason is required for stock adjustments.");

                await using var db = await factory.CreateAsync(companyId);
                var product = await db.Products.FindAsync(productId)
                    ?? throw BusinessRuleException.NotFound("Product not found.");

                var actor = user.ToActor();
                await using var tx = await db.Database.BeginTransactionAsync();
                var after = await StockLedger.ChangeStockAsync(db, productId, request.QuantityChange,
                    StockMovementTypes.Adjustment, actor, notes: request.Reason.Trim());
                StockLedger.Audit(db, actor, "Stock Adjusted", "Inventory", productId.ToString(),
                    $"{product.ProductName}: {request.QuantityChange:+0.##;-0.##} → {after:0.##}. Reason: {request.Reason.Trim()}");
                await db.SaveChangesAsync();
                await tx.CommitAsync();

                return Results.Ok(new { productId, quantityOnHand = after });
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);

            tenant.MapGet("/inventory/movements", async (
                int companyId, int? productId, int? take, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                var q = db.StockMovements.AsNoTracking().AsQueryable();
                if (productId.HasValue) q = q.Where(m => m.ProductId == productId);

                var list = await (
                    from m in q
                    join p in db.Products on m.ProductId equals p.ProductId
                    orderby m.MovementDate descending
                    select new
                    {
                        m.StockMovementId,
                        m.MovementDate,
                        m.ProductId,
                        p.ProductCode,
                        p.ProductName,
                        m.MovementType,
                        m.Quantity,
                        m.QuantityAfter,
                        m.ReferenceNumber,
                        m.Notes,
                        m.PerformedBy
                    }).Take(Math.Clamp(take ?? 300, 1, 2000)).ToListAsync();

                return Results.Ok(list);
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.AnyRole);
        }
    }
}

