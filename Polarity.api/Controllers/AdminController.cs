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
        [Authorize(Roles = Roles.SuperAdmin)]
        public async Task<IActionResult> CreateCompany([FromBody] Company company)
        {
            if (string.IsNullOrWhiteSpace(company.CompanyCode) || string.IsNullOrWhiteSpace(company.CompanyName))
                throw new BusinessRuleException("Company code and name are required.");
            _masterDb.Companies.Add(company);
            await _masterDb.SaveChangesAsync();
            return Created($"/companies/{company.CompanyId}", company);
        }

        [HttpPost("devices")]
        [Authorize(Roles = Roles.SuperAdmin)]
        public async Task<IActionResult> CreateDevice([FromBody] Device device)
        {
            if (device.CompanyId <= 0 || string.IsNullOrWhiteSpace(device.DeviceCode) || string.IsNullOrWhiteSpace(device.DeviceName))
                throw new BusinessRuleException("CompanyId, device code, and device name are required.");
            _masterDb.Devices.Add(device);
            await _masterDb.SaveChangesAsync();
            return Created($"/devices/{device.DeviceId}", device);
        }

        [HttpPost("company-databases")]
        [Authorize(Roles = Roles.SuperAdmin)]
        public async Task<IActionResult> CreateCompanyDatabase([FromBody] CompanyDatabase companyDatabase)
        {
            if (companyDatabase.CompanyId <= 0 || string.IsNullOrWhiteSpace(companyDatabase.ServerName) || string.IsNullOrWhiteSpace(companyDatabase.DatabaseName))
                throw new BusinessRuleException("CompanyId, server name, and database name are required.");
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

