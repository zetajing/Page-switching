namespace Page_switching;

/// <summary>单轴最近一次反馈。读取此对象不会向 PLC 发起新的 ADS 请求。</summary>
public sealed class AxisSnapshot
{
    internal const string FeedbackExpiredText = "PLC 反馈过期";

    // 创建一根轴的状态数据，默认显示为未连接。
    public AxisSnapshot(int axisNumber)
    {
        AxisNumber = axisNumber;
        StatusText = "未连接";
    }

    public int AxisNumber { get; }

    // 位置、速度沿用 PLC/NC 原始单位。空值表示不可用，不能当作位置或速度为零。
    public double? ActualPosition { get; internal set; }
    public double? Speed { get; internal set; }
    public bool IsEnabled { get; internal set; }
    public bool IsHomed { get; internal set; }
    public bool HasAlarm { get; internal set; }

    // 显示限位前要检查对应的 Available 标志，未读到信号不能显示为限位已解除。
    public bool PositiveLimit { get; internal set; }
    public bool NegativeLimit { get; internal set; }
    public bool PositiveLimitAvailable { get; internal set; }
    public bool NegativeLimitAvailable { get; internal set; }
    public bool? OriginSignal { get; internal set; }

    // 配套 PLC 的手动诊断不可用时，运动和点动原因均留空。
    public bool? IsMoving { get; internal set; }
    public string? JogBlockReason { get; internal set; }
    public string StatusText { get; internal set; }

    // 门锁排队期间也按本机时钟检查期限，避免界面继续把旧值显示为实时反馈。
    internal long? FeedbackValidUntilTick { get; set; }
    internal bool IsFeedbackExpired =>
        FeedbackValidUntilTick is long deadline && Environment.TickCount64 >= deadline;

    // 反馈过期时只返回带轴号和原因的占位对象，保留原快照供其他读取者使用。
    internal AxisSnapshot ForDisplay()
    {
        if (!IsFeedbackExpired)
        {
            return this;
        }

        return CreateExpiredSnapshot();
    }

    // 过期时只返回安全的占位快照，避免页面继续把旧位置当作实时反馈。
    private AxisSnapshot CreateExpiredSnapshot() => new(AxisNumber)
    {
        StatusText = FeedbackExpiredText
    };
}

