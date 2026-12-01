using System.Collections.Specialized;

namespace Page_switching;

// 手动轴命令的符号映射及启动配置，和服务实现分开阅读。
public sealed class AxisSymbolMap
{
    public string EnableCommand { get; init; } = string.Empty;
    public string ResetAlarmCommand { get; init; } = string.Empty;
    public string HomeCommand { get; init; } = string.Empty;
    public string StopCommand { get; init; } = string.Empty;
    public string JogSpeedCommand { get; init; } = string.Empty;
    public string JogPositiveCommand { get; init; } = string.Empty;
    public string JogNegativeCommand { get; init; } = string.Empty;
}

public sealed class AxisServiceOptions
{
    public string AmsNetId { get; init; } = string.Empty;
    public int AdsPort { get; init; } = 851;
    public int ConnectTimeoutMilliseconds { get; init; } = 10000;
    public int OperationTimeoutMilliseconds { get; init; } = 5000;
    public int RefreshIntervalMilliseconds { get; init; } = 100;
    public ushort ControlStationCode { get; init; } // 0 未配置；1 中心；2 本地；3 远程。
    public string SnapshotSymbol { get; init; } = "GVL_HMI.stMonitor"; // 与机器监控共用反馈结构体地址。
    public string Unit { get; init; } = "原始单位"; // 未确认机械换算，显示原始反馈，不标成角度。
    // 仅用于位置条刻度；真实运动限值读取 PLC aConfig，不使用这里的显示范围。
    public double MinimumPosition { get; init; } = -20;
    public double MaximumPosition { get; init; } = 20;
    public IReadOnlyList<AxisSymbolMap> AxisSymbols { get; init; } = Array.Empty<AxisSymbolMap>();

    // ADS 连接取运行配置，手动命令默认指向本站在 PLC 的四轴命令区。
    public static AxisServiceOptions FromConfiguration(NameValueCollection? settings = null)
    {
        if (settings == null)
        {
            settings = AppSettings.GetSettings();
        }
        var station = ControlStationIdentity.Parse(settings["ControlStationIdentity"]);
        ushort stationCode = ControlStationIdentity.GetPlcCode(station);
        var symbols = new AxisSymbolMap[4];
        for (var axisNumber = 1; axisNumber <= 4; axisNumber++)
        {
            symbols[axisNumber - 1] = ReadAxisSymbols(settings, stationCode, axisNumber);
        }

        return new AxisServiceOptions
        {
            ControlStationCode = stationCode,
            SnapshotSymbol = settings["AdsMonitorSnapshot"] ?? "GVL_HMI.stMonitor",
            AmsNetId = settings["AdsAmsNetId"] ?? "",
            AdsPort = Convert.ToInt32(settings["AdsPort"] ?? "851"),
            ConnectTimeoutMilliseconds = Convert.ToInt32(settings["AdsConnectTimeoutMs"] ?? "10000"),
            OperationTimeoutMilliseconds = Convert.ToInt32(settings["AdsOperationTimeoutMs"] ?? "5000"),
            RefreshIntervalMilliseconds = Convert.ToInt32(settings["AdsRefreshIntervalMs"] ?? "100"),
            Unit = settings["AxisUnit"] ?? "原始单位",
            MinimumPosition = Convert.ToDouble(settings["AxisMinimum"] ?? "-20",
                System.Globalization.CultureInfo.InvariantCulture),
            MaximumPosition = Convert.ToDouble(settings["AxisMaximum"] ?? "20",
                System.Globalization.CultureInfo.InvariantCulture),
            AxisSymbols = symbols
        };
    }

    private static AxisSymbolMap ReadAxisSymbols(NameValueCollection settings, ushort stationCode, int axisNumber)
    {
        // 本站身份缺失或无效时，默认和自定义的命令都不能发送。
        if (stationCode == 0)
        {
            return new AxisSymbolMap();
        }

        string stationNumber = stationCode.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string axis = axisNumber.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string mailbox = $"GVL_control.aStation[{stationNumber}].aAxis[{axis}]";

        string ReadCommand(string name, string plcMember)
        {
            string key = $"AdsAxis{axis}{name}";
            string? configured = settings[key];
            // 只有缺少键时才生成地址。已有地址和显式留空禁用的设置均优先。
            if (configured is null && !settings.AllKeys.Contains(key, StringComparer.OrdinalIgnoreCase))
            {
                return $"{mailbox}.{plcMember}";
            }
            return configured?.Replace("{station}", stationNumber) ?? "";
        }

        return new AxisSymbolMap
        {
            EnableCommand = ReadCommand(nameof(AxisSymbolMap.EnableCommand), "xStart"),
            ResetAlarmCommand = ReadCommand(nameof(AxisSymbolMap.ResetAlarmCommand), "reset"),
            HomeCommand = ReadCommand(nameof(AxisSymbolMap.HomeCommand), "gohome"),
            StopCommand = ReadCommand(nameof(AxisSymbolMap.StopCommand), "xStop"),
            JogSpeedCommand = ReadCommand(nameof(AxisSymbolMap.JogSpeedCommand), "lrJogSpeed"),
            JogPositiveCommand = ReadCommand(nameof(AxisSymbolMap.JogPositiveCommand), "jogz"),
            JogNegativeCommand = ReadCommand(nameof(AxisSymbolMap.JogNegativeCommand), "jogf")
        };
    }
}
