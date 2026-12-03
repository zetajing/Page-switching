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
            _settings = ReadFile();
    }

    internal static string? Read(string key)
    {
        lock (Sync)
            return (Current[key] as JsonValue)?.ToString();
    }

    internal static double ReadAxisHomeOffset(int axis_number)
    {
        string? value = Read($"Axis{axis_number}HomeOffset");
        if (value is null) return 0; // 旧配置没有偏移字段时仍按零偏移回原。
        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture,
                out double home_offset) && double.IsFinite(home_offset)) return home_offset;
        throw new InvalidDataException($"轴 {axis_number} 的原点偏移须是有限数值。");
    }

    internal static void SaveAxisHomeOffset(int axis_number, double home_offset)
    {
        if (!double.IsFinite(home_offset))
            throw new ArgumentOutOfRangeException(nameof(home_offset));
        Save(($"Axis{axis_number}HomeOffset", home_offset));
    }

    // ADS 启动保留同一份参数快照；单项读取直接使用 Read。
    internal static NameValueCollection GetSettings()
    {
        lock (Sync)
        {
            var snapshot = new NameValueCollection();
            foreach (var (key, value) in Current)
                snapshot[key] = (value as JsonValue)?.ToString();
            return snapshot;
        }
    }

    // 每个页面只更新自己保存的字段，其他页面的配置和手工编辑都一起保留。
    internal static string Save(params (string Key, object Value)[] values)
    {
        lock (Sync)
        {
            var settings = ReadFile();
            foreach (var (key, value) in values)
                settings[key] = JsonSerializer.SerializeToNode(value);
            WriteFile(settings);
            _settings = settings;
            return FilePath;
        }
    }

    // Designer 可以在没有运行配置时预览页面。正式启动由 Initialize 检查文件。
    private static JsonObject Current =>
        _settings ??= File.Exists(FilePath) ? ReadFile() : new JsonObject(NodeOptions);

    private static JsonObject ReadFile() => JsonNode.Parse(File.ReadAllText(FilePath), NodeOptions) as JsonObject
        ?? throw new InvalidDataException("appsettings.json 的根节点必须是 JSON 对象。");

    // 先写同目录临时文件，再替换正式文件，防止中途写入失败破坏原配置。
    private static void WriteFile(JsonObject settings)
    {
        var temporaryPath = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporaryPath, settings.ToJsonString(WriteOptions) + Environment.NewLine);
            File.Move(temporaryPath, FilePath, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }
}
