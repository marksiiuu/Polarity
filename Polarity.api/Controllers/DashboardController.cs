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

        public DashboardController(ITenantDbContextFactory factory)
        {
            _factory = factory;
        }

        [HttpGet]
        public async Task<IActionResult> GetDashboard(int companyId, [FromQuery] int? utcOffsetMinutes)
        {
            await using var db = await _factory.CreateAsync(companyId);
            return Ok(await new DashboardService(db).GetAsync(utcOffsetMinutes ?? 480));
        }
    }
}

