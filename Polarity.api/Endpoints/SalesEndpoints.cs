using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Polarity.api.Security;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.infrastructure.services;

namespace Polarity.api.Endpoints
{
    /// <summary>POS, sales history, voids, returns and dashboard endpoints.</summary>
    public static class SalesEndpoints
    {
        public static void MapSalesEndpoints(this IEndpointRouteBuilder app)
        {
            var tenant = app.MapGroup("/tenant/{companyId:int}");

            // ---- POS product catalogue (active products with stock) ----
            tenant.MapGet("/pos/products", async (
                int companyId, string? search, int? categoryId,
                ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);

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
                        QuantityOnHand = db.Inventories
                            .Where(i => i.ProductId == p.ProductId)
                            .Sum(i => (decimal?)i.QuantityOnHand) ?? 0
                    };

                if (categoryId.HasValue)
                    q = q.Where(x => x.CategoryId == categoryId);

                if (!string.IsNullOrWhiteSpace(search))
                {
                    var t = search.Trim();
                    q = q.Where(x => x.ProductName.Contains(t) || x.ProductCode.Contains(t) ||
                                     (x.Barcode != null && x.Barcode.Contains(t)));
                }

                return Results.Ok(await q.OrderBy(x => x.ProductName).ToListAsync());
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.AnyRole);

            // ---- Create sale (idempotent on ClientReference) ----
            tenant.MapPost("/sales", async (
                int companyId, CreateSaleRequest request, ClaimsPrincipal user,
                ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                var (sale, isDuplicate) = await new SalesService(db).CreateSaleAsync(request, user.ToActor());

                return isDuplicate
                    ? Results.Ok(sale)
                    : Results.Created($"/tenant/{companyId}/sales/{sale.SaleId}", sale);
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.AnyRole);

            // ---- Sales history ----
            tenant.MapGet("/sales", async (
                int companyId, DateTime? from, DateTime? to, string? status, string? search, int? take,
                ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                var list = await new SalesService(db).ListSalesAsync(
                    from?.ToUniversalTime(), to?.ToUniversalTime(), status, search, take ?? 500);
                return Results.Ok(list);
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.AnyRole);

            tenant.MapGet("/sales/{saleId:int}", async (
                int companyId, int saleId, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                var detail = await new SalesService(db).GetSaleAsync(saleId);
                return detail == null ? Results.NotFound("Sale not found.") : Results.Ok(detail);
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.AnyRole);

            // ---- Void (cancel) a sale: restores stock, reverses income ----
            tenant.MapPost("/sales/{saleId:int}/void", async (
                int companyId, int saleId, VoidSaleRequest request, ClaimsPrincipal user,
                ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                var sale = await new SalesService(db).VoidSaleAsync(saleId, request, user.ToActor());
                return Results.Ok(sale);
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);

            // ---- Return items from a sale ----
            tenant.MapPost("/sales/{saleId:int}/returns", async (
                int companyId, int saleId, CreateReturnRequest request, ClaimsPrincipal user,
                ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                var ret = await new SalesService(db).CreateReturnAsync(saleId, request, user.ToActor());
                return Results.Ok(ret);
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);

            // ---- Dashboard ----
            tenant.MapGet("/dashboard", async (
                int companyId, int? utcOffsetMinutes, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                return Results.Ok(await new DashboardService(db).GetAsync(utcOffsetMinutes ?? 480));
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.AnyRole);
        }
    }
}

