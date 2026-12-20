using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Page_switching;

// 每条操作日志保留用户、控制站和运行号，便于数据库同步后追溯来源。
internal sealed record DatabaseOperation(Guid Id, DateTimeOffset At,
    string UserName, ushort Station, Guid? RunId, string Page, string Message);
internal sealed record DatabaseWaveData(string DataId, string FileName, int PointCount, double SampleTime, DateTimeOffset CreatedAt);
internal sealed record DatabaseWaveRun(Guid RunId, string? DataId, Guid? MonitorRunId, string UserName, ushort Station,
    uint Sequence, DateTimeOffset StartedAt, DateTimeOffset? EndedAt, string Status, string? Error);

// 本地归档只负责文件，不访问SQL；数据库离线时仍保留可重放的数据。
internal static class DatabaseArchive
{
    private const int POINT_BUFFER_BYTES = 65536;
    private const string OPERATIONS_FOLDER = "operations";
    private const string WAVES_FOLDER = "waves";
    private const string RUNS_FOLDER = "runs";
    private static readonly object Gate = new();
    private static volatile bool _active;
    private static string _user = "未登录";
    private static ushort _station;
    private static Guid? _runId;
    internal static string Root { get; set; } = ProgramDataPaths.InProgramDirectory("DatabaseArchive");
    // 兼容此前版本已搬入程序目录的归档；标识文件只在当前归档目录内读取。
    internal static string IdentityRoot
    {
        get
        {
            var origin = Path.Combine(Root, "legacy-source.txt");
            return File.Exists(origin) ? File.ReadAllText(origin) : Path.GetFullPath(Root);
        }
    }
    internal static string? LastError { get; private set; }

    internal static void Start(string user, ushort station)
    {
        lock (Gate)
        {
            _user = user;
            _station = station;
            _runId = null;
            _active = true;
            LastError = null;
        }
    }

    internal static void RecordOperation(DateTimeOffset at, string page, string message)
    {
        // 数据库自身错误只留在原操作日志中，防止失败日志反复产生入库任务。
        if (page == "数据库") return;
        lock (Gate)
        {
            if (!_active) return;
            try
            {
                // 按 UTC 小时分文件。每条操作占一行，补传按已确认的行数继续读取。
                string folder = Path.Combine(Root, OPERATIONS_FOLDER);
                Directory.CreateDirectory(folder);
                DateTimeOffset utc_time = at.ToUniversalTime();
                string file_name = utc_time.ToString("yyyyMMdd-HH", CultureInfo.InvariantCulture) + ".jsonl";
                string path = Path.Combine(folder, file_name);
                var item = new DatabaseOperation(Guid.NewGuid(), utc_time, _user, _station, _runId, page, message);
                string line = JsonSerializer.Serialize(item) + "\n";
                File.AppendAllText(path, line, new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                ReportError(ex);
            }
        }
    }

    // 保存已经解析/预检的点位，而不是再读取可能已被修改的原文件。
    internal static async Task<string?> SaveWaveDataAsync(double[] points, string name, CancellationToken token)
    {
        if (!_active) return null;
        string? temporary = null;
        try
        {
            string folder = Path.Combine(Root, WAVES_FOLDER);
            Directory.CreateDirectory(folder);
            temporary = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
            await WritePointFileAsync(temporary, points, token).ConfigureAwait(false);

            string content_id;
            await using (var stream = File.OpenRead(temporary))
            {
                byte[] digest = await SHA256.HashDataAsync(stream, token).ConfigureAwait(false);
                content_id = Convert.ToHexString(digest);
            }

            // 归档来源和点位内容共同决定编号。同一来源重复下发时保留首次归档时间。
            string source = Environment.MachineName + "|" + IdentityRoot;
            byte[] identity = Encoding.UTF8.GetBytes(source + "|" + content_id);
            string id = Convert.ToHexString(SHA256.HashData(identity));
            string target = Path.Combine(folder, id + ".bin");
            if (File.Exists(target))
            {
                File.Delete(temporary);
            }
            else
            {
                File.Move(temporary, target);
            }
            temporary = null;

            // 后台扫描 JSON 开始补传，因此要先保存完整的二进制点位文件。
            string metadata_path = Path.Combine(folder, id + ".json");
            if (!File.Exists(metadata_path))
            {
                var metadata = new DatabaseWaveData(id, name, points.Length,
                    WaveTrajectoryFile.SampleTime, DateTimeOffset.UtcNow);
                await SaveJsonAsync(metadata_path, metadata, token).ConfigureAwait(false);
            }
            return id;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            ReportError(ex);
            return null;
        }
        finally
        {
            if (temporary is not null)
            {
                try
                {
                    File.Delete(temporary);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    System.Diagnostics.Debug.WriteLine(ex);
                }
            }
        }
    }

    private static async Task WritePointFileAsync(string path, double[] points, CancellationToken token)
    {
        await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write,
            FileShare.None, POINT_BUFFER_BYTES, useAsync: true);
        var buffer = new byte[POINT_BUFFER_BYTES];
        int points_per_buffer = buffer.Length / sizeof(double);
        int offset = 0;
        while (offset < points.Length)
        {
            // offset 按点计数，BlockCopy 的起始位置和长度都按字节计算。
            int count = Math.Min(points_per_buffer, points.Length - offset);
            int byte_count = count * sizeof(double);
            Buffer.BlockCopy(points, offset * sizeof(double), buffer, 0, byte_count);
            await stream.WriteAsync(buffer.AsMemory(0, byte_count), token).ConfigureAwait(false);
            offset += count;
        }
    }

    internal static DatabaseWaveRun? BeginRun(string? dataId, Guid? monitorId, ushort station, uint sequence)
    {
        lock (Gate)
        {
            if (!_active) return null;
            var run = new DatabaseWaveRun(Guid.NewGuid(), dataId, monitorId, _user, station, sequence,
                DateTimeOffset.UtcNow, null, "等待PLC执行", null);
            try
            {
                SaveJsonAsync(RunPath(run.RunId), run, CancellationToken.None).GetAwaiter().GetResult();
                _runId = run.RunId;
                return run;
            }
            catch (Exception ex)
            {
                ReportError(ex);
                return null;
            }
        }
    }

    internal static void EndRun(DatabaseWaveRun? run, string status, string? error)
    {
        if (run is null) return;
        lock (Gate)
        {
            try
            {
                var completed = run with { EndedAt = DateTimeOffset.UtcNow, Status = status, Error = error };
                SaveJsonAsync(RunPath(run.RunId), completed, CancellationToken.None).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                ReportError(ex);
            }
            finally
            {
                // 旧任务结束时不能清除新任务的日志关联。
                if (_runId == run.RunId)
                {
                    _runId = null;
                }
            }
        }
    }

    internal static DatabaseWaveRun? AttachMonitor(DatabaseWaveRun? run, Guid monitorId)
    {
        if (run is null) return null;
        var linked = run with { MonitorRunId = monitorId };
        try
        {
            SaveJsonAsync(RunPath(run.RunId), linked, CancellationToken.None).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            ReportError(ex);
        }
        return linked;
    }

    internal static Guid? CurrentRunId
    {
        get
        {
            lock (Gate)
            {
                return _runId;
            }
        }
    }

    internal static IReadOnlyList<DatabaseOperation> ReadOperations(
        string path, int offset, int count)
    {
        lock (Gate)
        {
            var items = new List<DatabaseOperation>(count);
            IEnumerable<string> lines = File.ReadLines(path)
                .Skip(offset)
                .Take(count);
            foreach (string line in lines)
            {
                DatabaseOperation? item =
                    JsonSerializer.Deserialize<DatabaseOperation>(line);
                if (item is null)
                {
                    throw new InvalidDataException("日志归档为空。");
                }
                items.Add(item);
            }
            return items.ToArray();
        }
    }
    private static string RunPath(Guid id) => Path.Combine(Root, RUNS_FOLDER, id.ToString("N") + ".json");
    internal static async Task SaveJsonAsync<T>(string path, T value, CancellationToken token)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(value), token).ConfigureAwait(false);
            File.Move(temporary, path, true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
    // 归档失败只更新状态并记录日志，不把异常带回设备控制调用链。
    private static void ReportError(Exception ex)
    {
        LastError = "本地数据库归档失败：" + ex.Message;
        OperationJournal.Record("数据库", LastError);
    }
}
