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

            company.CompanyId = 0;
            company.CompanyCode = company.CompanyCode.Trim().ToUpperInvariant();
            company.CompanyName = company.CompanyName.Trim();
            if (!SubscriptionPlans.All.Contains(company.EnterpriseTier))
                company.EnterpriseTier = SubscriptionPlans.MicroEnterprise;
            company.CreatedAt = DateTime.UtcNow;

            _masterDb.Companies.Add(company);
            await _masterDb.SaveChangesAsync();

            TenantModuleService.InvalidateSeedCache();
            AuditTrailService.RecordMaster(_masterDb, User.ToActor(), "Company Created", "Master Admin", "Company",
                company.CompanyId.ToString(), company.CompanyCode, newValues: AuditTrailService.Snapshot(new { company.CompanyCode, company.CompanyName, company.EnterpriseTier }));
            await _masterDb.SaveChangesAsync();

            return Created($"/companies/{company.CompanyId}", company);
        }

        [HttpPost("devices")]
        [Authorize(Roles = Roles.SuperAdmin)]
        public async Task<IActionResult> CreateDevice([FromBody] Device device)
        {
            if (device.CompanyId <= 0 || string.IsNullOrWhiteSpace(device.DeviceCode) || string.IsNullOrWhiteSpace(device.DeviceName))
                throw new BusinessRuleException("CompanyId, device code, and device name are required.");
            if (!await _masterDb.Companies.AnyAsync(c => c.CompanyId == device.CompanyId))
                throw BusinessRuleException.NotFound($"Company #{device.CompanyId} not found.");

            device.DeviceId = 0;
            device.DeviceCode = device.DeviceCode.Trim().ToUpperInvariant();
            device.DeviceName = device.DeviceName.Trim();
            _masterDb.Devices.Add(device);
            AuditTrailService.RecordMaster(_masterDb, User.ToActor(), "Device Created", "Master Admin", "Device",
                device.DeviceCode, device.CompanyId.ToString(), newValues: AuditTrailService.Snapshot(new { device.CompanyId, device.DeviceCode, device.DeviceName }));
            await _masterDb.SaveChangesAsync();
            return Created($"/devices/{device.DeviceId}", device);
        }

        [HttpPost("company-databases")]
        [Authorize(Roles = Roles.SuperAdmin)]
        public async Task<IActionResult> CreateCompanyDatabase([FromBody] CompanyDatabase companyDatabase)
        {
            if (companyDatabase.CompanyId <= 0 || string.IsNullOrWhiteSpace(companyDatabase.ServerName) || string.IsNullOrWhiteSpace(companyDatabase.DatabaseName))
                throw new BusinessRuleException("CompanyId, server name, and database name are required.");
            if (!await _masterDb.Companies.AnyAsync(c => c.CompanyId == companyDatabase.CompanyId))
                throw BusinessRuleException.NotFound($"Company #{companyDatabase.CompanyId} not found.");

            companyDatabase.CompanyDatabaseId = 0;
            companyDatabase.ServerName = companyDatabase.ServerName.Trim();
            companyDatabase.DatabaseName = companyDatabase.DatabaseName.Trim();
            _masterDb.CompanyDatabases.Add(companyDatabase);
            AuditTrailService.RecordMaster(_masterDb, User.ToActor(), "Company Database Registered", "Master Admin", "CompanyDatabase",
                companyDatabase.CompanyId.ToString(), companyDatabase.DatabaseName, newValues: AuditTrailService.Snapshot(new { companyDatabase.CompanyId, companyDatabase.ServerName, companyDatabase.DatabaseName }));
            await _masterDb.SaveChangesAsync();
            TenantDatabaseResolver.InvalidateCache(companyDatabase.CompanyId);
            return Created($"/company-databases/{companyDatabase.CompanyDatabaseId}", companyDatabase);
        }

        [HttpGet("test-tenant/{companyId:int}")]
        [Authorize(Roles = Roles.SuperAdmin)]
        public async Task<IActionResult> TestTenant(int companyId)
        {
            await using var tenantDb = await _tenantFactory.CreateAsync(companyId);
            var productCount = await tenantDb.Products.CountAsync();
            var branchCount = await tenantDb.Branches.CountAsync();
            var salesCount = await tenantDb.Sales.CountAsync();
            return Ok(new { companyId, healthy = true, productCount, branchCount, salesCount });
        }
    }
}

