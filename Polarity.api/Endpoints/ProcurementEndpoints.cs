using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Polarity.api.Security;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.infrastructure.services;

namespace Polarity.api.Endpoints
{
    public static class ProcurementEndpoints
    {
        public static void MapProcurementEndpoints(this IEndpointRouteBuilder app)
        {
            var tenant = app.MapGroup("/tenant/{companyId:int}/procurement");

            // ---- Purchase Requests ----
            tenant.MapGet("/requests", async (int companyId, string? status, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                var q = db.PurchaseRequests.AsNoTracking().Include(x => x.Items).AsQueryable();
                if (!string.IsNullOrWhiteSpace(status)) q = q.Where(x => x.Status == status);
                return Results.Ok(await q.OrderByDescending(x => x.RequestDate).Take(500).ToListAsync());
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.AnyRole);

            tenant.MapPost("/requests", async (
                int companyId, CreatePurchaseRequestDto req, ClaimsPrincipal user, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                var pr = await new ProcurementService(db).CreatePurchaseRequestAsync(req, user.ToActor());
                return Results.Created($"/tenant/{companyId}/procurement/requests/{pr.PurchaseRequestId}", pr);
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.AnyRole);

            tenant.MapPost("/requests/{prId:int}/approve", async (
                int companyId, int prId, ClaimsPrincipal user, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                return Results.Ok(await new ProcurementService(db).UpdatePrStatusAsync(prId, PurchaseRequestStatus.Approved, user.ToActor()));
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);

            tenant.MapPost("/requests/{prId:int}/reject", async (
                int companyId, int prId, ClaimsPrincipal user, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                return Results.Ok(await new ProcurementService(db).UpdatePrStatusAsync(prId, PurchaseRequestStatus.Rejected, user.ToActor()));
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);

            // ---- Purchase Orders ----
            tenant.MapGet("/orders", async (int companyId, string? status, string? search, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                var q = db.PurchaseOrders.AsNoTracking().Include(x => x.Items).AsQueryable();
                if (!string.IsNullOrWhiteSpace(status)) q = q.Where(x => x.Status == status);
                if (!string.IsNullOrWhiteSpace(search))
                {
                    var t = search.Trim();
                    q = q.Where(x => x.PoNumber.Contains(t) || x.SupplierName.Contains(t));
                }
                return Results.Ok(await q.OrderByDescending(x => x.OrderDate).Take(500).ToListAsync());
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);

            tenant.MapGet("/orders/{poId:int}", async (int companyId, int poId, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                var po = await db.PurchaseOrders.AsNoTracking().Include(x => x.Items)
                    .FirstOrDefaultAsync(x => x.PurchaseOrderId == poId);
                if (po == null) return Results.NotFound("Purchase order not found.");

                var receipts = await db.GoodsReceipts.AsNoTracking().Include(x => x.Items)
                    .Where(r => r.PurchaseOrderId == poId)
                    .OrderByDescending(r => r.ReceivedDate)
                    .ToListAsync();

                return Results.Ok(new PurchaseOrderDetailDto { Order = po, Receipts = receipts });
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);

            tenant.MapPost("/orders", async (
                int companyId, CreatePurchaseOrderDto req, ClaimsPrincipal user, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                var po = await new ProcurementService(db).CreatePurchaseOrderAsync(req, user.ToActor());
                return Results.Created($"/tenant/{companyId}/procurement/orders/{po.PurchaseOrderId}", po);
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);

            tenant.MapPost("/orders/{poId:int}/approve", async (
                int companyId, int poId, ClaimsPrincipal user, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                return Results.Ok(await new ProcurementService(db).ApprovePurchaseOrderAsync(poId, user.ToActor()));
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);

            tenant.MapPost("/orders/{poId:int}/cancel", async (
                int companyId, int poId, VoidSaleRequest req, ClaimsPrincipal user, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                return Results.Ok(await new ProcurementService(db).CancelPurchaseOrderAsync(poId, req.Reason, user.ToActor()));
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);

            // ---- Receiving & Purchase History ----
            tenant.MapPost("/orders/{poId:int}/receive", async (
                int companyId, int poId, ReceiveGoodsDto req, ClaimsPrincipal user, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                var (receipt, isDup) = await new ProcurementService(db).ReceiveGoodsAsync(poId, req, user.ToActor());
                return isDup ? Results.Ok(receipt) : Results.Created($"/tenant/{companyId}/procurement/receipts/{receipt.GoodsReceiptId}", receipt);
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);

            tenant.MapGet("/receipts", async (int companyId, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                return Results.Ok(await db.GoodsReceipts.AsNoTracking().Include(x => x.Items)
                    .OrderByDescending(r => r.ReceivedDate).Take(500).ToListAsync());
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.ManagerOrAbove);
        }
    }
}

