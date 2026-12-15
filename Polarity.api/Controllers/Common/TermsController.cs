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
    [Route("admin/terms")]
    public class TermsController : ControllerBase
    {
        private const string TermsKey = "TermsAndConditions";
        private const string DefaultTerms =
            "Polarity ERP — Terms & Conditions\r\n\r\n" +
            "1. Authorized Use: Access to this ERP platform is granted solely to authorized personnel of the subscribed tenant organization.\r\n\r\n" +
            "2. Data Confidentiality: Each tenant's operational, financial, and employee records are isolated and must be handled in accordance with company policy and applicable data privacy laws.\r\n\r\n" +
            "3. Account Security: Users are responsible for maintaining the confidentiality of their login credentials and reporting any unauthorized access immediately.\r\n\r\n" +
            "4. Subscription & Billing: Platform access is governed by the active subscription plan managed by the Platform Administrator.";

        private readonly MasterErpDbContext _masterDb;

        public TermsController(MasterErpDbContext masterDb)
        {
            _masterDb = masterDb;
        }

        [HttpGet]
        [Authorize]
        public async Task<IActionResult> GetTerms()
        {
            var setting = await _masterDb.PlatformSettings.AsNoTracking()
                .FirstOrDefaultAsync(s => s.SettingKey == TermsKey);

            if (setting == null)
            {
                return Ok(new TermsDto
                {
                    Title = "Terms & Conditions",
                    Content = DefaultTerms,
                    UpdatedAt = DateTime.UtcNow,
                    UpdatedBy = "System Default"
                });
            }

            return Ok(new TermsDto
            {
                Title = setting.Title,
                Content = setting.Content,
                UpdatedAt = setting.UpdatedAt,
                UpdatedBy = setting.UpdatedBy
            });
        }

        [HttpPut]
        [Authorize(Roles = Roles.SuperAdmin)]
        public async Task<IActionResult> UpdateTerms([FromBody] UpdateTermsRequest req)
        {
            if (string.IsNullOrWhiteSpace(req.Content))
                throw new BusinessRuleException("Terms & Conditions content cannot be empty.");

            var actor = User.ToActor();
            var setting = await _masterDb.PlatformSettings.FirstOrDefaultAsync(s => s.SettingKey == TermsKey);
            if (setting == null)
            {
                setting = new PlatformSetting
                {
                    SettingKey = TermsKey,
                    Title = string.IsNullOrWhiteSpace(req.Title) ? "Terms & Conditions" : req.Title.Trim(),
                    Content = req.Content.Trim(),
                    UpdatedAt = DateTime.UtcNow,
                    UpdatedBy = actor.Name
                };
                _masterDb.PlatformSettings.Add(setting);
            }
            else
            {
                setting.Title = string.IsNullOrWhiteSpace(req.Title) ? "Terms & Conditions" : req.Title.Trim();
                setting.Content = req.Content.Trim();
                setting.UpdatedAt = DateTime.UtcNow;
                setting.UpdatedBy = actor.Name;
            }

            await _masterDb.SaveChangesAsync();
            return Ok(new TermsDto
            {
                Title = setting.Title,
                Content = setting.Content,
                UpdatedAt = setting.UpdatedAt,
                UpdatedBy = setting.UpdatedBy
            });
        }
    }

    public class TermsDto
    {
        public string Title { get; set; } = "Terms & Conditions";
        public string Content { get; set; } = string.Empty;
        public DateTime UpdatedAt { get; set; }
        public string? UpdatedBy { get; set; }
    }

    public class UpdateTermsRequest
    {
        public string Title { get; set; } = "Terms & Conditions";
        public string Content { get; set; } = string.Empty;
    }
}
