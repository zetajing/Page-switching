using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Text.Json;
using InduLink.Abstractions;
using InduLink.Storage;

namespace Page_switching;

// 业务只负责归档与记录转换，建表、参数化SQL、事务写入和历史查询由Total的DLL执行。
internal static class DatabaseStore
{
    private const int CONNECT_TIMEOUT_SECONDS = 3;
    private const int COMMAND_TIMEOUT_SECONDS = 10;
    private const int POINTS_PER_BLOCK = 1000;
    private const int QUERY_ROW_LIMIT = 500;

    // 页面下拉框、SQL 表和补传目标共用同一组下标，顺序必须一致。
    internal const int OPERATIONS = 0;
    internal const int WAVE_FILES = 1;
    internal const int POINT_BLOCKS = 2;
    internal const int WAVE_RUNS = 3;
    internal const int AXIS_FEEDBACK = 4;
    internal const int SENSOR_SESSIONS = 5;
    internal const int SENSOR_SAMPLES = 6;
    internal const int MONITOR_REPORTS = 7;

    internal static readonly string[] Names =
    {
        "操作日志", "造波文件", "目标点位", "造波运行", "轴实际反馈", "传感器任务", "传感器数据", "超限报告"
    };

    private static readonly string[] Tables =
    {
        "WaveOperationHistory", "WaveFileHistory", "WavePointBlocks", "WaveRunHistory",
        "WaveAxisHistory", "WaveSensorSessionHistory", "WaveSensorHistory", "WaveMonitorReports"
    };

    internal static bool Enabled
    {
        get
        {
            return bool.TryParse(
                AppSettings.Read("DatabaseEnabled"),
                out bool enabled) && enabled;
        }
    }

    internal static string ConnectionString
    {
        get
        {
            string configured =
                AppSettings.Read("DatabaseConnectionString")
                ?? string.Empty;
            return Normalize(configured);
        }
    }
    internal static string Normalize(string text)
    {
        // JDBC URL 不能交给 .NET 驱动解析；提示可直接填写的格式，不回显账号密码。
        if (text.TrimStart().StartsWith(
            "jdbc:", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "请使用 .NET SQL Server 连接字符串，不支持 JDBC。" +
                "示例：Server=localhost;Database=WaveControl;" +
                "Integrated Security=False；账号和密码请在下方填写。");
        }

        var builder = new SqlConnectionStringBuilder(text)
        {
            ConnectTimeout = CONNECT_TIMEOUT_SECONDS
        };

        bool has_server = !string.IsNullOrWhiteSpace(
            builder.DataSource);
        bool has_database = !string.IsNullOrWhiteSpace(
            builder.InitialCatalog);
        if (!has_server || !has_database)
        {
            throw new InvalidOperationException(
                "请填写SQL Server服务器和数据库名称。");
        }

        return builder.ConnectionString;
    }
    internal static IInduLinkHistoryStore Open(int kind, string connectionString)
    {
        if (kind < 0 || kind >= Tables.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }
        return new SqlServerInduLinkDataStore(new SqlServerDataStoreOptions
        {
            ConnectionString = Normalize(connectionString),
            TableName = "dbo." + Tables[kind],
            CommandTimeoutSeconds = COMMAND_TIMEOUT_SECONDS
        });
    }
    internal static async Task InitializeAsync(string connectionString, CancellationToken token)
    {
        for (int kind = 0; kind < Tables.Length; kind++)
        {
            using var store = Open(kind, connectionString);
            await store.InitializeAsync(token).ConfigureAwait(false);
        }
    }

    internal static InduLinkDataRecord JsonRecord(string id, string address, DateTimeOffset at, object value,
        QualityStatus quality = QualityStatus.Good, ProtocolKind protocol = ProtocolKind.TwinCatAds) => new()
        {
            DeviceId = id,
            Address = address,
            Timestamp = at,
            Protocol = protocol,
            DataType = DataType.String,
            ValueText = JsonSerializer.Serialize(value),
            RawData = null!,
            Quality = quality,
            ErrorMessage = null!
        };

    // 同一批用固定地址标识。失败后本地记录不确认；下次先清理未确认批次再重放。
    // DLL的Delete和Write是两个事务，重试期间该批可能暂缺，查询须同时查看同步状态。
    internal static async Task ReplaceBatchAsync(IInduLinkDataStore store, string id, string batch,
        IReadOnlyCollection<InduLinkDataRecord> records, CancellationToken token, bool prefix = false)
    {
        // 日志地址还带有运行号，沿用包含匹配。其他类型按完整批次地址匹配。
        var filter = new HistoryQueryFilter
        {
            DeviceId = id,
            Address = batch,
            AddressMatchMode = prefix ? HistoryAddressMatchMode.Contains : HistoryAddressMatchMode.Exact
        };
        await store.DeleteAsync(filter, token).ConfigureAwait(false);
        if (records.Count > 0)
        {
            await store.WriteAsync(records, token).ConfigureAwait(false);
        }
    }

    internal static IEnumerable<InduLinkDataRecord> PointBlocks(DatabaseWaveData data, string binary)
    {
        using var stream = File.OpenRead(binary);
        long expected_bytes =
            (long)data.PointCount * sizeof(double);
        if (stream.Length != expected_bytes)
        {
            throw new InvalidDataException("点位归档长度不符。");
        }

        int offset = 0;
        while (offset < data.PointCount)
        {
            int count = Math.Min(POINTS_PER_BLOCK, data.PointCount - offset);
            int byte_count = count * sizeof(double);
            var bytes = new byte[byte_count];
            stream.ReadExactly(bytes);

            string address =
                "points/" + offset.ToString(
                    "D8", CultureInfo.InvariantCulture);
            var record = JsonRecord(
                data.DataId,
                address,
                data.CreatedAt,
                new
                {
                    FirstPoint = offset,
                    Count = count,
                    data.SampleTime
                });
            record.RawData = bytes;
            yield return record;
            offset += count;
        }
    }

    internal static IEnumerable<InduLinkDataRecord> AxisRecords(Guid id, string csv)
    {
        // 字段名与 DatabaseRows.AxisSamples 生成的行一一对应。
        string[] names =
        {
            "MonitorRunId", "SampleIndex", "ReadAt", "ReadMilliseconds", "Heartbeat", "Sequence",
            "Owner", "Running", "NcInvalid", "Outcome",
            "Axis1Position", "Axis1Speed", "Axis2Position", "Axis2Speed",
            "Axis3Position", "Axis3Speed", "Axis4Position", "Axis4Speed"
        };
        foreach (object[] row in DatabaseRows.AxisSamples(id, csv))
        {
            var values = new Dictionary<string, object?>();
            for (int index = 0; index < names.Length; index++)
            {
                values[names[index]] =
                    row[index] is DBNull ? null : row[index];
            }

            string outcome = (string)row[9];
            var quality = outcome == "有效完整样本" ? QualityStatus.Good : QualityStatus.Bad;
            yield return JsonRecord(id.ToString("N"), "axis/" + row[1], (DateTimeOffset)row[2], values, quality);
        }
    }

    internal static IEnumerable<InduLinkDataRecord> SensorRecords(WaveCaptureManifest manifest)
    {
        foreach (object[] row in DatabaseRows.SensorSamples(manifest))
        {
            var sample = new
            {
                manifest.SessionId,
                SampleIndex = row[1],
                Timestamp = row[2],
                Channel = row[3],
                RawCount = row[4] is DBNull ? null : row[4],
                CalibratedValue = row[5] is DBNull ? null : row[5],
                CalibrationVersion = row[6]
            };
            yield return JsonRecord(manifest.SessionId.ToString("N"), "sensor/" + sample.SampleIndex,
                (DateTimeOffset)sample.Timestamp, sample, protocol: ProtocolKind.TcpSocket);
        }
    }

    internal static async Task<DataTable> QueryAsync(int kind, DateTimeOffset from, DateTimeOffset to, string taskId, CancellationToken token)
    {
        if (to <= from) throw new InvalidOperationException("结束时间须晚于开始时间。");
        if (!Enabled) throw new InvalidOperationException("数据库未启用，请先由管理员保存数据库配置。");
        using var store = Open(kind, ConnectionString);
        string id = Guid.TryParse(taskId, out var guid) ? guid.ToString("N") : taskId.Trim();
        // 操作日志的任务号在记录地址里，其他表用设备编号字段保存任务号。
        bool is_operation_log = kind == OPERATIONS;
        bool is_point_query = kind == POINT_BLOCKS;
        var filter = new HistoryQueryFilter
        {
            FromTime = from,
            ToTime = to,
            DeviceId = is_operation_log ? "" : id,
            Address = is_operation_log ? id : "",
            AddressMatchMode = HistoryAddressMatchMode.Contains,
            MaxRows = is_point_query ? 1 : QUERY_ROW_LIMIT
        };
        var records = await store.QueryAsync(filter, token).ConfigureAwait(false);
        var table = new DataTable();
        if (!is_point_query)
        {
            table.Columns.Add("时间", typeof(DateTimeOffset));
            table.Columns.Add("任务编号");
            table.Columns.Add("记录地址");
            table.Columns.Add("质量");
            table.Columns.Add("内容JSON");
            foreach (var record in records)
            {
                table.Rows.Add(record.Timestamp, record.DeviceId, record.Address, record.Quality.ToString(), record.ValueText);
            }
            return table;
        }

        // 点位查询只取一个二进制块，按原始点号展开为多行。
        table.Columns.Add("点位编号");
        table.Columns.Add("点号", typeof(int));
        table.Columns.Add("时间秒", typeof(double));
        table.Columns.Add("目标位置", typeof(double));
        foreach (var record in records)
        {
            using var json = JsonDocument.Parse(record.ValueText);
            int first = json.RootElement.GetProperty("FirstPoint").GetInt32();
            int count = json.RootElement.GetProperty("Count").GetInt32();
            double period = json.RootElement.GetProperty("SampleTime").GetDouble();
            if (record.RawData is null || record.RawData.Length != count * sizeof(double))
            {
                throw new InvalidDataException("数据库点位块长度不符。");
            }

            for (int i = 0; i < count; i++)
            {
                int point_number = first + i;
                double time_seconds = point_number * period;
                double position = BitConverter.ToDouble(record.RawData, i * sizeof(double));
                table.Rows.Add(record.DeviceId, point_number, time_seconds, position);
            }
        }
        return table;
    }
}
