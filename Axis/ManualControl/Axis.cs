namespace Page_switching;

// 一根轴的操作入口；四个对象共用 AxisService，不各自创建 ADS 连接。
public sealed class Axis
{
    private readonly AxisService _axisService;
    private readonly object _snapshotLock = new object();
    private AxisSnapshot _snapshot;

    // 由轴服务统一创建，轴号和所属服务在创建后保持不变。
    internal Axis(AxisService axisService, int axisNumber)
    {
        _axisService = axisService;
        AxisNumber = axisNumber;
        _snapshot = new AxisSnapshot(axisNumber);
    }

    public int AxisNumber { get; }

    // 读取缓存不会访问 PLC。连接状态和操作许可仍以共享服务为准。
    public AxisSnapshot Snapshot
    {
        get
        {
            lock (_snapshotLock)
            {
                return _snapshot;
            }
        }
    }

    // 沿用手动页的单轴按钮条件；具体命令仍由服务检查所需变量和控制权。
    public bool CanControl
    {
        get
        {
            return _axisService.CanControlAxis(AxisNumber);
        }
    }

    // 点动比普通命令多检查实际反馈。按住期间的正常运动不能被误判为新的启动请求。
    internal bool CanJog(AxisSnapshot feedback, bool isJogging)
    {
        if (!CanControl || feedback.AxisNumber != AxisNumber || feedback.IsFeedbackExpired)
            return false;

        if (!feedback.ActualPosition.HasValue || !feedback.Speed.HasValue || !feedback.IsEnabled)
            return false;

        if (feedback.HasAlarm || feedback.NegativeLimit || feedback.PositiveLimit)
            return false;

        // 旧 PLC 没有运动位和点动原因码，仍按基础反馈及原有 PLC 联锁处理。
        if (!isJogging && feedback.IsMoving == true)
            return false;

        return string.IsNullOrEmpty(feedback.JogBlockReason);
    }

    // 只有共享服务读取完一帧后才替换反馈，页面不直接改轴状态。
    internal void UpdateSnapshot(AxisSnapshot snapshot)
    {
        lock (_snapshotLock)
        {
            _snapshot = snapshot;
        }
    }

    /// <summary>发送本轴使能请求。实际使能状态由 PLC 反馈的 Snapshot.IsEnabled 确认。</summary>
    public Task EnableAsync(CancellationToken cancellationToken)
    {
        return _axisService.SetAxisEnabledAsync(AxisNumber, true, cancellationToken);
    }

    /// <summary>发送本轴撤使能请求，不修改其他轴的使能位。</summary>
    public Task DisableAsync(CancellationToken cancellationToken)
    {
        return _axisService.SetAxisEnabledAsync(AxisNumber, false, cancellationToken);
    }

    /// <summary>请求本轴报警复位。服务负责发出脉冲，是否仍有报警看 Snapshot.HasAlarm。</summary>
    public Task ResetAlarmAsync(CancellationToken cancellationToken)
    {
        return _axisService.ResetAxisAlarmAsync(AxisNumber, cancellationToken);
    }

    // 请求本轴回零。
    public Task HomeAsync(CancellationToken cancellationToken)
    {
        return _axisService.HomeAxisAsync(AxisNumber, cancellationToken);
    }

    // 手动页传入本轴的配置偏移，服务根据偏移是否为零选择回零流程。
    internal Task HomeAsync(double home_offset, CancellationToken token)
    {
        return _axisService.HomeAxisAsync(AxisNumber, home_offset, token);
    }

    /// <summary>发送本轴停止脉冲。手动页另行等待 PLC 心跳更新并核实停稳位。</summary>
    public Task StopAsync(CancellationToken cancellationToken)
    {
        return _axisService.StopAxisAsync(AxisNumber, cancellationToken);
    }

    // positive 选择方向。按下时先写速度再置位方向，松开时只清除原方向。
    // 任务完成代表写入结束，手动页还要通过 WaitForJogStoppedAsync 确认停稳。
    public Task JogAsync(bool positive, bool start, double speed, CancellationToken cancellationToken)
    {
        return _axisService.JogAsync(AxisNumber, positive, start, speed, cancellationToken);
    }
}
