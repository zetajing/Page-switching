using System.Collections.Specialized;
using System.Globalization;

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
    // 连接超时用于建连，操作超时用于单次通信，刷新间隔用于界面轮询。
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

    // ADS 连接参数和四根轴的变量地址都来自程序的运行配置。
    public static AxisServiceOptions FromConfiguration(NameValueCollection? settings = null)
    {
        if (settings == null)
        {
            settings = AppSettings.GetSettings();
        }
        var station = ControlStationIdentity.Parse(settings["ControlStationIdentity"]);
        ushort stationCode = ControlStationIdentity.GetPlcCode(station);
        // 配置键使用轴号 1～4，命令发送时用下标 0～3 查找对应地址。
        var symbols = new AxisSymbolMap[4];
        for (int index = 0; index < symbols.Length; index++)
        {
            int axis_number = index + 1;
            symbols[index] = ReadAxisSymbols(settings, stationCode, axis_number);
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
                CultureInfo.InvariantCulture),
            MaximumPosition = Convert.ToDouble(settings["AxisMaximum"] ?? "20",
                CultureInfo.InvariantCulture),
            AxisSymbols = symbols
        };
    }

    private static AxisSymbolMap ReadAxisSymbols(NameValueCollection settings, ushort station_code, int axis_number)
    {
        // 未配置本站身份时仍可读取监控数据，但所有命令地址都保持为空。
        if (station_code == 0)
        {
            return new AxisSymbolMap();
        }

        string prefix = $"AdsAxis{axis_number}";
        string station_number = station_code.ToString(CultureInfo.InvariantCulture);
        return new AxisSymbolMap
        {
            EnableCommand = ReadCommandSymbol(settings, prefix + "EnableCommand", station_number),
            ResetAlarmCommand = ReadCommandSymbol(settings, prefix + "ResetAlarmCommand", station_number),
            HomeCommand = ReadCommandSymbol(settings, prefix + "HomeCommand", station_number),
            StopCommand = ReadCommandSymbol(settings, prefix + "StopCommand", station_number),
            JogSpeedCommand = ReadCommandSymbol(settings, prefix + "JogSpeedCommand", station_number),
            JogPositiveCommand = ReadCommandSymbol(settings, prefix + "JogPositiveCommand", station_number),
            JogNegativeCommand = ReadCommandSymbol(settings, prefix + "JogNegativeCommand", station_number)
        };
    }

    // 轴号决定读取哪条配置，{station} 占位符决定写入 PLC 的哪个控制站。
    private static string ReadCommandSymbol(NameValueCollection settings, string key, string station_number)
    {
        string symbol = settings[key] ?? string.Empty;
        return symbol.Replace("{station}", station_number);
    }
}
