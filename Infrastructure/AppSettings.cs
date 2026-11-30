using System.Collections.Specialized;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;

namespace Page_switching;

internal static class AppSettings
{
    private const string DefaultsResource = "Page_switching.appsettings.defaults.json";
    private const string LegacyPlcNetIdKey = "AdsTcpRouterRemoteNetId";
    private static readonly object Sync = new();
    private static readonly JsonNodeOptions NodeOptions = new() { PropertyNameCaseInsensitive = true };
    private static readonly JsonSerializerOptions WriteOptions = new(JsonSerializerOptions.Default)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
    private static JsonObject? _settings;

    internal static string FilePath => ProgramDataPaths.InProgramDirectory("appsettings.json");

    // 首次启动才生成配置。升级时保留同目录的旧参数，已有 JSON 直接读取。
    internal static void Initialize()
    {
        lock (Sync)
        {
            if (File.Exists(FilePath))
            {
                _settings = ReadFile();
                return;
            }

            var settings = ReadDefaults();
            ImportLegacySettings(settings);
            try
            {
                WriteFile(settings, overwrite: false);
                _settings = settings;
            }
            catch (IOException) when (File.Exists(FilePath))
            {
                // 另一个实例已生成文件时，读取已经保存的配置。
                _settings = ReadFile();
            }
        }
    }

    internal static string? Read(string key)
    {
        lock (Sync)
            return (Current[key] as JsonValue)?.ToString();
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
            var settings = File.Exists(FilePath) ? ReadFile() : Current.DeepClone().AsObject();
            foreach (var (key, value) in values)
                settings[key] = JsonSerializer.SerializeToNode(value);
            WriteFile(settings, overwrite: true);
            _settings = settings;
            return FilePath;
        }
    }

    // Designer 和离线检查可读取配置，无需生成文件。
    private static JsonObject Current =>
        _settings ??= File.Exists(FilePath) ? ReadFile() : ReadDefaults();

    private static JsonObject ReadFile() => JsonNode.Parse(File.ReadAllText(FilePath), NodeOptions) as JsonObject
        ?? throw new InvalidDataException("appsettings.json 的根节点必须是 JSON 对象。");

    private static JsonObject ReadDefaults()
    {
        using var stream = typeof(AppSettings).Assembly.GetManifestResourceStream(DefaultsResource)
            ?? throw new InvalidOperationException("缺少内置的 appsettings.defaults.json。");
        return JsonNode.Parse(stream, NodeOptions)!.AsObject();
    }

    private static void ImportLegacySettings(JsonObject settings)
    {
        var legacyPath = ProgramDataPaths.InProgramDirectory("Page switching.dll.config");
        if (!File.Exists(legacyPath)) return;

        var old = new NameValueCollection();
        foreach (var entry in XDocument.Load(legacyPath).Root?.Element("appSettings")?.Elements("add")
                     ?? Enumerable.Empty<XElement>())
        {
            if ((string?)entry.Attribute("key") is { } key && (string?)entry.Attribute("value") is { } value)
                old[key] = value;
        }

        // 旧 Router 目标只在旧文件没有填写共用目标时使用。
        old["AdsAmsNetId"] ??= old[LegacyPlcNetIdKey];
        old.Remove(LegacyPlcNetIdKey);
        foreach (string? key in old.AllKeys)
        {
            if (key is null || old[key] is not { } value) continue;
            var defaultValue = settings[key] as JsonValue;
            if (defaultValue?.TryGetValue<bool>(out _) == true && bool.TryParse(value, out var flag))
                settings[key] = flag;
            else if (defaultValue?.TryGetValue<double>(out _) == true &&
                     double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) &&
                     double.IsFinite(number))
                settings[key] = number;
            else
                settings[key] = value;
        }
    }

    // 先写同目录临时文件，再替换正式文件，防止中途写入失败破坏原配置。
    private static void WriteFile(JsonObject settings, bool overwrite)
    {
        var temporaryPath = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporaryPath, settings.ToJsonString(WriteOptions) + Environment.NewLine);
            File.Move(temporaryPath, FilePath, overwrite);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }
}
