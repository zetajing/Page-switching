using System.Runtime.InteropServices;

namespace Page_switching;

// 与 PLC ST_AxisMonitor 的 pack_mode=1 对应，BOOL 必须按 1 字节封送。
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct PlcAxisMonitor
{
    // 前 16 字节是两个 LREAL，沿用 NC 原始单位。速度带方向，现场位置单位尚未确认。
    public double ActualPosition;
    public double Speed;

    // 后 6 字节是实际状态。Homed 表示回原完成，OriginSignal 只表示原点传感器信号。
    [MarshalAs(UnmanagedType.I1)] public bool Homed;
    [MarshalAs(UnmanagedType.I1)] public bool Alarm;
    // 限位反馈包含对应方向的硬限位或 NC 软限位超限。
    [MarshalAs(UnmanagedType.I1)] public bool PositiveLimit;
    [MarshalAs(UnmanagedType.I1)] public bool NegativeLimit;
    [MarshalAs(UnmanagedType.I1)] public bool OriginSignal;
    [MarshalAs(UnmanagedType.I1)] public bool Enabled; // MC_Power.Status，使能和运动分开判断。

    internal MachineAxisSnapshot ToSnapshot(int number) => new()
    {
        AxisNumber = number,
        ActualPosition = CreateNumberField(ActualPosition),
        Speed = CreateNumberField(Speed),
        IsHomed = new(Homed, true),
        HasAlarm = new(Alarm, true),
        PositiveLimit = new(PositiveLimit, true),
        NegativeLimit = new(NegativeLimit, true),
        OriginSignal = new(OriginSignal, true)
    };

    // 手动页保留现有状态显示语义，无效数值显示为空，不伪造零位置。
    internal AxisSnapshot ToAxisSnapshot(int number) => new(number)
    {
        ActualPosition = double.IsFinite(ActualPosition) ? ActualPosition : null,
        Speed = double.IsFinite(Speed) ? Speed : null,
        IsEnabled = Enabled,
        IsHomed = Homed,
        HasAlarm = Alarm,
        PositiveLimit = PositiveLimit,
        NegativeLimit = NegativeLimit,
        PositiveLimitAvailable = true,
        NegativeLimitAvailable = true,
        OriginSignal = OriginSignal,
        StatusText = GetStatusText()
    };

    // 手动页只显示一条状态。多个条件同时成立时，按原有优先级返回第一条。
    private readonly string GetStatusText()
    {
        if (Alarm)
        {
            return "报警";
        }

        if (PositiveLimit || NegativeLimit)
        {
            return "限位";
        }

        if (!double.IsFinite(ActualPosition) || !double.IsFinite(Speed))
        {
            return "反馈数值无效";
        }

        if (!Enabled)
        {
            return "未使能";
        }

        if (!Homed)
        {
            return "未回零";
        }

        return "就绪";
    }

    // 位置和速度分别检查，某一项出现 NaN 或无穷大时仍保留另一项的有效值。
    private static FeedbackField<double> CreateNumberField(double value)
    {
        if (!double.IsFinite(value))
        {
            return FeedbackField<double>.Unavailable("反馈数值无效");
        }

        return new FeedbackField<double>(value, true);
    }
}

// 与 PLC ST_MachineMonitor 完全同序，固定 164 字节；嵌套轴也是 Pack=1。
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct PlcMachineMonitor
{
    public const ushort LayoutVersion = 4;
    public const ushort ByteSize = 164;
    internal const int FeedbackStaleMilliseconds = 3000;
    public const ushort ExpectedBehaviorVersion = 1; // 上位机整表预检，PLC 保留运动联锁。

    // 字节 0～15：帧头和机器状态。UINT 对应 ushort，UDINT 对应 uint。
    public ushort Version;
    public ushort Size;
    public ushort ControlOwner; // 0 未分配，1 造波控制室，2 拖车本地，3 远程操作室。
    public ushort ControlMode;  // 0 未分配，1 手动，2 轨迹占用。
    public ushort WaveState;
    public ushort WaveFaultCode;
    public uint Heartbeat; // 由 PLC 更新，读取成功不代表心跳有变化。

    // 字节 16～103：四根轴依次排列，每根轴 22 字节。
    public PlcAxisMonitor Axis1;
    public PlcAxisMonitor Axis2;
    public PlcAxisMonitor Axis3;
    public PlcAxisMonitor Axis4;

    // 字节 104～135：轨迹阶段、点数、序号和接收表所属站点。
    public ushort TrajectoryState;
    public uint ReceivedCount; // 已登记接收的点数。
    public uint LoadedCount; // 四轴均已拼入执行表的点数。
    public uint PointCount; // 声明的目标总点数。
    public uint CurrentPoint; // 准备送给 NC 的点号，从 0 开始，不能据此判断实际到位。
    public uint ReceivedSequence; // 当前接收表所属的轨迹序号。
    public uint AcceptedSequence; // 通过校验并进入首点定位的轨迹序号。
    public uint TrajectoryErrorId;
    public ushort UploadStation;

    // 字节 136～147：12 个 BOOL。轨迹占用包含定位和退出，Running 仅表示正常取点。
    [MarshalAs(UnmanagedType.I1)] public bool UploadBusy;
    [MarshalAs(UnmanagedType.I1)] public bool DataReady;
    [MarshalAs(UnmanagedType.I1)] public bool TrajectoryBusy;
    [MarshalAs(UnmanagedType.I1)] public bool Running;
    [MarshalAs(UnmanagedType.I1)] public bool Done;
    [MarshalAs(UnmanagedType.I1)] public bool Error;
    [MarshalAs(UnmanagedType.I1)] public bool Stopped;
    [MarshalAs(UnmanagedType.I1)] public bool MotionPermit;
    [MarshalAs(UnmanagedType.I1)] public bool ConfigValid;
    [MarshalAs(UnmanagedType.I1)] public bool AxesIdle;
    [MarshalAs(UnmanagedType.I1)] public bool AxisFault;
    [MarshalAs(UnmanagedType.I1)] public bool AxesStopped;

    // 字节 148～163：布局版本 4 追加的程序版本和故障信息。
    public uint ProgramVersion;
    public ushort BehaviorVersion;
    public ushort FaultAxis;
    public ushort FaultSource;
    public ushort FaultState; // 首次故障发生的阶段，停车时仍保留。
    public uint CleanupErrorId; // 停车或退出时的错误，单独记录。

    // 读取状态只检查布局；下发和启动另外检查行为版本，停车仍可进入原退出流程。
    internal readonly void ValidateWaveContract()
    {
        ValidateLayout();
        if (BehaviorVersion != ExpectedBehaviorVersion)
        {
            throw new InvalidOperationException(
                $"点位接口版本不匹配：PLC={BehaviorVersion}，要求={ExpectedBehaviorVersion}" +
                "（上位机整表预检）；请更新配套程序后重新下发。");
        }
    }

    // 两个页面共用同一布局验证；旧版帧不能被解释成新版轴数据。
    internal readonly void ValidateLayout()
    {
        if (Version != LayoutVersion || Size != ByteSize)
        {
            throw new InvalidOperationException(
                $"监控结构体布局不匹配：版本={Version}，字节数={Size}，要求 {LayoutVersion}/{ByteSize}；请更新配套 PLC。");
        }
    }

    internal AxisSnapshot[] ToAxisSnapshots()
    {
        ValidateLayout();
        return new[]
        {
            Axis1.ToAxisSnapshot(1),
            Axis2.ToAxisSnapshot(2),
            Axis3.ToAxisSnapshot(3),
            Axis4.ToAxisSnapshot(4)
        };
    }

    internal MachineMonitorSnapshot ToSnapshot(bool includeAxes)
    {
        ValidateLayout();

        // 只请求机器状态时保留空轴列表，不用未请求的轴数值判定本轮质量。
        MachineAxisSnapshot[] axes = Array.Empty<MachineAxisSnapshot>();
        if (includeAxes)
        {
            axes = new[]
            {
                Axis1.ToSnapshot(1),
                Axis2.ToSnapshot(2),
                Axis3.ToSnapshot(3),
                Axis4.ToSnapshot(4)
            };
        }

        var quality = MachineMonitorQuality.Good;
        string? error_message = null;
        foreach (var axis in axes)
        {
            if (!axis.ActualPosition.IsAvailable || !axis.Speed.IsAvailable)
            {
                quality = MachineMonitorQuality.Partial;
                error_message = "轴位置或速度包含非有限数值";
                break;
            }
        }

        return new MachineMonitorSnapshot
        {
            IsConnected = true,
            Frame = this,
            ControlOwner = new(ControlOwner, true),
            ControlMode = new(ControlMode, true),
            WaveState = new(WaveState, true),
            WaveFaultCode = new(WaveFaultCode, true),
            Heartbeat = new(Heartbeat, true),
            Axes = Array.AsReadOnly(axes),
            OverallQuality = quality,
            ErrorMessage = error_message
        };
    }
}
