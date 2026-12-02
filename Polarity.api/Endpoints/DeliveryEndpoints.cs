using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Polarity.api.Security;
using Polarity.domain.entities;
using Polarity.infrastructure.services;

namespace Polarity.api.Endpoints
{
    public record UpdateDeliveryStatusRequest(string Status, string? ProofOfDelivery, string? AssignedPersonnel);

    public static class DeliveryEndpoints
    {
        public static void MapDeliveryEndpoints(this IEndpointRouteBuilder app)
        {
            var tenant = app.MapGroup("/tenant/{companyId:int}");

            // ---------------- Deliveries ----------------
            tenant.MapGet("/deliveries", async (
                int companyId, string? status, string? search, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                var q = db.DeliveryOrders.AsNoTracking().AsQueryable();
                if (!string.IsNullOrWhiteSpace(status)) q = q.Where(d => d.Status == status);
                if (!string.IsNullOrWhiteSpace(search))
                {
                    var t = search.Trim();
                    q = q.Where(d => d.DeliveryNumber.Contains(t) || d.CustomerName.Contains(t) ||
                                     (d.AssignedPersonnel != null && d.AssignedPersonnel.Contains(t)) ||
                                     (d.SaleNumber != null && d.SaleNumber.Contains(t)));
                }
                return Results.Ok(await q.OrderByDescending(d => d.CreatedAt).Take(500).ToListAsync());
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.AnyRole);

            tenant.MapPost("/deliveries", async (
                int companyId, DeliveryOrder req, ClaimsPrincipal user, ITenantDbContextFactory factory) =>
            {
                if (string.IsNullOrWhiteSpace(req.CustomerName) || string.IsNullOrWhiteSpace(req.DeliveryAddress))
                    throw new BusinessRuleException("Customer name and delivery address are required.");

                await using var db = await factory.CreateAsync(companyId);
                var entity = new DeliveryOrder
                {
                    DeliveryNumber = "TMP-" + Guid.NewGuid().ToString("N")[..18],
                    SaleId = req.SaleId,
                    SaleNumber = req.SaleNumber?.Trim(),
                    CustomerId = req.CustomerId,
                    CustomerName = req.CustomerName.Trim(),
                    ContactNumber = req.ContactNumber?.Trim(),
                    DeliveryAddress = req.DeliveryAddress.Trim(),
                    OrderDetails = req.OrderDetails?.Trim(),
                    AssignedPersonnel = req.AssignedPersonnel?.Trim(),
                    ScheduledDate = req.ScheduledDate.ToUniversalTime(),
                    Status = DeliveryStatus.Pending,
                    Notes = req.Notes?.Trim(),
                    CreatedAt = DateTime.UtcNow
                };

                await using var tx = await db.Database.BeginTransactionAsync();
                db.DeliveryOrders.Add(entity);
                await db.SaveChangesAsync();
                entity.DeliveryNumber = $"DEL-{entity.CreatedAt:yyyyMMdd}-{entity.DeliveryOrderId:D5}";
                StockLedger.Audit(db, user.ToActor(), "Delivery Created", "DeliveryOrder", entity.DeliveryOrderId.ToString(),
                    $"{entity.DeliveryNumber} • {entity.CustomerName}");
                await db.SaveChangesAsync();
                await tx.CommitAsync();
                return Results.Created($"/tenant/{companyId}/deliveries/{entity.DeliveryOrderId}", entity);
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.AnyRole);

            tenant.MapPut("/deliveries/{deliveryId:int}/status", async (
                int companyId, int deliveryId, UpdateDeliveryStatusRequest req, ClaimsPrincipal user, ITenantDbContextFactory factory) =>
            {
                if (!DeliveryStatus.All.Contains(req.Status))
                    throw new BusinessRuleException("Invalid delivery status.");

                await using var db = await factory.CreateAsync(companyId);
                var entity = await db.DeliveryOrders.FindAsync(deliveryId)
                    ?? throw BusinessRuleException.NotFound("Delivery order not found.");

                entity.Status = req.Status;
                if (!string.IsNullOrWhiteSpace(req.AssignedPersonnel))
                    entity.AssignedPersonnel = req.AssignedPersonnel.Trim();
                if (!string.IsNullOrWhiteSpace(req.ProofOfDelivery))
                    entity.ProofOfDelivery = req.ProofOfDelivery.Trim();
                if (req.Status == DeliveryStatus.Delivered)
                    entity.DeliveredDate = DateTime.UtcNow;

                StockLedger.Audit(db, user.ToActor(), $"Delivery {req.Status}", "DeliveryOrder", deliveryId.ToString(),
                    $"{entity.DeliveryNumber} • {entity.CustomerName}");
                await db.SaveChangesAsync();
                return Results.Ok(entity);
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.AnyRole);

            // ---------------- Branches ----------------
            tenant.MapGet("/branches", async (int companyId, ITenantDbContextFactory factory) =>
            {
                await using var db = await factory.CreateAsync(companyId);
                return Results.Ok(await db.Branches.AsNoTracking().OrderBy(b => b.BranchName).ToListAsync());
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.AnyRole);

            tenant.MapPost("/branches", async (
                int companyId, Branch branch, ClaimsPrincipal user, ITenantDbContextFactory factory) =>
            {
                if (string.IsNullOrWhiteSpace(branch.BranchCode) || string.IsNullOrWhiteSpace(branch.BranchName))
                    throw new BusinessRuleException("Branch code and name are required.");

                await using var db = await factory.CreateAsync(companyId);
                var entity = new Branch
                {
                    BranchCode = branch.BranchCode.Trim(),
                    BranchName = branch.BranchName.Trim(),
                    Address = branch.Address?.Trim(),
                    ContactNumber = branch.ContactNumber?.Trim(),
                    IsActive = true
                };
                db.Branches.Add(entity);
                StockLedger.Audit(db, user.ToActor(), "Branch Created", "Branch", entity.BranchCode, entity.BranchName);
                await db.SaveChangesAsync();
                return Results.Created($"/tenant/{companyId}/branches/{entity.BranchId}", entity);
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.AdminOrAbove);

            tenant.MapPut("/branches/{branchId:int}", async (
                int companyId, int branchId, Branch update, ClaimsPrincipal user, ITenantDbContextFactory factory) =>
            {
                if (string.IsNullOrWhiteSpace(update.BranchCode) || string.IsNullOrWhiteSpace(update.BranchName))
                    throw new BusinessRuleException("Branch code and name are required.");

                await using var db = await factory.CreateAsync(companyId);
                var entity = await db.Branches.FindAsync(branchId)
                    ?? throw BusinessRuleException.NotFound("Branch not found.");
                entity.BranchCode = update.BranchCode.Trim();
                entity.BranchName = update.BranchName.Trim();
                entity.Address = update.Address?.Trim();
                entity.ContactNumber = update.ContactNumber?.Trim();
                entity.IsActive = update.IsActive;
                StockLedger.Audit(db, user.ToActor(), "Branch Updated", "Branch", branchId.ToString(), entity.BranchName);
                await db.SaveChangesAsync();
                return Results.Ok(entity);
            })
            .RequireAuthorization(Policies.TenantAccess, Policies.AdminOrAbove);
        }
    }
}

