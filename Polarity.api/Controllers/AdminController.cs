using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Polarity.api.Security;
using Polarity.domain.entities;
using Polarity.infrastructure.data;
using Polarity.infrastructure.services;

namespace Polarity.api.Controllers
{
    [ApiController]
    public class AdminController : ControllerBase
    {
        private readonly MasterErpDbContext _masterDb;
        private readonly ITenantDbContextFactory _tenantFactory;

        public AdminController(MasterErpDbContext masterDb, ITenantDbContextFactory tenantFactory)
        {
            _masterDb = masterDb;
            _tenantFactory = tenantFactory;
        }

        [HttpPost("companies")]
        public async Task<IActionResult> CreateCompany([FromBody] Company company)
        {
            _masterDb.Companies.Add(company);
            await _masterDb.SaveChangesAsync();
            return Created($"/companies/{company.CompanyId}", company);
        }

        [HttpPost("devices")]
        public async Task<IActionResult> CreateDevice([FromBody] Device device)
        {
            _masterDb.Devices.Add(device);
            await _masterDb.SaveChangesAsync();
            return Created($"/devices/{device.DeviceId}", device);
        }

        [HttpPost("company-databases")]
        public async Task<IActionResult> CreateCompanyDatabase([FromBody] CompanyDatabase companyDatabase)
        {
            _masterDb.CompanyDatabases.Add(companyDatabase);
            await _masterDb.SaveChangesAsync();
            return Created($"/company-databases/{companyDatabase.CompanyDatabaseId}", companyDatabase);
        }

        [HttpGet("test-tenant/{companyId:int}")]
        [Authorize(Policy = Policies.TenantAccess)]
        public async Task<IActionResult> TestTenant(int companyId)
        {
            await using var tenantDb = await _tenantFactory.CreateAsync(companyId);
            var productCount = await tenantDb.Products.CountAsync();
            return Ok(new { companyId, productCount });
        }
    }
}

