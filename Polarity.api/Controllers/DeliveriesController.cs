using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Polarity.api.Security;
using Polarity.domain.entities;
using Polarity.infrastructure.services;

namespace Polarity.api.Controllers
{
    public record UpdateDeliveryStatusRequest(string Status, string? ProofOfDelivery, string? AssignedPersonnel);

    [ApiController]
    [Route("tenant/{companyId:int}/deliveries")]
    [Authorize(Policy = Policies.TenantAccess)]
    [Authorize(Policy = Policies.AnyRole)]
    [RequiresModule(ErpModules.Deliveries)]
    public class DeliveriesController : ControllerBase
    {
        private readonly ITenantDbContextFactory _factory;

        public DeliveriesController(ITenantDbContextFactory factory)
        {
            _factory = factory;
        }

        [HttpGet]
        public async Task<IActionResult> GetDeliveries(int companyId, [FromQuery] string? status, [FromQuery] string? search)
        {
            await using var db = await _factory.CreateAsync(companyId);
            var q = db.DeliveryOrders.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(status)) q = q.Where(d => d.Status == status);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var t = search.Trim();
                q = q.Where(d => d.DeliveryNumber.Contains(t) || d.CustomerName.Contains(t) ||
                                 (d.AssignedPersonnel != null && d.AssignedPersonnel.Contains(t)) ||
                                 (d.SaleNumber != null && d.SaleNumber.Contains(t)));
            }
            return Ok(await q.OrderByDescending(d => d.CreatedAt).Take(500).ToListAsync());
        }

        [HttpPost]
        public async Task<IActionResult> CreateDelivery(int companyId, [FromBody] DeliveryOrder req)
        {
            if (string.IsNullOrWhiteSpace(req.CustomerName) || string.IsNullOrWhiteSpace(req.DeliveryAddress))
                throw new BusinessRuleException("Customer name and delivery address are required.");

            await using var db = await _factory.CreateAsync(companyId);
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
            StockLedger.Audit(db, User.ToActor(), "Delivery Created", "DeliveryOrder", entity.DeliveryOrderId.ToString(),
                $"{entity.DeliveryNumber} • {entity.CustomerName}");
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return Created($"/tenant/{companyId}/deliveries/{entity.DeliveryOrderId}", entity);
        }

        [HttpPut("{deliveryId:int}/status")]
        public async Task<IActionResult> UpdateStatus(int companyId, int deliveryId, [FromBody] UpdateDeliveryStatusRequest req)
        {
            if (!DeliveryStatus.All.Contains(req.Status))
                throw new BusinessRuleException("Invalid delivery status.");

            await using var db = await _factory.CreateAsync(companyId);
            var entity = await db.DeliveryOrders.FindAsync(deliveryId)
                ?? throw BusinessRuleException.NotFound("Delivery order not found.");

            entity.Status = req.Status;
            if (!string.IsNullOrWhiteSpace(req.AssignedPersonnel))
                entity.AssignedPersonnel = req.AssignedPersonnel.Trim();
            if (!string.IsNullOrWhiteSpace(req.ProofOfDelivery))
                entity.ProofOfDelivery = req.ProofOfDelivery.Trim();
            if (req.Status == DeliveryStatus.Delivered)
                entity.DeliveredDate = DateTime.UtcNow;

            StockLedger.Audit(db, User.ToActor(), $"Delivery {req.Status}", "DeliveryOrder", deliveryId.ToString(),
                $"{entity.DeliveryNumber} • {entity.CustomerName}");
            await db.SaveChangesAsync();
            return Ok(entity);
        }
    }
}

