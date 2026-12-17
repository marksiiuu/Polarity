using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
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
        private const string ActiveKeyRef = "TermsActiveKey";
        private const string VersionPrefix = "TermsVer:";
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

        private async Task<string> EnsureVersionHistorySeededAsync()
        {
            var versions = await _masterDb.PlatformSettings
                .Where(s => s.SettingKey.StartsWith(VersionPrefix))
                .ToListAsync();
            var activeRef = await _masterDb.PlatformSettings
                .FirstOrDefaultAsync(s => s.SettingKey == ActiveKeyRef);
            var activeDoc = await _masterDb.PlatformSettings
                .FirstOrDefaultAsync(s => s.SettingKey == TermsKey);

            if (versions.Count == 0)
            {
                string initialTitle = activeDoc?.Title ?? "Terms & Conditions";
                string initialContent = activeDoc?.Content ?? DefaultTerms;
                DateTime initialAt = activeDoc?.UpdatedAt ?? DateTime.UtcNow;
                string initialBy = activeDoc?.UpdatedBy ?? "System Default";

                string v1Key = $"{VersionPrefix}1";
                _masterDb.PlatformSettings.Add(new PlatformSetting
                {
                    SettingKey = v1Key,
                    Title = initialTitle,
                    Content = initialContent,
                    UpdatedAt = initialAt,
                    UpdatedBy = initialBy
                });

                if (activeDoc == null)
                {
                    _masterDb.PlatformSettings.Add(new PlatformSetting
                    {
                        SettingKey = TermsKey,
                        Title = initialTitle,
                        Content = initialContent,
                        UpdatedAt = initialAt,
                        UpdatedBy = initialBy
                    });
                }

                if (activeRef == null)
                {
                    activeRef = new PlatformSetting
                    {
                        SettingKey = ActiveKeyRef,
                        Title = "Active Terms Reference",
                        Content = v1Key,
                        UpdatedAt = initialAt,
                        UpdatedBy = initialBy
                    };
                    _masterDb.PlatformSettings.Add(activeRef);
                }
                else
                {
                    activeRef.Content = v1Key;
                }

                await _masterDb.SaveChangesAsync();
                return v1Key;
            }

            if (activeRef == null)
            {
                var latestKey = versions.OrderByDescending(v => ParseVersionNumber(v.SettingKey)).First().SettingKey;
                activeRef = new PlatformSetting
                {
                    SettingKey = ActiveKeyRef,
                    Title = "Active Terms Reference",
                    Content = latestKey,
                    UpdatedAt = DateTime.UtcNow,
                    UpdatedBy = "System"
                };
                _masterDb.PlatformSettings.Add(activeRef);
                await _masterDb.SaveChangesAsync();
            }

            return activeRef.Content;
        }

        private static int ParseVersionNumber(string settingKey)
        {
            if (settingKey.StartsWith(VersionPrefix, StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(settingKey[VersionPrefix.Length..], out int num))
                return num;
            return 0;
        }

        private async Task SyncActiveTermsRowAsync(string title, string content, string updatedBy)
        {
            var main = await _masterDb.PlatformSettings.FirstOrDefaultAsync(s => s.SettingKey == TermsKey);
            if (main == null)
            {
                _masterDb.PlatformSettings.Add(new PlatformSetting
                {
                    SettingKey = TermsKey,
                    Title = title,
                    Content = content,
                    UpdatedAt = DateTime.UtcNow,
                    UpdatedBy = updatedBy
                });
            }
            else
            {
                main.Title = title;
                main.Content = content;
                main.UpdatedAt = DateTime.UtcNow;
                main.UpdatedBy = updatedBy;
            }
        }

        private static string GetAckSettingKey(string userId) =>
            userId.Length <= 50
                ? $"TermsAck:{userId}"
                : $"TermsAck:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(userId)))[..32]}";

        private static string BuildVersionStamp(string activeKey, DateTime updatedAtUtc) =>
            $"{activeKey}@{updatedAtUtc.ToUniversalTime().Ticks}";

        [HttpGet]
        [Authorize]
        public async Task<IActionResult> GetTerms()
        {
            string activeKey = await EnsureVersionHistorySeededAsync();
            var activeVer = await _masterDb.PlatformSettings.AsNoTracking()
                .FirstOrDefaultAsync(s => s.SettingKey == activeKey);
            var setting = await _masterDb.PlatformSettings.AsNoTracking()
                .FirstOrDefaultAsync(s => s.SettingKey == TermsKey);

            var doc = activeVer ?? setting;
            string title = doc?.Title ?? "Terms & Conditions";
            string content = doc?.Content ?? DefaultTerms;
            DateTime updatedAt = doc?.UpdatedAt ?? DateTime.UtcNow;
            string? updatedBy = doc?.UpdatedBy ?? "System Default";
            int verNum = ParseVersionNumber(activeKey);
            string versionLabel = verNum > 0 ? $"v{verNum}" : "v1";
            string stamp = BuildVersionStamp(activeKey, updatedAt);

            bool requiresAck = false;
            if (User.IsInRole(Roles.Administrator))
            {
                string? userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.Identity?.Name;
                if (!string.IsNullOrWhiteSpace(userId))
                {
                    string ackKey = GetAckSettingKey(userId);
                    var ack = await _masterDb.PlatformSettings.AsNoTracking()
                        .FirstOrDefaultAsync(s => s.SettingKey == ackKey);
                    requiresAck = ack == null || !string.Equals(ack.Content, stamp, StringComparison.Ordinal);
                }
            }

            return Ok(new TermsDto
            {
                Title = title,
                Content = content,
                UpdatedAt = updatedAt,
                UpdatedBy = updatedBy,
                VersionLabel = versionLabel,
                VersionStamp = stamp,
                RequiresAcknowledgment = requiresAck
            });
        }

        [HttpPost("acknowledge")]
        [Authorize]
        public async Task<IActionResult> AcknowledgeTerms([FromBody] AcknowledgeTermsRequest? req = null)
        {
            string activeKey = await EnsureVersionHistorySeededAsync();
            var activeVer = await _masterDb.PlatformSettings.AsNoTracking()
                .FirstOrDefaultAsync(s => s.SettingKey == activeKey);
            var setting = await _masterDb.PlatformSettings.AsNoTracking()
                .FirstOrDefaultAsync(s => s.SettingKey == TermsKey);

            var doc = activeVer ?? setting;
            DateTime currentUpdated = doc?.UpdatedAt ?? DateTime.UtcNow;
            string currentStamp = BuildVersionStamp(activeKey, currentUpdated);
            string ackStamp = !string.IsNullOrWhiteSpace(req?.VersionStamp) ? req.VersionStamp.Trim() : currentStamp;

            var actor = User.ToActor();
            string ackKey = GetAckSettingKey(actor.UserId);
            var existing = await _masterDb.PlatformSettings.FirstOrDefaultAsync(s => s.SettingKey == ackKey);
            if (existing == null)
            {
                _masterDb.PlatformSettings.Add(new PlatformSetting
                {
                    SettingKey = ackKey,
                    Title = doc?.Title ?? "Terms & Conditions",
                    Content = ackStamp,
                    UpdatedAt = DateTime.UtcNow,
                    UpdatedBy = actor.Name
                });
            }
            else
            {
                existing.Title = doc?.Title ?? "Terms & Conditions";
                existing.Content = ackStamp;
                existing.UpdatedAt = DateTime.UtcNow;
                existing.UpdatedBy = actor.Name;
            }

            AuditTrailService.RecordMaster(
                _masterDb,
                actor,
                "Terms & Conditions Acknowledged",
                "Terms & Conditions",
                "PlatformSetting",
                ackKey,
                ackStamp);
            await _masterDb.SaveChangesAsync();

            return Ok(new { Acknowledged = true, VersionStamp = ackStamp });
        }

        [HttpGet("versions")]
        [Authorize(Roles = Roles.SuperAdmin)]
        public async Task<IActionResult> GetTermsVersions()
        {
            string activeKey = await EnsureVersionHistorySeededAsync();
            var rows = await _masterDb.PlatformSettings.AsNoTracking()
                .Where(s => s.SettingKey.StartsWith(VersionPrefix))
                .ToListAsync();

            var list = rows
                .OrderByDescending(r => ParseVersionNumber(r.SettingKey))
                .Select(r => new TermsVersionDto
                {
                    PlatformSettingId = r.PlatformSettingId,
                    VersionLabel = $"v{ParseVersionNumber(r.SettingKey)}",
                    Title = r.Title,
                    Content = r.Content,
                    UpdatedAt = r.UpdatedAt,
                    UpdatedBy = r.UpdatedBy,
                    IsActive = string.Equals(r.SettingKey, activeKey, StringComparison.OrdinalIgnoreCase)
                })
                .ToList();

            return Ok(list);
        }

        [HttpPost]
        [Authorize(Roles = Roles.SuperAdmin)]
        public async Task<IActionResult> CreateTermsVersion([FromBody] CreateTermsVersionRequest req)
        {
            if (string.IsNullOrWhiteSpace(req.Content))
                throw new BusinessRuleException("Terms & Conditions content cannot be empty.");

            await EnsureVersionHistorySeededAsync();

            var versionKeys = await _masterDb.PlatformSettings.AsNoTracking()
                .Where(s => s.SettingKey.StartsWith(VersionPrefix))
                .Select(s => s.SettingKey)
                .ToListAsync();
            int nextVer = (versionKeys.Count == 0 ? 0 : versionKeys.Max(ParseVersionNumber)) + 1;
            string newKey = $"{VersionPrefix}{nextVer}";

            var actor = User.ToActor();
            string cleanTitle = string.IsNullOrWhiteSpace(req.Title) ? $"Terms & Conditions (v{nextVer})" : req.Title.Trim();
            string cleanContent = req.Content.Trim();
            var now = DateTime.UtcNow;

            var entity = new PlatformSetting
            {
                SettingKey = newKey,
                Title = cleanTitle,
                Content = cleanContent,
                UpdatedAt = now,
                UpdatedBy = actor.Name
            };
            _masterDb.PlatformSettings.Add(entity);

            if (req.SetAsActive)
            {
                var activeRef = await _masterDb.PlatformSettings.FirstOrDefaultAsync(s => s.SettingKey == ActiveKeyRef);
                if (activeRef != null)
                {
                    activeRef.Content = newKey;
                    activeRef.UpdatedAt = now;
                    activeRef.UpdatedBy = actor.Name;
                }
                await SyncActiveTermsRowAsync(cleanTitle, cleanContent, actor.Name);
            }

            AuditTrailService.RecordMaster(
                _masterDb,
                actor,
                req.SetAsActive ? "Terms Version Created & Published" : "Terms Version Created (Draft)",
                "Master Admin",
                "PlatformSetting",
                newKey,
                $"v{nextVer}",
                newValues: AuditTrailService.Snapshot(new { Version = $"v{nextVer}", Title = cleanTitle, req.SetAsActive }));

            await _masterDb.SaveChangesAsync();

            return Ok(new TermsVersionDto
            {
                PlatformSettingId = entity.PlatformSettingId,
                VersionLabel = $"v{nextVer}",
                Title = entity.Title,
                Content = entity.Content,
                UpdatedAt = entity.UpdatedAt,
                UpdatedBy = entity.UpdatedBy,
                IsActive = req.SetAsActive
            });
        }

        [HttpPut("{settingId:int}/activate")]
        [Authorize(Roles = Roles.SuperAdmin)]
        public async Task<IActionResult> ActivateTermsVersion(int settingId)
        {
            string prevActiveKey = await EnsureVersionHistorySeededAsync();
            var target = await _masterDb.PlatformSettings
                .FirstOrDefaultAsync(s => s.PlatformSettingId == settingId && s.SettingKey.StartsWith(VersionPrefix))
                ?? throw BusinessRuleException.NotFound("Terms & Conditions version not found.");

            var actor = User.ToActor();
            var now = DateTime.UtcNow;
            var activeRef = await _masterDb.PlatformSettings.FirstOrDefaultAsync(s => s.SettingKey == ActiveKeyRef);
            if (activeRef != null)
            {
                activeRef.Content = target.SettingKey;
                activeRef.UpdatedAt = now;
                activeRef.UpdatedBy = actor.Name;
            }
            await SyncActiveTermsRowAsync(target.Title, target.Content, actor.Name);

            AuditTrailService.RecordMaster(
                _masterDb,
                actor,
                "Terms Version Activated",
                "Master Admin",
                "PlatformSetting",
                target.PlatformSettingId.ToString(),
                $"v{ParseVersionNumber(target.SettingKey)}",
                oldValues: AuditTrailService.Snapshot(new { ActiveVersionKey = prevActiveKey }),
                newValues: AuditTrailService.Snapshot(new { ActiveVersionKey = target.SettingKey, target.Title }));

            await _masterDb.SaveChangesAsync();

            return Ok(new TermsVersionDto
            {
                PlatformSettingId = target.PlatformSettingId,
                VersionLabel = $"v{ParseVersionNumber(target.SettingKey)}",
                Title = target.Title,
                Content = target.Content,
                UpdatedAt = target.UpdatedAt,
                UpdatedBy = target.UpdatedBy,
                IsActive = true
            });
        }

        [HttpPut]
        [Authorize(Roles = Roles.SuperAdmin)]
        public async Task<IActionResult> UpdateTerms([FromBody] UpdateTermsRequest req)
        {
            if (string.IsNullOrWhiteSpace(req.Content))
                throw new BusinessRuleException("Terms & Conditions content cannot be empty.");

            string activeKey = await EnsureVersionHistorySeededAsync();
            var actor = User.ToActor();
            string cleanTitle = string.IsNullOrWhiteSpace(req.Title) ? "Terms & Conditions" : req.Title.Trim();
            string cleanContent = req.Content.Trim();
            var now = DateTime.UtcNow;

            var targetVer = req.PlatformSettingId.HasValue
                ? await _masterDb.PlatformSettings.FirstOrDefaultAsync(s => s.PlatformSettingId == req.PlatformSettingId.Value && s.SettingKey.StartsWith(VersionPrefix))
                : await _masterDb.PlatformSettings.FirstOrDefaultAsync(s => s.SettingKey == activeKey);

            if (targetVer == null)
                throw BusinessRuleException.NotFound("Terms & Conditions version not found.");

            string? oldSnap = AuditTrailService.Snapshot(new { targetVer.Title, Length = targetVer.Content.Length, targetVer.UpdatedBy });
            targetVer.Title = cleanTitle;
            targetVer.Content = cleanContent;
            targetVer.UpdatedAt = now;
            targetVer.UpdatedBy = actor.Name;

            bool isActive = string.Equals(targetVer.SettingKey, activeKey, StringComparison.OrdinalIgnoreCase);
            if (isActive)
                await SyncActiveTermsRowAsync(cleanTitle, cleanContent, actor.Name);

            AuditTrailService.RecordMaster(
                _masterDb,
                actor,
                "Terms & Conditions Updated",
                "Master Admin",
                "PlatformSetting",
                targetVer.PlatformSettingId.ToString(),
                $"v{ParseVersionNumber(targetVer.SettingKey)}",
                oldValues: oldSnap,
                newValues: AuditTrailService.Snapshot(new { Title = cleanTitle, Length = cleanContent.Length, IsActive = isActive }));

            await _masterDb.SaveChangesAsync();
            return Ok(new TermsVersionDto
            {
                PlatformSettingId = targetVer.PlatformSettingId,
                VersionLabel = $"v{ParseVersionNumber(targetVer.SettingKey)}",
                Title = targetVer.Title,
                Content = targetVer.Content,
                UpdatedAt = targetVer.UpdatedAt,
                UpdatedBy = targetVer.UpdatedBy,
                IsActive = isActive
            });
        }
    }

    public class TermsDto
    {
        public string Title { get; set; } = "Terms & Conditions";
        public string Content { get; set; } = string.Empty;
        public DateTime UpdatedAt { get; set; }
        public string? UpdatedBy { get; set; }
        public string VersionLabel { get; set; } = "v1";
        public string VersionStamp { get; set; } = string.Empty;
        public bool RequiresAcknowledgment { get; set; }
    }

    public class AcknowledgeTermsRequest
    {
        public string? VersionStamp { get; set; }
    }

    public class TermsVersionDto
    {
        public int PlatformSettingId { get; set; }
        public string VersionLabel { get; set; } = "v1";
        public string Title { get; set; } = "Terms & Conditions";
        public string Content { get; set; } = string.Empty;
        public DateTime UpdatedAt { get; set; }
        public string? UpdatedBy { get; set; }
        public bool IsActive { get; set; }
    }

    public class UpdateTermsRequest
    {
        public int? PlatformSettingId { get; set; }
        public string Title { get; set; } = "Terms & Conditions";
        public string Content { get; set; } = string.Empty;
    }

    public class CreateTermsVersionRequest
    {
        public string Title { get; set; } = "Terms & Conditions";
        public string Content { get; set; } = string.Empty;
        public bool SetAsActive { get; set; } = true;
    }
}
