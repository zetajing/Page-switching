using System.Runtime.InteropServices;

namespace Page_switching;

// 对应 ST_ManualAxisDiagnostic。无效反馈保留原因，清空该轴的实时数值和状态。
[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal struct PlcManualAxisDiagnostics
{
    // 单轴共 4 字节：两个 BOOL 各占 1 字节，点动原因码 UINT 占 2 字节。
    [MarshalAs(UnmanagedType.I1)] public bool Moving;
    [MarshalAs(UnmanagedType.I1)] public bool FeedbackValid;
    public ushort JogBlockReason;

    internal readonly AxisSnapshot Apply(AxisSnapshot axis)
    {
        if (FeedbackValid)
        {
            // 基础帧已提供位置、速度等信息，这里只补充 NC 运动状态。
            axis.IsMoving = Moving;
        }
        else
        {
            // 保留轴号，丢弃无效的实际反馈。界面仍需显示 PLC 给出的点动原因。
            axis = new AxisSnapshot(axis.AxisNumber) { StatusText = "NC 反馈无效" };
        }

        axis.JogBlockReason = GetJogBlockReasonText();
        return axis;
    }

    // 仅翻译 PLC 上报的原因码。0 表示没有原因提示，不能据此判定允许点动。
    private readonly string? GetJogBlockReasonText()
    {
        return JogBlockReason switch
        {
            0 => null,
            1 => "NC 反馈无效",
            2 => "轴报警",
            3 => "未取得控制权",
            4 => "运行许可未满足",
            5 => "轴配置无效",
            6 => "轨迹或外部给定占用",
            7 => "硬限位已触发",
            8 => "轴未使能",
            9 => "停车请求有效或停车中",
            10 => "复位中",
            11 => "回零请求有效或回零中",
            12 => "请先松开点动按钮",
            13 => "两个方向同时请求",
            14 => "点动速度无效或超上限",
            15 => "请求方向已到位置边界",
            _ => $"PLC 点动原因码 {JogBlockReason}"
        };
    }
}

// 手动页读取的可选扩展。独立符号使旧 PLC 的 164 字节基础监控继续兼容。
[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal struct PlcManualDiagnostics
{
    internal const string Symbol = "GVL_HMI.stManualDiagnostics";
    internal const ushort LayoutVersion = 1;
    internal const ushort ByteSize = 24;

    // 字节 0～7 为帧头，8～23 为四根轴的诊断。读取方确认版本、长度及心跳后才合并。
    public ushort Version;
    public ushort Size;
    public uint Heartbeat;
    public PlcManualAxisDiagnostics Axis1;
    public PlcManualAxisDiagnostics Axis2;
    public PlcManualAxisDiagnostics Axis3;
    public PlcManualAxisDiagnostics Axis4;

    internal readonly void Apply(AxisSnapshot[] axes)
    {
        // PLC 轴号从 1 开始，数组下标从 0 开始。反馈无效时 Apply 会返回新的占位对象。
        axes[0] = Axis1.Apply(axes[0]);
        axes[1] = Axis2.Apply(axes[1]);
        axes[2] = Axis3.Apply(axes[2]);
        axes[3] = Axis4.Apply(axes[3]);
    }
}
