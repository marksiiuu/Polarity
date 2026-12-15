using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Polarity.api.Security;
using Polarity.domain.contracts;
using Polarity.infrastructure.services;

namespace Polarity.api.Controllers
{
    [ApiController]
    [Route("tenant/{companyId:int}")]
    [Authorize(Policy = Policies.TenantAccess)]
    [Authorize(Policy = Policies.AnyRole)]
    public class SalesController : ControllerBase
    {
        private readonly ITenantDbContextFactory _factory;

        public SalesController(ITenantDbContextFactory factory)
        {
            _factory = factory;
        }

        [HttpGet("pos/products")]
        public async Task<IActionResult> GetPosProducts(int companyId, [FromQuery] string? search, [FromQuery] int? categoryId, [FromQuery] int? branchId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var q =
                from p in db.Products.AsNoTracking()
                where p.IsActive
                join c in db.ProductCategories.AsNoTracking() on p.CategoryId equals c.CategoryId into cats
                from c in cats.DefaultIfEmpty()
                select new PosProductDto
                {
                    ProductId = p.ProductId,
                    ProductCode = p.ProductCode,
                    ProductName = p.ProductName,
                    Barcode = p.Barcode,
                    CategoryId = p.CategoryId,
                    CategoryName = c != null ? c.CategoryName : null,
                    UnitPrice = p.UnitPrice,
                    HasImage = p.HasImage,
                    QuantityOnHand = branchId.HasValue && db.BranchInventories.Any(bi => bi.ProductId == p.ProductId)
                        ? (db.BranchInventories.Where(bi => bi.BranchId == branchId.Value && bi.ProductId == p.ProductId).Select(bi => (decimal?)bi.QuantityOnHand).FirstOrDefault() ?? 0m)
                        : (db.Inventories.Where(i => i.ProductId == p.ProductId).Sum(i => (decimal?)i.QuantityOnHand) ?? 0m)
                };

            if (categoryId.HasValue) q = q.Where(x => x.CategoryId == categoryId);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var t = search.Trim();
                q = q.Where(x => x.ProductName.Contains(t) || x.ProductCode.Contains(t) || (x.Barcode != null && x.Barcode.Contains(t)));
            }

            return Ok(await q.OrderBy(x => x.ProductName).ToListAsync());
        }

        [HttpGet("pos/tax-config")]
        public async Task<IActionResult> GetPosTaxConfig(int companyId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new FinanceService(db).GetEffectiveTaxConfigurationAsync());
        }

        [HttpPost("sales")]
        public async Task<IActionResult> CreateSale(int companyId, [FromBody] CreateSaleRequest request)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var (sale, isDuplicate) = await new SalesService(db).CreateSaleAsync(request, User.ToActor());
            return isDuplicate ? Ok(sale) : Created($"/tenant/{companyId}/sales/{sale.SaleId}", sale);
        }

        [HttpGet("sales")]
        public async Task<IActionResult> ListSales(
            int companyId, [FromQuery] DateTime? from, [FromQuery] DateTime? to,
            [FromQuery] string? status, [FromQuery] string? search, [FromQuery] int? take, [FromQuery] int? branchId = null)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var list = await new SalesService(db).ListSalesAsync(
                from?.ToUniversalTime(), to?.ToUniversalTime(), status, search, take ?? 500, branchId);
            return Ok(list);
        }

        [HttpGet("sales/{saleId:int}")]
        public async Task<IActionResult> GetSale(int companyId, int saleId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var detail = await new SalesService(db).GetSaleAsync(saleId);
            return detail == null ? NotFound("Sale not found.") : Ok(detail);
        }

        [HttpPost("sales/{saleId:int}/void")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> VoidSale(int companyId, int saleId, [FromBody] VoidSaleRequest request)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var sale = await new SalesService(db).VoidSaleAsync(saleId, request, User.ToActor());
            return Ok(sale);
        }

        [HttpPost("sales/{saleId:int}/returns")]
        [Authorize(Policy = Policies.ManagerOrAbove)]
        public async Task<IActionResult> CreateReturn(int companyId, int saleId, [FromBody] CreateReturnRequest request)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var ret = await new SalesService(db).CreateReturnAsync(saleId, request, User.ToActor());
            return Ok(ret);
        }
    }
}

