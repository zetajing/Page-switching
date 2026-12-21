using System.Globalization;

namespace Page_switching;

/// <summary>整帧的反馈质量。ADS 已连接时，仍需确认 PLC 心跳和数据有效期。</summary>
public enum MachineMonitorQuality
{
    Disconnected,
    Unavailable,
    Good,
    Partial,          // 部分轴数值无效，其余字段可单独判断。
    WaitingHeartbeat, // 已读到计数，尚未确认它发生变化。
    Stale,            // 有效反馈超过时限。
    HeartbeatStalled  // 超过规定时间仍未观察到心跳变化。
}

// 无效字段保留原因；调用方必须检查可用性，不能把缺少的 BOOL 当成 false。
public sealed record FeedbackField<T>(T? Value, bool IsAvailable, string? ErrorMessage = null)
    where T : struct
{
    public static FeedbackField<T> Unavailable(string message) => new(null, false, message);

    public string ToDisplayText(Func<T, string>? formatter = null)
    {
        if (!IsAvailable || !Value.HasValue)
        {
            return "--";
        }

        T value = Value.Value;
        if (formatter is not null)
        {
            return formatter(value);
        }

        if (value is IFormattable number)
        {
            return number.ToString(null, CultureInfo.InvariantCulture);
        }

        return value.ToString() ?? "--";
    }

    // with 生成副本，旧值留作诊断。显示时先检查 IsAvailable。
    internal FeedbackField<T> WithoutAvailability(string reason) =>
        this with { IsAvailable = false, ErrorMessage = reason };
}

public sealed record MachineAxisSnapshot
{
    public int AxisNumber { get; init; }
    public FeedbackField<double> ActualPosition { get; init; } = FeedbackField<double>.Unavailable("未读取");
    public FeedbackField<double> Speed { get; init; } = FeedbackField<double>.Unavailable("未读取");
    public FeedbackField<bool> IsHomed { get; init; } = FeedbackField<bool>.Unavailable("未读取");
    public FeedbackField<bool> HasAlarm { get; init; } = FeedbackField<bool>.Unavailable("未读取");
    public FeedbackField<bool> PositiveLimit { get; init; } = FeedbackField<bool>.Unavailable("未读取");
    public FeedbackField<bool> NegativeLimit { get; init; } = FeedbackField<bool>.Unavailable("未读取");
    public FeedbackField<bool> OriginSignal { get; init; } = FeedbackField<bool>.Unavailable("未读取");

    internal MachineAxisSnapshot WithoutAvailability(string reason) => this with
    {
        ActualPosition = ActualPosition.WithoutAvailability(reason),
        Speed = Speed.WithoutAvailability(reason),
        IsHomed = IsHomed.WithoutAvailability(reason),
        HasAlarm = HasAlarm.WithoutAvailability(reason),
        PositiveLimit = PositiveLimit.WithoutAvailability(reason),
        NegativeLimit = NegativeLimit.WithoutAvailability(reason),
        OriginSignal = OriginSignal.WithoutAvailability(reason)
    };
}

public sealed record MachineMonitorSnapshot
{
    public bool IsConnected { get; init; }
    public PlcMachineMonitor? Frame { get; init; } // 仅有效监控帧用于造波进度。
    public MachineMonitorQuality OverallQuality { get; init; } = MachineMonitorQuality.Disconnected;

    // Partial 允许使用仍然有效的字段，具体轴的位置和速度仍需分别检查。
    public bool IsLive
    {
        get
        {
            bool has_live_feedback = IsConnected && Heartbeat.IsAvailable;
            if (!has_live_feedback)
            {
                return false;
            }

            return OverallQuality == MachineMonitorQuality.Good || OverallQuality == MachineMonitorQuality.Partial;
        }
    }

    // 成功读到一帧时，PLC 心跳计数可能与上一帧相同，因此分别记录两个时间。
    public DateTimeOffset? LastSuccessTimestamp { get; init; }
    public DateTimeOffset? HeartbeatLastChangedAt { get; init; }
    public string? ErrorMessage { get; init; }
    public FeedbackField<ushort> ControlOwner { get; init; } = FeedbackField<ushort>.Unavailable("未读取");
    public FeedbackField<ushort> ControlMode { get; init; } = FeedbackField<ushort>.Unavailable("未读取");
    public FeedbackField<ushort> WaveState { get; init; } = FeedbackField<ushort>.Unavailable("未读取");
    // 与现场类型一致：故障码为 UINT，心跳为 UDINT。
    public FeedbackField<ushort> WaveFaultCode { get; init; } = FeedbackField<ushort>.Unavailable("未读取");
    public FeedbackField<uint> Heartbeat { get; init; } = FeedbackField<uint>.Unavailable("未读取");
    public IReadOnlyList<MachineAxisSnapshot> Axes { get; init; } = Array.Empty<MachineAxisSnapshot>();

    public string QualityText => OverallQuality switch
    {
        MachineMonitorQuality.Good => "反馈正常",
        MachineMonitorQuality.Partial => "部分反馈不可用",
        MachineMonitorQuality.WaitingHeartbeat => "等待 PLC 心跳变化",
        MachineMonitorQuality.Stale => "反馈已过期",
        MachineMonitorQuality.HeartbeatStalled => "PLC 心跳停止",
        MachineMonitorQuality.Unavailable => "反馈不可用",
        _ => "监控未连接"
    };

    // 四轴和机器状态来自同一 PLC 任务发布的整帧，心跳未确认或停滞时都不能当作实时反馈。
    // 保留心跳计数本身，界面仍可显示当前值和停滞原因。
    internal MachineMonitorSnapshot WithoutMachineAvailability(MachineMonitorQuality quality, string reason)
    {
        MachineAxisSnapshot[] unavailable_axes = new MachineAxisSnapshot[Axes.Count];
        for (int index = 0; index < unavailable_axes.Length; index++)
        {
            unavailable_axes[index] = Axes[index].WithoutAvailability(reason);
        }

        return this with
        {
            OverallQuality = quality,
            Frame = null,
            ErrorMessage = reason,
            ControlOwner = ControlOwner.WithoutAvailability(reason),
            ControlMode = ControlMode.WithoutAvailability(reason),
            WaveState = WaveState.WithoutAvailability(reason),
            WaveFaultCode = WaveFaultCode.WithoutAvailability(reason),
            Axes = Array.AsReadOnly(unavailable_axes)
        };
    }

    // 断线、读取失败或整帧过期时，连心跳计数也不能作为当前反馈显示。
    internal MachineMonitorSnapshot WithoutAvailability(MachineMonitorQuality quality, string reason)
    {
        MachineMonitorSnapshot snapshot = WithoutMachineAvailability(quality, reason);
        return snapshot with
        {
            Heartbeat = Heartbeat.WithoutAvailability(reason)
        };
    }
}
