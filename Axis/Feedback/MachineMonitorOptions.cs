using System.Collections.Specialized;

namespace Page_switching;

/// <summary>机器监控只读客户端的连接目标和超时设置，时间单位均为毫秒。</summary>
public sealed class MachineMonitorOptions
{
    private const int DEFAULT_REFRESH_TIMEOUT_MS = 3000;

    public string AmsNetId { get; init; } = string.Empty;
    public int AdsPort { get; init; } = 851;
    public int ConnectTimeoutMilliseconds { get; init; } = 10000;

    // 单次 ADS 请求与整轮读取分开计时，四轴监控每轮读取一个结构体。
    public int OperationTimeoutMilliseconds { get; init; } = 1000;
    public int RefreshTimeoutMilliseconds { get; init; } = DEFAULT_REFRESH_TIMEOUT_MS;

    // 超过有效期的缓存不能当作实时反馈。重连间隔单独设置。
    public int StaleAfterMilliseconds { get; init; } = PlcMachineMonitor.FeedbackStaleMilliseconds;
    public int ReconnectIntervalMilliseconds { get; init; } = 3000;

    // 四轴与全局反馈共用一个只读结构体；命令地址仍由 AxisServiceOptions 管理。
    public string SnapshotSymbol { get; init; } = "GVL_HMI.stMonitor";

    /// <summary>复用手动客户端的目标、连接超时和监控地址，单次请求和整轮读取有独立超时。</summary>
    public static MachineMonitorOptions FromConfiguration(
        AxisServiceOptions axisOptions, NameValueCollection? settings = null)
    {
        ArgumentNullException.ThrowIfNull(axisOptions);
        if (settings is null)
        {
            settings = AppSettings.GetSettings();
        }

        // 旧配置没有这一项，或填写的不是正整数时，沿用原来的 3 秒超时。
        int refresh_timeout_ms = ReadRefreshTimeout(settings);

        return new MachineMonitorOptions
        {
            AmsNetId = axisOptions.AmsNetId,
            AdsPort = axisOptions.AdsPort,
            ConnectTimeoutMilliseconds = axisOptions.ConnectTimeoutMilliseconds,
            RefreshTimeoutMilliseconds = refresh_timeout_ms,
            SnapshotSymbol = axisOptions.SnapshotSymbol
        };
    }

    private static int ReadRefreshTimeout(NameValueCollection settings)
    {
        string? configured_timeout = settings["AdsMonitorRefreshTimeoutMs"];
        if (int.TryParse(configured_timeout, out int refresh_timeout_ms)
            && refresh_timeout_ms > 0)
        {
            return refresh_timeout_ms;
        }

        return DEFAULT_REFRESH_TIMEOUT_MS;
    }
}
