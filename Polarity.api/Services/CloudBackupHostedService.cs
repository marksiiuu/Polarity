using Polarity.infrastructure.services;

namespace Polarity.api.Services
{
    /// <summary>
    /// Periodically pushes atomic backups of local SQL Server / LocalDB databases to configured
    /// cloud mirror targets every 5 minutes (configurable via CloudBackup:AutoSyncIntervalMinutes).
    /// </summary>
    public class CloudBackupHostedService : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly IConfiguration _config;
        private readonly ILogger<CloudBackupHostedService> _logger;

        public CloudBackupHostedService(
            IServiceScopeFactory scopeFactory,
            IConfiguration config,
            ILogger<CloudBackupHostedService> logger)
        {
            _scopeFactory = scopeFactory;
            _config = config;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            bool enabled = _config.GetValue<bool?>("CloudBackup:AutoSyncEnabled") ?? true;
            if (!enabled)
            {
                _logger.LogInformation("Automatic cloud database backup is disabled via configuration.");
                return;
            }

            int intervalMinutes = Math.Clamp(_config.GetValue<int?>("CloudBackup:AutoSyncIntervalMinutes") ?? 5, 1, 1440);
            _logger.LogInformation("Automatic cloud database backup scheduled every {Minutes} minute(s).", intervalMinutes);

            using var timer = new PeriodicTimer(TimeSpan.FromMinutes(intervalMinutes));
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    bool ticked = await timer.WaitForNextTickAsync(stoppingToken);
                    if (!ticked) break;

                    await using var scope = _scopeFactory.CreateAsyncScope();
                    var backupService = scope.ServiceProvider.GetRequiredService<CloudBackupService>();
                    var (synced, skipped, summary) = await backupService.SyncAllLocalDatabasesToCloudAsync(stoppingToken);
                    _logger.LogInformation("Auto cloud backup cycle complete: Synced={Synced}, Skipped={Skipped}. {Summary}", synced, skipped, summary);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Automatic cloud database backup cycle encountered an error; will retry next interval.");
                }
            }
        }
    }
}

