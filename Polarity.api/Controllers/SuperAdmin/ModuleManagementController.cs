using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Polarity.api.Security;
using Polarity.domain.entities;
using Polarity.infrastructure.data;
using Polarity.infrastructure.services;

namespace Polarity.api.Controllers
{
    public record SetTenantModuleRequest(string ModuleKey, bool IsEnabled);
    public record TenantModuleInfoDto(string ModuleKey, bool IsCore, bool IsEnabled);
    public record CompanyModulesDto(int CompanyId, string CompanyCode, string CompanyName, string EnterpriseTier, List<TenantModuleInfoDto> Modules);

    [ApiController]
    [Route("admin/modules")]
    [Authorize(Roles = Roles.SuperAdmin)]
    public class ModuleManagementController : ControllerBase
    {
        private readonly MasterErpDbContext _masterDb;
        private readonly TenantModuleService _moduleService;

        public ModuleManagementController(MasterErpDbContext masterDb, TenantModuleService moduleService)
        {
            _masterDb = masterDb;
            _moduleService = moduleService;
        }

        [HttpGet]
        public async Task<IActionResult> GetAllTenantModules()
        {
            await _moduleService.EnsureSeededAsync();
            var companies = await _masterDb.Companies.AsNoTracking().OrderBy(c => c.CompanyId).ToListAsync();
            var modules = await _masterDb.TenantModules.AsNoTracking().ToListAsync();

            var result = companies.Select(c =>
            {
                var list = ErpModules.AllModules.Select(key =>
                {
                    bool isCore = ErpModules.CoreModules.Contains(key);
                    var row = modules.FirstOrDefault(m => m.CompanyId == c.CompanyId && m.ModuleKey == key);
                    return new TenantModuleInfoDto(key, isCore, isCore || (row?.IsEnabled ?? false));
                }).ToList();

                return new CompanyModulesDto(c.CompanyId, c.CompanyCode, c.CompanyName, c.EnterpriseTier, list);
            }).ToList();

            return Ok(result);
        }

        [HttpPut("{companyId:int}")]
        public async Task<IActionResult> UpdateModule(int companyId, [FromBody] SetTenantModuleRequest req)
        {
            if (!ErpModules.AllModules.Contains(req.ModuleKey))
                throw new BusinessRuleException("Unknown module key.");

            var prev = await _moduleService.IsModuleEnabledAsync(companyId, req.ModuleKey);
            await _moduleService.SetModuleEnabledAsync(companyId, req.ModuleKey, req.IsEnabled);
            AuditTrailService.RecordMaster(
                _masterDb, User.ToActor(), "Tenant Module Updated", "Master Admin", "TenantModule",
                companyId.ToString(), req.ModuleKey,
                oldValues: AuditTrailService.Snapshot(new { req.ModuleKey, IsEnabled = prev }),
                newValues: AuditTrailService.Snapshot(new { req.ModuleKey, req.IsEnabled }));
            await _masterDb.SaveChangesAsync();
            return NoContent();
        }
    }
}

