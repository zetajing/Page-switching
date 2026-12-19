namespace Page_switching;

// 软件本站身份由 GetPlcCode 显式映射到新 PLC 三站协议；身份本身不是授权状态。
internal enum ControlStation
{
    Unconfigured,
    WaveControlRoom,
    TowingLocal,
    RemoteControlRoom
}

internal static class ControlStationIdentity
{
    internal const string SettingKey = "ControlStationIdentity";

    // 读写使用相同的配置字符串，避免以后重命名枚举时意外改变已有配置。
    private const string WAVE_CONTROL_ROOM = "WaveControlRoom";
    private const string TOWING_LOCAL = "TowingLocal";
    private const string REMOTE_CONTROL_ROOM = "RemoteControlRoom";

    internal static ControlStation Current
    {
        get
        {
            string? configured_station = AppSettings.Read(SettingKey);
            return Parse(configured_station);
        }
    }

    // 只去除首尾空白。大小写不匹配、空值和未知值均保持未配置。
    internal static ControlStation Parse(string? value)
    {
        string? station_name = value?.Trim();
        switch (station_name)
        {
            case WAVE_CONTROL_ROOM:
                return ControlStation.WaveControlRoom;
            case TOWING_LOCAL:
                return ControlStation.TowingLocal;
            case REMOTE_CONTROL_ROOM:
                return ControlStation.RemoteControlRoom;
            default:
                return ControlStation.Unconfigured;
        }
    }

    // 未配置时保存空字符串。非法枚举值仍抛出异常，避免覆盖原有站点配置。
    internal static string ToSettingValue(ControlStation station) => station switch
    {
        ControlStation.Unconfigured => "",
        ControlStation.WaveControlRoom => WAVE_CONTROL_ROOM,
        ControlStation.TowingLocal => TOWING_LOCAL,
        ControlStation.RemoteControlRoom => REMOTE_CONTROL_ROOM,
        _ => throw new ArgumentOutOfRangeException(nameof(station))
    };

    // 站号对应 PLC 的 GVL_control.aStation[1..3]，0 表示未配置。
    // 站号用于选择本站命令地址，是否已获授权仍需检查 PLC 反馈。
    internal static ushort GetPlcCode(ControlStation station) => station switch
    {
        ControlStation.WaveControlRoom => 1,
        ControlStation.TowingLocal => 2,
        ControlStation.RemoteControlRoom => 3,
        _ => 0
    };

    internal static string Format(ControlStation station) => station switch
    {
        ControlStation.WaveControlRoom => "造波控制室",
        ControlStation.TowingLocal => "拖车本地",
        ControlStation.RemoteControlRoom => "远程操作室",
        _ => "未配置本站身份"
    };
}
