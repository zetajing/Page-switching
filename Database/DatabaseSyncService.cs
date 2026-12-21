using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using InduLink.Storage;

namespace Page_switching;

// 使用Total的存储接口逐批补传；本地游标仅在DLL确认写入成功后推进。
internal sealed class DatabaseSyncService
{
    private const int SYNC_DELAY_MS = 5000;
    private const int STOP_WAIT_SECONDS = 2;
    private const int BATCH_SIZE = 200;
    private const string SYNC_COMPLETED = "已同步";

    internal static DatabaseSyncService Shared { get; } = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Func<int, string, IInduLinkHistoryStore> _open;
    private readonly Func<bool> _enabled;
    private readonly Func<string> _connection;
    internal string MonitoringRoot { get; set; } = ProgramDataPaths.InProgramDirectory("AxisMonitoring");
    private Task _worker = Task.CompletedTask;
    internal string Status { get; private set; } = "数据库未启用，本地文件继续保存。";
    internal DateTimeOffset? LastSuccess { get; private set; }

    internal DatabaseSyncService(Func<int, string, IInduLinkHistoryStore>? open = null,
        Func<bool>? enabled = null, Func<string>? connection = null)
    {
        _open = open ?? DatabaseStore.Open;
        _enabled = enabled ?? (() => DatabaseStore.Enabled);
        _connection = connection ?? (() => DatabaseStore.ConnectionString);
    }

    internal void Start()
    {
        // 多次进入主窗体时只保留一个后台同步循环。
        if (!_worker.IsCompleted)
        {
            return;
        }

        _worker = Task.Run(LoopAsync);
    }

    private async Task LoopAsync()
    {
        while (!_lifetime.IsCancellationRequested)
        {
            try
            {
                // 启动后先等 5 秒。每轮结束后再等 5 秒，不让慢查询造成任务堆积。
                await Task.Delay(SYNC_DELAY_MS, _lifetime.Token).ConfigureAwait(false);
                await SynchronizeAsync(_lifetime.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                Status = "同步失败，本地记录已保留：" + ex.Message;
            }
        }
    }

    internal async Task StopAsync()
    {
        _lifetime.Cancel();
        try
        {
            // 限制主窗体等待时间，超时并不表示底层 SQL 调用已经退出。
            await _worker.WaitAsync(TimeSpan.FromSeconds(STOP_WAIT_SECONDS)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("数据库有界退出：" + ex.Message);
        }
    }

    // 定时补传、页面立即同步、采集结束后的同步共用一把锁。
    internal async Task<int> SynchronizeAsync(CancellationToken token = default)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, _lifetime.Token);
        token = linked.Token;
        await _gate.WaitAsync(token).ConfigureAwait(false);
        var stores = new List<IInduLinkHistoryStore>();
        try
        {
            if (!_enabled())
            {
                Status = "数据库未启用，本地文件继续保存。";
                return 0;
            }

            Status = "正在同步本地归档……";
            string connection = _connection();
            string destination = GetDestinationKey(connection);
            string cursor_root = Path.Combine(
                DatabaseArchive.Root, "sync", destination);
            Directory.CreateDirectory(cursor_root);

            // 迁移过的文件仍按原路径识别，避免搬目录后重复入库。
            string archive_identity = DatabaseArchive.IdentityRoot;
            string monitoring_identity = MonitoringRoot;
            if (archive_identity != Path.GetFullPath(DatabaseArchive.Root))
            {
                monitoring_identity = Path.Combine(Path.GetDirectoryName(archive_identity)!, "AxisMonitoring");
            }

            // 先打开并初始化全部表。任何一张表失败，都不会开始写入归档文件。
            for (int kind = 0; kind < DatabaseStore.Names.Length; kind++)
            {
                IInduLinkHistoryStore store = _open(kind, connection);
                stores.Add(store);
                await store.InitializeAsync(token).ConfigureAwait(false);
            }

            var round = new SyncRound(stores, cursor_root, token);
            await round.SyncFilesAsync(archive_identity, MonitoringRoot, monitoring_identity, destination);

            if (round.Failures == 0)
            {
                DateTimeOffset completed_at = DateTimeOffset.Now;
                Status = $"同步完成：{round.Count}条记录或归档任务；{completed_at:HH:mm:ss}";
                LastSuccess = completed_at;
            }
            else
            {
                Status = $"已同步{round.Count}项，{round.Failures}项待重试：{round.LastError}";
            }
            return round.Count;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            Status = "同步已取消，本地记录已保留。";
            throw;
        }
        catch (Exception ex)
        {
            Status = "同步失败，本地记录已保留：" + ex.Message;
            throw;
        }
        finally
        {
            try
            {
                foreach (var store in stores)
                {
                    store.Dispose();
                }
            }
            finally
            {
                _gate.Release();
            }
        }
    }

    // 只使用服务器和数据库名称生成同步目录。更改密码不会重放整库。
    private static string GetDestinationKey(string connection)
    {
        var target =
            new System.Data.SqlClient.SqlConnectionStringBuilder(
                connection);
        string server_and_database =
            target.DataSource + "|" + target.InitialCatalog;
        return Hash(server_and_database);
    }

    // 一轮只使用本轮打开的表和进度目录。切换数据库后下一轮重新创建，不复用旧进度。
    private sealed class SyncRound
    {
        private readonly List<IInduLinkHistoryStore> _stores;
        private readonly string _cursor_root;
        private readonly CancellationToken _token;
        internal int Count { get; private set; }
        internal int Failures { get; private set; }
        internal string? LastError { get; private set; }

        internal SyncRound(List<IInduLinkHistoryStore> stores, string cursor_root, CancellationToken token)
        {
            _stores = stores;
            _cursor_root = cursor_root;
            _token = token;
        }

        internal async Task SyncFilesAsync(string archive_identity, string monitoring_root,
            string monitoring_identity, string destination)
        {
            foreach (string path in Files(Path.Combine(DatabaseArchive.Root, "operations"), "*.jsonl"))
            {
                await ImportAsync(path, () => SyncOperationsAsync(path, archive_identity));
            }

            foreach (string path in Files(Path.Combine(DatabaseArchive.Root, "waves"), "*.json"))
            {
                await ImportAsync(path, () => SyncWaveFileAsync(path, archive_identity));
            }

            foreach (string path in Files(Path.Combine(DatabaseArchive.Root, "runs"), "*.json"))
            {
                await ImportAsync(path, () => SyncRunAsync(path, archive_identity));
            }

            foreach (string path in Files(monitoring_root, "summary.json", SearchOption.AllDirectories))
            {
                await ImportAsync(path, () => SyncMonitorAsync(path, monitoring_root, monitoring_identity));
            }

            foreach (WaveCaptureManifest manifest in WaveDataWorkspace.Shared.ListSessions())
            {
                if (!ShouldSyncSession(manifest, destination))
                {
                    continue;
                }
                await ImportAsync(manifest.CsvPath, () => SyncSensorAsync(manifest, destination));
            }
        }

        private static bool ShouldSyncSession(WaveCaptureManifest manifest, string destination)
        {
            if (manifest.EndedAt is null)
            {
                return false;
            }

            // 旧版本只写过任务索引，或本次换了目标库，仍须补传明细。
            bool has_synced_details =
                manifest.SyncStatus == SYNC_COMPLETED
                && manifest.DatabaseDetailVersion >= 1;
            return !has_synced_details || manifest.DatabaseTarget != destination;
        }

        // 普通失败只影响当前文件，取消请求则结束整轮。
        private async Task ImportAsync(string path, Func<Task> save)
        {
            _token.ThrowIfCancellationRequested();
            try
            {
                await save().ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (_token.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Failures++;
                LastError = Path.GetFileName(path) + "：" + ex.Message;
            }
        }

        private async Task SyncOperationsAsync(string path, string archive_identity)
        {
            string source = Path.Combine(archive_identity, Path.GetRelativePath(DatabaseArchive.Root, path));
            string marker = Path.Combine(_cursor_root, Hash(source) + ".lines");
            int offset = 0;
            if (File.Exists(marker))
            {
                string saved_lines = await File.ReadAllTextAsync(marker, _token).ConfigureAwait(false);
                offset = int.Parse(saved_lines);
            }

            var store = _stores[DatabaseStore.OPERATIONS];
            string id = Hash(Environment.MachineName + "|" + source);
            // 无已确认行数时重建该小时，避免旧分批边界留下重复记录。
            if (offset == 0)
            {
                await store.DeleteAsync(new HistoryQueryFilter { DeviceId = id }, _token).ConfigureAwait(false);
            }

            while (true)
            {
                var items = DatabaseArchive.ReadOperations(path, offset, BATCH_SIZE);
                if (items.Count == 0)
                {
                    return;
                }

                string batch = "batch/" + offset.ToString("D10") + "/";
                var records = new List<InduLinkDataRecord>(items.Count);
                foreach (var item in items)
                {
                    string run_id = item.RunId?.ToString("N") ?? "general";
                    records.Add(DatabaseStore.JsonRecord(id, batch + run_id, item.At, item));
                }

                // 先确认整批写入，再保存行数。中途失败时，下轮从上次确认的位置重放。
                await DatabaseStore.ReplaceBatchAsync(store, id, batch, records, _token, prefix: true).ConfigureAwait(false);
                offset += items.Count;
                await WriteMarkerAsync(marker, offset.ToString(), _token).ConfigureAwait(false);
                Count += items.Count;
            }
        }

        private async Task SyncWaveFileAsync(string path, string archive_identity)
        {
            string source = Path.Combine(archive_identity, Path.GetRelativePath(DatabaseArchive.Root, path));
            string json = await File.ReadAllTextAsync(path, _token).ConfigureAwait(false);
            await SaveIfChangedAsync(source, json, async () =>
            {
                var data = Read<DatabaseWaveData>(json);
                string binary = Path.ChangeExtension(path, ".bin");
                var blocks = DatabaseStore.PointBlocks(data, binary);
                await WriteStreamAsync(DatabaseStore.POINT_BLOCKS, data.DataId, blocks);
                await SaveMetadataAsync(DatabaseStore.WAVE_FILES, data.DataId, data.CreatedAt, data).ConfigureAwait(false);
            });
        }

        private async Task SyncRunAsync(string path, string archive_identity)
        {
            string source = Path.Combine(archive_identity, Path.GetRelativePath(DatabaseArchive.Root, path));
            string json = await File.ReadAllTextAsync(path, _token).ConfigureAwait(false);
            await SaveIfChangedAsync(source, json, async () =>
            {
                var run = Read<DatabaseWaveRun>(json);
                string id = run.RunId.ToString("N");
                await SaveMetadataAsync(DatabaseStore.WAVE_RUNS, id, run.StartedAt, run).ConfigureAwait(false);
            });
        }

        private async Task SyncMonitorAsync(string path, string monitoring_root, string monitoring_identity)
        {
            string json = await File.ReadAllTextAsync(path, _token).ConfigureAwait(false);
            var report = Read<AxisMonitoringReport>(json);
            if (report.EndedAt is null)
            {
                return;
            }

            string source = Path.Combine(monitoring_identity, Path.GetRelativePath(monitoring_root, path));
            // 只读一次报告，保证入库内容与本地完成标记对应同一份 JSON。
            await SaveIfChangedAsync(source, json, async () =>
            {
                string id = report.RunId.ToString("N");
                string csv = Path.Combine(Path.GetDirectoryName(path)!, "samples.csv");
                var samples = DatabaseStore.AxisRecords(report.RunId, csv);
                await WriteStreamAsync(DatabaseStore.AXIS_FEEDBACK, id, samples);
                await SaveMetadataAsync(DatabaseStore.MONITOR_REPORTS, id, report.StartedAt, report).ConfigureAwait(false);
            });
        }

        private async Task SyncSensorAsync(WaveCaptureManifest manifest, string destination)
        {
            try
            {
                // 明细和索引都写入成功后，才允许把本地任务标记为已同步。
                string id = manifest.SessionId.ToString("N");
                var samples = DatabaseStore.SensorRecords(manifest);
                await WriteStreamAsync(DatabaseStore.SENSOR_SAMPLES, id, samples);
                var metadata = new
                {
                    manifest.SessionId,
                    manifest.RunId,
                    manifest.StartedAt,
                    manifest.EndedAt,
                    manifest.DeviceAddress,
                    manifest.SampleRateHz,
                    manifest.CalibrationVersion,
                    manifest.Channels,
                    manifest.SampleCount,
                    manifest.CsvPath,
                    manifest.IsLegacyImport,
                    DataRecorded = true
                };
                await SaveMetadataAsync(DatabaseStore.SENSOR_SESSIONS, id, manifest.StartedAt, metadata).ConfigureAwait(false);
                WaveDataWorkspace.Shared.MarkDatabaseSync(manifest, null, destination);
                Count++;
            }
            catch (Exception ex)
            {
                WaveDataWorkspace.Shared.MarkDatabaseSync(manifest, ex.Message, destination);
                throw;
            }
        }

        private Task SaveMetadataAsync(int kind, string id, DateTimeOffset timestamp, object metadata)
        {
            var record = DatabaseStore.JsonRecord(id, "metadata", timestamp, metadata);
            return DatabaseStore.ReplaceBatchAsync(_stores[kind], id, "metadata", new[] { record }, _token);
        }

        private async Task SaveIfChangedAsync(string source, string json, Func<Task> save)
        {
            string stamp = Hash(json);
            string marker = Path.Combine(_cursor_root, Hash(source) + ".stamp");
            if (File.Exists(marker))
            {
                string previous_stamp = await File.ReadAllTextAsync(marker, _token).ConfigureAwait(false);
                if (previous_stamp == stamp)
                {
                    return;
                }
            }

            await save().ConfigureAwait(false);
            await WriteMarkerAsync(marker, stamp, _token).ConfigureAwait(false);
            Count++;
        }

        // 按批读取并写入，内存只保留当前批次，最后不足 200 条也要提交。
        private async Task WriteStreamAsync(int kind, string id, IEnumerable<InduLinkDataRecord> records)
        {
            var batch = new List<InduLinkDataRecord>(BATCH_SIZE);
            int offset = 0;
            foreach (var record in records)
            {
                _token.ThrowIfCancellationRequested();
                batch.Add(record);
                if (batch.Count == BATCH_SIZE)
                {
                    await WriteBatchAsync(kind, id, offset, batch);
                    offset += batch.Count;
                    batch.Clear();
                }
            }

            if (batch.Count > 0)
            {
                await WriteBatchAsync(kind, id, offset, batch);
                batch.Clear();
            }
        }

        private async Task WriteBatchAsync(int kind, string id, int offset, List<InduLinkDataRecord> batch)
        {
            // 起始偏移决定批次地址，重试时覆盖同一批。
            string address =
                "batch/" + offset.ToString("D10");

            foreach (InduLinkDataRecord record in batch)
            {
                // 重试使用同一个地址，替换同一批而不是追加重复数据。
                record.Address = address;
            }
            await DatabaseStore.ReplaceBatchAsync(_stores[kind], id, address, batch, _token).ConfigureAwait(false);
        }
    }

    private static IEnumerable<string> Files(
        string path,
        string pattern,
        SearchOption option = SearchOption.TopDirectoryOnly)
    {
        if (!Directory.Exists(path))
        {
            return Array.Empty<string>();
        }

        return Directory.EnumerateFiles(path, pattern, option);
    }

    private static T Read<T>(string json)
    {
        return JsonSerializer.Deserialize<T>(json)
            ?? throw new InvalidDataException("归档内容为空。");
    }

    private static string Hash(string text)
    {
        byte[] bytes =
            Encoding.UTF8.GetBytes(text);
        byte[] digest = SHA256.HashData(bytes);
        return Convert.ToHexString(digest);
    }
    private static async Task WriteMarkerAsync(string path, string text, CancellationToken token)
    {
        string temporary = path + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporary, text, token).ConfigureAwait(false);
            File.Move(temporary, path, true);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }
    }
}
