using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Polarity.api.Security;
using Polarity.domain.entities;
using Polarity.infrastructure.services;

namespace Polarity.api.Controllers
{
    [ApiController]
    [Route("tenant/{companyId:int}/branches")]
    [Authorize(Policy = Policies.TenantAccess)]
    [RequiresModule(ErpModules.Branches)]
    public class BranchesController : ControllerBase
    {
        private readonly ITenantDbContextFactory _factory;

        public BranchesController(ITenantDbContextFactory factory)
        {
            _factory = factory;
        }

        [HttpGet]
        [Authorize(Policy = Policies.AnyRole)]
        public async Task<IActionResult> GetBranches(int companyId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await db.Branches.AsNoTracking().OrderBy(b => b.BranchName).ToListAsync());
        }

        [HttpPost]
        [Authorize(Policy = Policies.AdminOrAbove)]
        public async Task<IActionResult> CreateBranch(int companyId, [FromBody] Branch branch)
        {
            if (string.IsNullOrWhiteSpace(branch.BranchCode) || string.IsNullOrWhiteSpace(branch.BranchName))
                throw new BusinessRuleException("Branch code and name are required.");

            await using var db = await _factory.CreateAsync(companyId);
            var entity = new Branch
            {
                BranchCode = branch.BranchCode.Trim(),
                BranchName = branch.BranchName.Trim(),
                Address = branch.Address?.Trim(),
                ContactNumber = branch.ContactNumber?.Trim(),
                IsActive = true
            };
            db.Branches.Add(entity);
            StockLedger.Audit(db, User.ToActor(), "Branch Created", "Branch", entity.BranchCode, entity.BranchName);
            await db.SaveChangesAsync();
            return Created($"/tenant/{companyId}/branches/{entity.BranchId}", entity);
        }

        [HttpPut("{branchId:int}")]
        [Authorize(Policy = Policies.AdminOrAbove)]
        public async Task<IActionResult> UpdateBranch(int companyId, int branchId, [FromBody] Branch update)
        {
            if (string.IsNullOrWhiteSpace(update.BranchCode) || string.IsNullOrWhiteSpace(update.BranchName))
                throw new BusinessRuleException("Branch code and name are required.");

            await using var db = await _factory.CreateAsync(companyId);
            var entity = await db.Branches.FindAsync(branchId)
                ?? throw BusinessRuleException.NotFound("Branch not found.");
            entity.BranchCode = update.BranchCode.Trim();
            entity.BranchName = update.BranchName.Trim();
            entity.Address = update.Address?.Trim();
            entity.ContactNumber = update.ContactNumber?.Trim();
            entity.IsActive = update.IsActive;
            StockLedger.Audit(db, User.ToActor(), "Branch Updated", "Branch", branchId.ToString(), entity.BranchName);
            await db.SaveChangesAsync();
            return Ok(entity);
        }
    }
}

