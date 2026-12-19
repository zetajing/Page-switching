using System.Collections.Specialized;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Page_switching;

internal static class AppSettings
{
    private static readonly object Sync = new();
    private static readonly JsonNodeOptions NodeOptions = new() { PropertyNameCaseInsensitive = true };
    private static readonly JsonSerializerOptions WriteOptions = new(JsonSerializerOptions.Default)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
    private static JsonObject? _settings;

    internal static string FilePath => ProgramDataPaths.InProgramDirectory("appsettings.json");

    // 启动时检查 EXE 同目录的配置，读取成功后再启动 ADS。
    internal static void Initialize()
    {
        lock (Sync)
        {
            _settings = ReadFile();
        }
    }

    internal static string? Read(string key)
    {
        lock (Sync)
        {
            JsonObject settings = GetCurrentSettings();
            JsonValue? value = settings[key] as JsonValue;
            return value?.ToString();
        }
    }

    internal static double ReadAxisHomeOffset(int axis_number)
    {
        string? value = Read($"Axis{axis_number}HomeOffset");
        if (value is null)
        {
            // 兼容没有偏移字段的旧配置。已填写但格式错误时不能当作零偏移。
            return 0;
        }

        bool is_number = double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double home_offset);
        if (!is_number || !double.IsFinite(home_offset))
        {
            throw new InvalidDataException($"轴 {axis_number} 的原点偏移须是有限数值。");
        }

        return home_offset;
    }

    internal static void SaveAxisHomeOffset(int axis_number, double home_offset)
    {
        if (!double.IsFinite(home_offset))
        {
            throw new ArgumentOutOfRangeException(nameof(home_offset));
        }

        Save(($"Axis{axis_number}HomeOffset", home_offset));
    }

    // ADS 启动保留同一份参数快照；单项读取直接使用 Read。
    internal static NameValueCollection GetSettings()
    {
        lock (Sync)
        {
            var snapshot = new NameValueCollection();
            foreach (var (key, value) in GetCurrentSettings())
            {
                snapshot[key] = (value as JsonValue)?.ToString();
            }

            return snapshot;
        }
    }

    internal static string Save(params (string Key, object Value)[] values)
    {
        lock (Sync)
        {
            // 从磁盘重新读取，避免用启动时的缓存覆盖其他页面或人工修改的字段。
            JsonObject settings = ReadFile();
            foreach (var (key, value) in values)
            {
                settings[key] = JsonSerializer.SerializeToNode(value);
            }

            // 写入成功后才更新内存。已交给 ADS 客户端的启动快照仍保持不变。
            WriteFile(settings);
            _settings = settings;
            return FilePath;
        }
    }

    // 调用方已持有 Sync 锁，单项读取和配置快照共用同一份缓存。
    private static JsonObject GetCurrentSettings()
    {
        if (_settings is not null)
        {
            return _settings;
        }

        if (File.Exists(FilePath))
        {
            _settings = ReadFile();
        }
        else
        {
            // Designer 可在缺少配置时预览。正式启动由 Initialize 直接读取文件，缺失时会报错。
            _settings = new JsonObject(NodeOptions);
        }

        return _settings;
    }

    private static JsonObject ReadFile()
    {
        string json = File.ReadAllText(FilePath);
        JsonNode? root = JsonNode.Parse(json, NodeOptions);
        if (root is not JsonObject settings)
        {
            throw new InvalidDataException("appsettings.json 的根节点必须是 JSON 对象。");
        }

        return settings;
    }

    // 先写同目录临时文件，再替换正式文件，防止中途写入失败破坏原配置。
    private static void WriteFile(JsonObject settings)
    {
        var temporaryPath = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            string json = settings.ToJsonString(WriteOptions);
            File.WriteAllText(temporaryPath, json + Environment.NewLine);
            File.Move(temporaryPath, FilePath, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }
}
