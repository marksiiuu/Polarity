using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Polarity.api.Security;
using Polarity.infrastructure.services;

namespace Polarity.api.Controllers
{
    [ApiController]
    [Route("tenant/{companyId:int}/dashboard")]
    [Authorize(Policy = Policies.TenantAccess)]
    [Authorize(Policy = Policies.AnyRole)]
    public class DashboardController : ControllerBase
    {
        private readonly ITenantDbContextFactory _factory;
        private readonly TenantModuleService _moduleService;

        public DashboardController(ITenantDbContextFactory factory, TenantModuleService moduleService)
        {
            _factory = factory;
            _moduleService = moduleService;
        }

        [HttpGet]
        public async Task<IActionResult> GetDashboard(int companyId, [FromQuery] int? utcOffsetMinutes, [FromQuery] int? branchId)
        {
            await using var db = await _factory.CreateAsync(companyId);
            bool isAdminOrAbove = User.IsInRole(Roles.Administrator) || User.IsInRole(Roles.SuperAdmin);
            var modules = await _moduleService.GetEnabledModulesAsync(companyId);
            return Ok(await new DashboardService(db).GetAsync(utcOffsetMinutes ?? 480, branchId, isAdminOrAbove, modules));
        }
    }
}

