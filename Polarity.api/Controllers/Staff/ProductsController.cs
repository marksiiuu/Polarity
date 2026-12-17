using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Polarity.api.Security;
using Polarity.domain.entities;
using Polarity.infrastructure.services;

namespace Polarity.api.Controllers
{
    [ApiController]
    [Route("tenant/{companyId:int}")]
    [Authorize(Policy = Policies.TenantAccess)]
    public class ProductsController : ControllerBase
    {
        private const int MaxImageBytes = 2 * 1024 * 1024;
        private static readonly string[] AllowedImageTypes = { "image/jpeg", "image/png", "image/gif", "image/bmp" };

        private readonly ITenantDbContextFactory _factory;

        public ProductsController(ITenantDbContextFactory factory)
        {
            _factory = factory;
        }

        [HttpGet("products")]
        [Authorize(Policy = Policies.AnyRole)]
        public async Task<IActionResult> GetProducts(int companyId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var products = await db.Products.AsNoTracking().OrderBy(x => x.ProductId).ToListAsync();
            return Ok(products);
        }

        [HttpPost("products")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> CreateProduct(int companyId, [FromBody] Product product)
        {
            if (string.IsNullOrWhiteSpace(product.ProductName))
                throw new BusinessRuleException("Product name is required.");
            if (product.UnitPrice < 0 || product.CostPrice < 0)
                throw new BusinessRuleException("Unit price and cost price cannot be negative.");

            await using var db = await _factory.CreateAsync(companyId);
            var cat = await ReferenceSyncService.ResolveOptionalCategoryAsync(db, product.CategoryId);
            await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
            product.ProductId = 0;
            product.CategoryId = cat?.CategoryId;
            product.HasImage = false;
            product.ProductName = product.ProductName.Trim();
            if (string.IsNullOrWhiteSpace(product.Barcode)) product.Barcode = null;
            product.ProductCode = await CodeGeneratorService.NextCodeAsync(db, "Product", "PRD");

            db.Products.Add(product);
            await db.SaveChangesAsync();

            StockLedger.Audit(db, User.ToActor(), "Product Created", "Product",
                product.ProductId.ToString(), $"{product.ProductCode} • {product.ProductName}");
            await db.SaveChangesAsync();
            await tx.CommitAsync();

            return Created($"/tenant/{companyId}/products/{product.ProductId}", product);
        }

        [HttpPut("products/{productId:int}")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> UpdateProduct(int companyId, int productId, [FromBody] Product updatedProduct)
        {
            if (string.IsNullOrWhiteSpace(updatedProduct.ProductName))
                throw new BusinessRuleException("Product name is required.");
            if (updatedProduct.UnitPrice < 0 || updatedProduct.CostPrice < 0)
                throw new BusinessRuleException("Unit price and cost price cannot be negative.");

            await using var db = await _factory.CreateAsync(companyId);
            var product = await db.Products.FirstOrDefaultAsync(x => x.ProductId == productId);
            if (product == null) return NotFound("Product not found.");

            var cat = await ReferenceSyncService.ResolveOptionalCategoryAsync(db, updatedProduct.CategoryId);
            string oldName = product.ProductName;
            var oldSnap = AuditTrailService.Snapshot(new { product.ProductName, product.UnitPrice, product.CostPrice, product.CategoryId, product.Barcode, product.IsActive });

            await using var tx = await db.Database.BeginTransactionAsync();
            product.ProductName = updatedProduct.ProductName.Trim();
            product.UnitPrice = updatedProduct.UnitPrice;
            product.IsActive = updatedProduct.IsActive;
            product.CategoryId = cat?.CategoryId;
            product.Barcode = string.IsNullOrWhiteSpace(updatedProduct.Barcode) ? null : updatedProduct.Barcode.Trim();
            product.CostPrice = updatedProduct.CostPrice;

            AuditTrailService.Record(db, User.ToActor(), "Product Updated", "Product",
                productId.ToString(), $"{product.ProductCode} • {product.ProductName}",
                module: "Inventory", transactionReference: product.ProductCode,
                oldValues: oldSnap,
                newValues: AuditTrailService.Snapshot(new { product.ProductName, product.UnitPrice, product.CostPrice, product.CategoryId, product.Barcode, product.IsActive }));
            await db.SaveChangesAsync();
            if (!string.Equals(oldName, product.ProductName, StringComparison.Ordinal))
                await ReferenceSyncService.SyncProductNameAsync(db, product);
            await tx.CommitAsync();

            return Ok(product);
        }

        [HttpPut("products/{productId:int}/deactivate")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> DeactivateProduct(int companyId, int productId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var product = await db.Products.FirstOrDefaultAsync(x => x.ProductId == productId);
            if (product == null) return NotFound("Product not found.");

            product.IsActive = false;
            AuditTrailService.Record(db, User.ToActor(), "Product Deactivated", "Product",
                productId.ToString(), $"{product.ProductCode} • {product.ProductName}",
                module: "Inventory", transactionReference: product.ProductCode,
                oldValues: AuditTrailService.Snapshot(new { IsActive = true }),
                newValues: AuditTrailService.Snapshot(new { IsActive = false }));
            await db.SaveChangesAsync();
            return Ok(product);
        }

        [HttpPut("products/{productId:int}/reactivate")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> ReactivateProduct(int companyId, int productId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var product = await db.Products.FirstOrDefaultAsync(x => x.ProductId == productId);
            if (product == null) return NotFound("Product not found.");

            product.IsActive = true;
            AuditTrailService.Record(db, User.ToActor(), "Product Reactivated", "Product",
                productId.ToString(), $"{product.ProductCode} • {product.ProductName}",
                module: "Inventory", transactionReference: product.ProductCode,
                oldValues: AuditTrailService.Snapshot(new { IsActive = false }),
                newValues: AuditTrailService.Snapshot(new { IsActive = true }));
            await db.SaveChangesAsync();
            return Ok(product);
        }

        // ---------------- Categories ----------------
        [HttpGet("categories")]
        [Authorize(Policy = Policies.AnyRole)]
        public async Task<IActionResult> GetCategories(int companyId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await db.ProductCategories.AsNoTracking().OrderBy(c => c.CategoryName).ToListAsync());
        }

        [HttpPost("categories")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> CreateCategory(int companyId, [FromBody] ProductCategory category)
        {
            if (string.IsNullOrWhiteSpace(category.CategoryName))
                throw new BusinessRuleException("Category name is required.");

            await using var db = await _factory.CreateAsync(companyId);
            var name = category.CategoryName.Trim();
            if (await db.ProductCategories.AnyAsync(c => c.CategoryName == name))
                throw BusinessRuleException.Conflict($"Category '{name}' already exists.");

            var entity = new ProductCategory { CategoryName = name, Description = category.Description?.Trim(), IsActive = true };
            db.ProductCategories.Add(entity);
            await db.SaveChangesAsync();
            StockLedger.Audit(db, User.ToActor(), "Category Created", "ProductCategory", entity.CategoryId.ToString(), name);
            await db.SaveChangesAsync();
            return Created($"/tenant/{companyId}/categories/{entity.CategoryId}", entity);
        }

        [HttpPut("categories/{categoryId:int}")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> UpdateCategory(int companyId, int categoryId, [FromBody] ProductCategory update)
        {
            if (string.IsNullOrWhiteSpace(update.CategoryName))
                throw new BusinessRuleException("Category name is required.");

            await using var db = await _factory.CreateAsync(companyId);
            var entity = await db.ProductCategories.FindAsync(categoryId)
                ?? throw BusinessRuleException.NotFound("Category not found.");
            var name = update.CategoryName.Trim();
            if (await db.ProductCategories.AnyAsync(c => c.CategoryName == name && c.CategoryId != categoryId))
                throw BusinessRuleException.Conflict($"Category '{name}' already exists.");

            entity.CategoryName = name;
            entity.Description = update.Description?.Trim();
            entity.IsActive = update.IsActive;
            StockLedger.Audit(db, User.ToActor(), "Category Updated", "ProductCategory", categoryId.ToString(), name);
            await db.SaveChangesAsync();
            return Ok(entity);
        }

        // ---------------- Product Images ----------------
        [HttpGet("products/{productId:int}/image")]
        [Authorize(Policy = Policies.AnyRole)]
        public async Task<IActionResult> GetImage(int companyId, int productId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var img = await db.ProductImages.AsNoTracking().FirstOrDefaultAsync(x => x.ProductId == productId);
            return img == null ? NotFound() : File(img.Data, img.ContentType);
        }

        [HttpPut("products/{productId:int}/image")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> UploadImage(int companyId, int productId)
        {
            var contentType = Request.ContentType?.Split(';')[0].Trim().ToLowerInvariant() ?? "";
            if (!AllowedImageTypes.Contains(contentType))
                throw new BusinessRuleException("Only JPEG, PNG, GIF or BMP images are allowed.");

            using var ms = new MemoryStream();
            await Request.Body.CopyToAsync(ms);
            if (ms.Length == 0) throw new BusinessRuleException("The image is empty.");
            if (ms.Length > MaxImageBytes) throw new BusinessRuleException("Images must be 2 MB or smaller.");

            await using var db = await _factory.CreateAsync(companyId);
            var product = await db.Products.FindAsync(productId)
                ?? throw BusinessRuleException.NotFound("Product not found.");

            var img = await db.ProductImages.FindAsync(productId);
            if (img == null) { img = new ProductImage { ProductId = productId }; db.ProductImages.Add(img); }
            img.ContentType = contentType;
            img.Data = ms.ToArray();
            img.UpdatedAt = DateTime.UtcNow;
            product.HasImage = true;

            StockLedger.Audit(db, User.ToActor(), "Product Image Updated", "Product", productId.ToString(), product.ProductName);
            await db.SaveChangesAsync();
            return NoContent();
        }

        [HttpDelete("products/{productId:int}/image")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> DeleteImage(int companyId, int productId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var product = await db.Products.FindAsync(productId)
                ?? throw BusinessRuleException.NotFound("Product not found.");
            var img = await db.ProductImages.FindAsync(productId);
            if (img != null) db.ProductImages.Remove(img);
            product.HasImage = false;
            StockLedger.Audit(db, User.ToActor(), "Product Image Removed", "Product", productId.ToString(), product.ProductName);
            await db.SaveChangesAsync();
            return NoContent();
        }
    }
}

