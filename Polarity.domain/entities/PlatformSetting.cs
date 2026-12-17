namespace Polarity.domain.entities
{
    public class PlatformSetting
    {
        public int PlatformSettingId { get; set; }
        public string SettingKey { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
        public string? UpdatedBy { get; set; }
    }
}

