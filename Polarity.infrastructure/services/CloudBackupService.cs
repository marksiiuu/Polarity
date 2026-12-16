using System.Collections.Concurrent;
using System.Data;
using System.Text;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Polarity.domain.contracts;
using Polarity.domain.entities;
using Polarity.infrastructure.data;

namespace Polarity.infrastructure.services
{
    public class CloudBackupService
    {
        private static readonly ConcurrentDictionary<string, SemaphoreSlim> _syncLocks = new(StringComparer.OrdinalIgnoreCase);
        private static volatile bool _autoSyncInProgress;
        private static string? _autoSyncStatusMessage;

        private readonly ITenantDatabaseResolver _resolver;
        private readonly ITenantDbContextFactory _tenantFactory;
        private readonly MasterErpDbContext _masterDb;
        private readonly IConfiguration _config;

        public CloudBackupService(
            ITenantDatabaseResolver resolver,
            ITenantDbContextFactory tenantFactory,
            MasterErpDbContext masterDb,
            IConfiguration config)
        {
            _resolver = resolver;
            _tenantFactory = tenantFactory;
            _masterDb = masterDb;
            _config = config;
        }

        private static SemaphoreSlim LockFor(string targetKey) => _syncLocks.GetOrAdd(targetKey, _ => new SemaphoreSlim(1, 1));
        private bool IsAutoSyncEnabled => _config.GetValue<bool?>("CloudBackup:AutoSyncEnabled") ?? true;
        private int AutoSyncIntervalMinutes => Math.Clamp(_config.GetValue<int?>("CloudBackup:AutoSyncIntervalMinutes") ?? 5, 1, 1440);

        public async Task<CloudBackupStatusDto> GetTenantStatusAsync(int companyId, bool checkConnectivity = false)
        {
            var localInfo = await _resolver.GetDatabaseInfoAsync(companyId);
            bool isLocal = TenantDbContextFactory.IsLocalServer(localInfo.ServerName);
            var cloud = ResolveCloudTenantTarget(localInfo, companyId);

            await using var localDb = await _tenantFactory.CreateAsync(companyId);
            var lastAudit = await localDb.AuditLogs.AsNoTracking()
                .Where(a => a.Action == "Cloud Backup Synced" || a.Action == "Cloud Backup Restored")
                .OrderByDescending(a => a.Timestamp)
                .FirstOrDefaultAsync();

            bool? reachable = null;
            if (checkConnectivity && cloud != null)
                reachable = await CanConnectAsync(cloud.Value.ConnectionString);

            return new CloudBackupStatusDto
            {
                IsLocalPrimary = isLocal,
                PrimaryServer = localInfo.ServerName,
                PrimaryDatabase = localInfo.DatabaseName,
                HasCloudTarget = cloud != null,
                CloudServer = cloud?.ServerName,
                CloudDatabase = cloud?.DatabaseName,
                CloudReachable = reachable,
                LastSyncedAtUtc = lastAudit?.Timestamp,
                LastSyncedSummary = lastAudit == null ? null : $"{lastAudit.Action}: {lastAudit.Details}",
                AutoSyncEnabled = IsAutoSyncEnabled,
                AutoSyncIntervalMinutes = AutoSyncIntervalMinutes,
                AutoSyncInProgress = _autoSyncInProgress,
                AutoSyncStatusMessage = _autoSyncStatusMessage
            };
        }

        public async Task<CloudBackupStatusDto> GetMasterStatusAsync(bool checkConnectivity = false)
        {
            string localConn = _masterDb.Database.GetConnectionString() ?? "";
            var localCsb = string.IsNullOrWhiteSpace(localConn) ? new SqlConnectionStringBuilder() : new SqlConnectionStringBuilder(localConn);
            string? cloudConn = BuildNonMarsCloudConnection(_config["CloudBackup:MasterErp"]);
            SqlConnectionStringBuilder? cloudCsb = cloudConn == null ? null : new SqlConnectionStringBuilder(cloudConn);

            bool? reachable = null;
            if (checkConnectivity && cloudConn != null)
                reachable = await CanConnectAsync(cloudConn);

            return new CloudBackupStatusDto
            {
                IsLocalPrimary = TenantDbContextFactory.IsLocalServer(localCsb.DataSource),
                PrimaryServer = localCsb.DataSource,
                PrimaryDatabase = localCsb.InitialCatalog,
                HasCloudTarget = cloudCsb != null,
                CloudServer = cloudCsb?.DataSource,
                CloudDatabase = cloudCsb?.InitialCatalog,
                CloudReachable = reachable,
                AutoSyncEnabled = IsAutoSyncEnabled,
                AutoSyncIntervalMinutes = AutoSyncIntervalMinutes,
                AutoSyncInProgress = _autoSyncInProgress,
                AutoSyncStatusMessage = _autoSyncStatusMessage
            };
        }

        public async Task<CloudBackupSyncResultDto> SyncTenantToCloudAsync(int companyId, Actor actor)
        {
            var gate = LockFor($"TENANT:{companyId}");
            await gate.WaitAsync();
            try
            {
                return await SyncTenantToCloudCoreAsync(companyId, actor);
            }
            finally
            {
                gate.Release();
            }
        }

        private async Task<CloudBackupSyncResultDto> SyncTenantToCloudCoreAsync(int companyId, Actor actor)
        {
            var localInfo = await _resolver.GetDatabaseInfoAsync(companyId);
            if (!TenantDbContextFactory.IsLocalServer(localInfo.ServerName))
                throw new BusinessRuleException("This tenant is already running directly on a remote database.");

            var cloud = ResolveCloudTenantTarget(localInfo, companyId)
                ?? throw new BusinessRuleException("No CloudBackup target is configured for this tenant.");

            await using var localDb = await _tenantFactory.CreateAsync(companyId);
            string localConn = localDb.Database.GetConnectionString()
                ?? throw new BusinessRuleException("Local tenant database connection is unavailable.");

            // Read all populated tables from LocalDB into memory (~5ms) before touching cloud
            var snapshot = await ReadPopulatedTablesAsync(localConn, isLocalSource: true);

            try
            {
                var cloudOpts = new DbContextOptionsBuilder<TenantErpDbContext>().UseSqlServer(cloud.ConnectionString).Options;
                await using (var cloudDb = new TenantErpDbContext(cloudOpts))
                {
                    cloudDb.Database.SetCommandTimeout(120);
                    if ((await cloudDb.Database.GetPendingMigrationsAsync()).Any())
                        await cloudDb.Database.MigrateAsync();
                }

                var (tablesSynced, rowsCopied) = await ReplaceDestinationAtomicAsync(cloud.ConnectionString, snapshot);
                var now = DateTime.UtcNow;

                StockLedger.Audit(localDb, actor, "Cloud Backup Synced", "System", companyId.ToString(),
                    $"Pushed {tablesSynced} tables / {rowsCopied} rows from {localInfo.DatabaseName} to {cloud.DatabaseName}");
                await localDb.SaveChangesAsync();

                return new CloudBackupSyncResultDto
                {
                    Direction = "LocalToCloud",
                    SourceDatabase = localInfo.DatabaseName,
                    TargetDatabase = cloud.DatabaseName,
                    TablesSynced = tablesSynced,
                    RowsCopied = rowsCopied,
                    SyncedAtUtc = now,
                    Message = $"Synced {tablesSynced} populated tables ({rowsCopied:#,##0} rows) to cloud database '{cloud.DatabaseName}'."
                };
            }
            catch (BusinessRuleException) { throw; }
            catch (Exception ex)
            {
                throw WrapCloudConnectivityException(ex);
            }
        }

        public async Task<CloudBackupSyncResultDto> RestoreTenantFromCloudAsync(int companyId, Actor actor)
        {
            var gate = LockFor($"TENANT:{companyId}");
            await gate.WaitAsync();
            try
            {
                return await RestoreTenantFromCloudCoreAsync(companyId, actor);
            }
            finally
            {
                gate.Release();
            }
        }

        private async Task<CloudBackupSyncResultDto> RestoreTenantFromCloudCoreAsync(int companyId, Actor actor)
        {
            var localInfo = await _resolver.GetDatabaseInfoAsync(companyId);
            if (!TenantDbContextFactory.IsLocalServer(localInfo.ServerName))
                throw new BusinessRuleException("This tenant is already running directly on the cloud database.");

            var cloud = ResolveCloudTenantTarget(localInfo, companyId)
                ?? throw new BusinessRuleException("No CloudBackup target is configured for this tenant.");

            await using var localDb = await _tenantFactory.CreateAsync(companyId);
            string localConn = localDb.Database.GetConnectionString()
                ?? throw new BusinessRuleException("Local tenant database connection is unavailable.");

            List<TableSnapshot> snapshot;
            try
            {
                // Buffer everything from cloud FIRST so local DB stays untouched if internet drops
                snapshot = await ReadPopulatedTablesAsync(cloud.ConnectionString, isLocalSource: false);
            }
            catch (Exception ex)
            {
                throw WrapCloudConnectivityException(ex);
            }

            if ((await localDb.Database.GetPendingMigrationsAsync()).Any())
                await localDb.Database.MigrateAsync();

            var (tablesSynced, rowsCopied) = await ReplaceDestinationAtomicAsync(localConn, snapshot);
            var now = DateTime.UtcNow;

            StockLedger.Audit(localDb, actor, "Cloud Backup Restored", "System", companyId.ToString(),
                $"Restored {tablesSynced} tables / {rowsCopied} rows from {cloud.DatabaseName} into {localInfo.DatabaseName}");
            await localDb.SaveChangesAsync();

            return new CloudBackupSyncResultDto
            {
                Direction = "CloudToLocal",
                SourceDatabase = cloud.DatabaseName,
                TargetDatabase = localInfo.DatabaseName,
                TablesSynced = tablesSynced,
                RowsCopied = rowsCopied,
                SyncedAtUtc = now,
                Message = $"Restored {tablesSynced} populated tables ({rowsCopied:#,##0} rows) from cloud '{cloud.DatabaseName}' into local '{localInfo.DatabaseName}'."
            };
        }

        public async Task<CloudBackupSyncResultDto> SyncMasterToCloudAsync(Actor actor)
        {
            var gate = LockFor("MASTER");
            await gate.WaitAsync();
            try
            {
                return await SyncMasterToCloudCoreAsync(actor);
            }
            finally
            {
                gate.Release();
            }
        }

        private async Task<CloudBackupSyncResultDto> SyncMasterToCloudCoreAsync(Actor actor)
        {
            string localConn = _masterDb.Database.GetConnectionString()
                ?? throw new BusinessRuleException("Master database connection is unavailable.");
            var localCsb = new SqlConnectionStringBuilder(localConn);
            if (!TenantDbContextFactory.IsLocalServer(localCsb.DataSource))
                throw new BusinessRuleException("MasterErp is already connected directly to a remote database.");

            string cloudConn = BuildNonMarsCloudConnection(_config["CloudBackup:MasterErp"])
                ?? throw new BusinessRuleException("No CloudBackup:MasterErp target is configured.");
            var cloudCsb = new SqlConnectionStringBuilder(cloudConn);

            // Preserve cloud CompanyDatabases pointers so the remote mirror keeps its own *.databaseasp.net tenant links
            var excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "[dbo].[CompanyDatabases]" };
            var snapshot = await ReadPopulatedTablesAsync(localConn, isLocalSource: true, excluded);

            try
            {
                var cloudOpts = new DbContextOptionsBuilder<MasterErpDbContext>().UseSqlServer(cloudConn).Options;
                await using (var cloudMaster = new MasterErpDbContext(cloudOpts))
                {
                    cloudMaster.Database.SetCommandTimeout(120);
                    if ((await cloudMaster.Database.GetPendingMigrationsAsync()).Any())
                        await cloudMaster.Database.MigrateAsync();
                }

                var (tablesSynced, rowsCopied) = await ReplaceDestinationAtomicAsync(cloudConn, snapshot, excluded);
                string summary = $"Master backup synced {tablesSynced} tables ({rowsCopied:#,##0} rows) to cloud '{cloudCsb.InitialCatalog}' (requested by {actor.Name}).";
                AuditTrailService.RecordMaster(
                    _masterDb, actor, "Master Cloud Sync", "Backup", "MasterDatabase",
                    cloudCsb.InitialCatalog, cloudCsb.InitialCatalog,
                    newValues: AuditTrailService.Snapshot(new { tablesSynced, rowsCopied, Target = cloudCsb.InitialCatalog }));
                await _masterDb.SaveChangesAsync();

                return new CloudBackupSyncResultDto
                {
                    Direction = "LocalToCloud",
                    SourceDatabase = localCsb.InitialCatalog,
                    TargetDatabase = cloudCsb.InitialCatalog,
                    TablesSynced = tablesSynced,
                    RowsCopied = rowsCopied,
                    SyncedAtUtc = DateTime.UtcNow,
                    Message = summary
                };
            }
            catch (BusinessRuleException) { throw; }
            catch (Exception ex)
            {
                throw WrapCloudConnectivityException(ex);
            }
        }

        public async Task<(int SyncedCount, int OfflineOrSkippedCount, string Summary)> SyncAllLocalDatabasesToCloudAsync(CancellationToken ct = default)
        {
            if (!IsAutoSyncEnabled)
                return (0, 0, "Auto cloud sync is disabled.");

            string localMasterConn = _masterDb.Database.GetConnectionString() ?? "";
            if (string.IsNullOrWhiteSpace(localMasterConn))
                return (0, 0, "Master connection unavailable.");

            var masterCsb = new SqlConnectionStringBuilder(localMasterConn);
            if (!TenantDbContextFactory.IsLocalServer(masterCsb.DataSource))
                return (0, 0, "Skipped auto-sync (already running on remote server).");
            if (masterCsb.InitialCatalog.StartsWith("Polarity_QA_", StringComparison.OrdinalIgnoreCase))
                return (0, 0, "Skipped auto-sync on QA sandbox database.");

            _autoSyncInProgress = true;
            int synced = 0;
            int skipped = 0;
            var autoActor = new Actor("system-auto-backup", "Auto Cloud Backup", "SuperAdmin", null);

            try
            {
                // 1. Sync MasterErp if cloud target exists and is reachable
                string? cloudMasterConn = BuildNonMarsCloudConnection(_config["CloudBackup:MasterErp"]);
                if (cloudMasterConn != null)
                {
                    if (await CanConnectAsync(cloudMasterConn))
                    {
                        var masterGate = LockFor("MASTER");
                        if (await masterGate.WaitAsync(0, ct))
                        {
                            try
                            {
                                await SyncMasterToCloudCoreAsync(autoActor);
                                synced++;
                            }
                            catch
                            {
                                skipped++;
                            }
                            finally
                            {
                                masterGate.Release();
                            }
                        }
                        else
                        {
                            skipped++;
                        }
                    }
                    else
                    {
                        skipped++;
                    }
                }

                // 2. Sync each active local tenant DB whose cloud target is configured and reachable
                var activeCompanyIds = await _masterDb.Companies.AsNoTracking()
                    .Where(c => c.IsActive)
                    .OrderBy(c => c.CompanyId)
                    .Select(c => c.CompanyId)
                    .ToListAsync(ct);

                foreach (int companyId in activeCompanyIds)
                {
                    if (ct.IsCancellationRequested) break;
                    try
                    {
                        var localInfo = await _resolver.GetDatabaseInfoAsync(companyId);
                        if (!TenantDbContextFactory.IsLocalServer(localInfo.ServerName))
                            continue;
                        var cloud = ResolveCloudTenantTarget(localInfo, companyId);
                        if (cloud == null)
                            continue;

                        if (!await CanConnectAsync(cloud.Value.ConnectionString))
                        {
                            skipped++;
                            continue;
                        }

                        var tenantGate = LockFor($"TENANT:{companyId}");
                        if (await tenantGate.WaitAsync(0, ct))
                        {
                            try
                            {
                                await SyncTenantToCloudCoreAsync(companyId, autoActor);
                                synced++;
                            }
                            catch
                            {
                                skipped++;
                            }
                            finally
                            {
                                tenantGate.Release();
                            }
                        }
                        else
                        {
                            skipped++;
                        }
                    }
                    catch
                    {
                        skipped++;
                    }
                }

                string msg = synced > 0
                    ? $"Last auto-backup synced {synced} database(s) at {DateTime.Now:HH:mm:ss}" + (skipped > 0 ? $" ({skipped} skipped/offline)." : ".")
                    : $"Cloud offline or unreachable at {DateTime.Now:HH:mm:ss} — local data safe; retrying in {AutoSyncIntervalMinutes} min.";
                _autoSyncStatusMessage = msg;
                return (synced, skipped, msg);
            }
            finally
            {
                _autoSyncInProgress = false;
            }
        }

        private (string ServerName, string DatabaseName, string ConnectionString)? ResolveCloudTenantTarget(
            TenantDatabaseInfo localInfo, int companyId)
        {
            var sec = _config.GetSection($"CloudBackup:Targets:{localInfo.CredentialKey}");
            if (!sec.Exists())
                sec = _config.GetSection($"CloudBackup:Targets:{companyId}");
            if (!sec.Exists())
                return null;

            string? server = sec["ServerName"];
            string? dbName = sec["DatabaseName"];
            string? credKey = string.IsNullOrWhiteSpace(sec["CredentialKey"]) ? localInfo.CredentialKey : sec["CredentialKey"];
            if (string.IsNullOrWhiteSpace(server) || string.IsNullOrWhiteSpace(dbName) || string.IsNullOrWhiteSpace(credKey))
                return null;

            string? userId = _config[$"TenantCredentials:{credKey}:UserId"];
            string? password = _config[$"TenantCredentials:{credKey}:Password"];
            if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(password))
                return null;

            string connStr = new SqlConnectionStringBuilder
            {
                DataSource = server.Trim(),
                InitialCatalog = dbName.Trim(),
                UserID = userId,
                Password = password,
                Encrypt = true,
                TrustServerCertificate = true,
                MultipleActiveResultSets = false,
                Pooling = false,
                ConnectTimeout = 30
            }.ConnectionString;

            return (server.Trim(), dbName.Trim(), connStr);
        }

        private static string? BuildNonMarsCloudConnection(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            return new SqlConnectionStringBuilder(raw)
            {
                MultipleActiveResultSets = false,
                Pooling = false,
                ConnectTimeout = 30
            }.ConnectionString;
        }

        private static async Task<bool> CanConnectAsync(string rawConnStr)
        {
            try
            {
                var csb = new SqlConnectionStringBuilder(rawConnStr) { ConnectTimeout = 8, Pooling = false };
                await using var conn = new SqlConnection(csb.ConnectionString);
                await conn.OpenAsync();
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static BusinessRuleException WrapCloudConnectivityException(Exception ex)
        {
            if (ex is SqlException or TimeoutException)
            {
                return new BusinessRuleException(
                    "Unable to reach or sync with the cloud backup server. Your local data is safe and unaffected—check your internet connection and retry.",
                    503);
            }
            return new BusinessRuleException("Cloud backup sync failed. Verify server connectivity and permissions, then try again.", 500);
        }

        private sealed record TableSnapshot(string QuotedTableName, List<string> Columns, DataTable Rows);

        private const string PopulatedTablesSql = @"
SELECT QUOTENAME(s.name) + '.' + QUOTENAME(t.name) AS FullName
FROM sys.tables t WITH (NOLOCK)
JOIN sys.schemas s WITH (NOLOCK) ON t.schema_id = s.schema_id
JOIN sys.partitions p WITH (NOLOCK) ON t.object_id = p.object_id
WHERE t.is_ms_shipped = 0 AND t.name <> '__EFMigrationsHistory'
GROUP BY s.name, t.name
HAVING SUM(CASE WHEN p.index_id IN (0, 1) THEN p.rows ELSE 0 END) > 0
ORDER BY s.name, t.name;";

        private const string AllUserTablesSql = @"
SELECT QUOTENAME(s.name) + '.' + QUOTENAME(t.name) AS FullName
FROM sys.tables t WITH (NOLOCK)
JOIN sys.schemas s WITH (NOLOCK) ON t.schema_id = s.schema_id
WHERE t.is_ms_shipped = 0 AND t.name <> '__EFMigrationsHistory'
ORDER BY s.name, t.name;";

        private const string AllColumnsSql = @"
SELECT QUOTENAME(s.name) + '.' + QUOTENAME(t.name) AS FullName, c.name
FROM sys.tables t WITH (NOLOCK)
JOIN sys.schemas s WITH (NOLOCK) ON t.schema_id = s.schema_id
JOIN sys.columns c WITH (NOLOCK) ON c.object_id = t.object_id
WHERE t.is_ms_shipped = 0 AND t.name <> '__EFMigrationsHistory' AND c.is_computed = 0
ORDER BY s.name, t.name, c.column_id;";

        private const string IdentityTablesSql = @"
SELECT QUOTENAME(s.name) + '.' + QUOTENAME(t.name) AS FullName
FROM sys.tables t WITH (NOLOCK)
JOIN sys.schemas s WITH (NOLOCK) ON t.schema_id = s.schema_id
WHERE t.is_ms_shipped = 0 AND EXISTS (SELECT 1 FROM sys.identity_columns ic WHERE ic.object_id = t.object_id);";

        private static async Task<List<TableSnapshot>> ReadPopulatedTablesAsync(
            string sourceConnStr, bool isLocalSource, HashSet<string>? excludedTables = null)
        {
            var csb = new SqlConnectionStringBuilder(sourceConnStr)
            {
                MultipleActiveResultSets = false,
                Pooling = isLocalSource,
                ConnectTimeout = isLocalSource ? 10 : 25
            };

            await using var conn = new SqlConnection(csb.ConnectionString);
            await conn.OpenAsync();

            var populated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            await using (var cmd = new SqlCommand(PopulatedTablesSql, conn) { CommandTimeout = 30 })
            await using (var r = await cmd.ExecuteReaderAsync())
            {
                while (await r.ReadAsync())
                {
                    string tbl = r.GetString(0);
                    if (excludedTables == null || !excludedTables.Contains(tbl))
                        populated.Add(tbl);
                }
            }

            var colsByTable = await ReadColumnsMapAsync(conn, null);
            var snapshots = new List<TableSnapshot>(populated.Count);

            foreach (var tbl in populated.OrderBy(t => t, StringComparer.OrdinalIgnoreCase))
            {
                if (!colsByTable.TryGetValue(tbl, out var cols) || cols.Count == 0) continue;

                string colSelect = string.Join(", ", cols.Select(c => $"[{c}]"));
                var dt = new DataTable();
                await using var readCmd = new SqlCommand($"SELECT {colSelect} FROM {tbl} WITH (NOLOCK)", conn) { CommandTimeout = 45 };
                using var da = new SqlDataAdapter(readCmd);
                da.Fill(dt);
                snapshots.Add(new TableSnapshot(tbl, cols, dt));
            }

            return snapshots;
        }

        private static async Task<(int TablesSynced, long RowsCopied)> ReplaceDestinationAtomicAsync(
            string destConnStr, List<TableSnapshot> snapshots, HashSet<string>? excludedTables = null)
        {
            await using var conn = new SqlConnection(destConnStr);
            await conn.OpenAsync();

            await using var tx = (SqlTransaction)await conn.BeginTransactionAsync();
            try
            {
                var allDestTables = new List<string>();
                await using (var cmd = new SqlCommand(AllUserTablesSql, conn, tx) { CommandTimeout = 30 })
                await using (var r = await cmd.ExecuteReaderAsync())
                {
                    while (await r.ReadAsync())
                        allDestTables.Add(r.GetString(0));
                }
                var syncDestTables = allDestTables
                    .Where(tbl => excludedTables == null || !excludedTables.Contains(tbl))
                    .ToList();

                var destCols = await ReadColumnsMapAsync(conn, tx);
                var identityTables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                await using (var cmd = new SqlCommand(IdentityTablesSql, conn, tx) { CommandTimeout = 30 })
                await using (var r = await cmd.ExecuteReaderAsync())
                {
                    while (await r.ReadAsync()) identityTables.Add(r.GetString(0));
                }

                // Batch disable FKs and clear destination tables in 1 round-trip instead of N sequential round-trips
                var prepSql = new StringBuilder();
                foreach (var tbl in allDestTables)
                    prepSql.AppendLine($"ALTER TABLE {tbl} NOCHECK CONSTRAINT ALL;");
                foreach (var tbl in syncDestTables)
                    prepSql.AppendLine($"DELETE FROM {tbl};");
                if (prepSql.Length > 0)
                {
                    await using var prepCmd = new SqlCommand(prepSql.ToString(), conn, tx) { CommandTimeout = 120 };
                    await prepCmd.ExecuteNonQueryAsync();
                }

                int tablesSynced = 0;
                long rowsCopied = 0;

                foreach (var snap in snapshots)
                {
                    if (!destCols.TryGetValue(snap.QuotedTableName, out var dstCols)) continue;
                    var sharedCols = dstCols.Where(c => snap.Columns.Contains(c, StringComparer.OrdinalIgnoreCase)).ToList();
                    if (sharedCols.Count == 0 || snap.Rows.Rows.Count == 0) continue;

                    bool hasId = identityTables.Contains(snap.QuotedTableName);
                    var bulkOpts = hasId ? SqlBulkCopyOptions.KeepIdentity : SqlBulkCopyOptions.Default;
                    using var bulk = new SqlBulkCopy(conn, bulkOpts, tx)
                    {
                        DestinationTableName = snap.QuotedTableName,
                        BatchSize = 500,
                        BulkCopyTimeout = 120
                    };
                    foreach (var col in sharedCols)
                        bulk.ColumnMappings.Add(col, col);
                    await bulk.WriteToServerAsync(snap.Rows);

                    tablesSynced++;
                    rowsCopied += snap.Rows.Rows.Count;
                }

                // Batch re-enable FKs cleanly and reseed identity counters in 1 round-trip
                var postSql = new StringBuilder();
                foreach (var tbl in allDestTables)
                    postSql.AppendLine($"ALTER TABLE {tbl} WITH CHECK CHECK CONSTRAINT ALL;");
                foreach (var snap in snapshots)
                {
                    if (snap.Rows.Rows.Count > 0 && identityTables.Contains(snap.QuotedTableName))
                        postSql.AppendLine($"DBCC CHECKIDENT ('{snap.QuotedTableName.Replace("'", "''")}', RESEED);");
                }
                if (postSql.Length > 0)
                {
                    await using var postCmd = new SqlCommand(postSql.ToString(), conn, tx) { CommandTimeout = 120 };
                    await postCmd.ExecuteNonQueryAsync();
                }

                await tx.CommitAsync();
                return (tablesSynced, rowsCopied);
            }
            catch
            {
                try { await tx.RollbackAsync(); } catch { }
                throw;
            }
        }

        private static async Task<Dictionary<string, List<string>>> ReadColumnsMapAsync(SqlConnection conn, SqlTransaction? tx)
        {
            var map = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            await using var cmd = tx == null
                ? new SqlCommand(AllColumnsSql, conn) { CommandTimeout = 30 }
                : new SqlCommand(AllColumnsSql, conn, tx) { CommandTimeout = 30 };
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                string tbl = r.GetString(0);
                if (!map.TryGetValue(tbl, out var cols))
                {
                    cols = new List<string>();
                    map[tbl] = cols;
                }
                cols.Add(r.GetString(1));
            }
            return map;
        }
    }
}
