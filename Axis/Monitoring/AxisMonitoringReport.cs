using System.Globalization;
using System.Text;

namespace Page_switching;

internal sealed record AxisMonitoringCount(long Valid = 0, long Exceeded = 0)
{
    // 分母是有效采样点数。没有有效样本时不能显示为 0% 超限。
    public double? Percent
    {
        get
        {
            if (Valid == 0) return null;
            return Exceeded * 100.0 / Valid;
        }
    }

    internal string Text => Percent is { } value
        ? $"{value.ToString("0.######", CultureInfo.InvariantCulture)}%（{Exceeded}/{Valid}）" : "未取得有效样本（0/0）";
}

internal sealed record AxisMonitoringAxisReport(int Axis, AxisMonitoringCount Position, AxisMonitoringCount Speed, AxisMonitoringCount Any);
internal sealed record AxisMonitoringReport(
    Guid RunId, uint Sequence, ushort Station, string Status, string? EndReason,
    DateTimeOffset StartedAt, DateTimeOffset? EndedAt, DateTimeOffset? FirstSampleAt, DateTimeOffset? LastSampleAt,
    AxisMonitoringProfile? Thresholds, AxisMonitoringAxisReport[] Axes, AxisMonitoringCount Any,
    long ReadFailures, long DuplicateFrames, long NcInvalidFrames, long InvalidValues, long SkippedSlots,
    double MaxReadMilliseconds, bool Incomplete, string? Error, string? DirectoryPath)
{
    internal string Format()
    {
        var text = new StringBuilder();
        text.AppendLine($"运行实测超限统计：{Status}；轨迹序号 {Sequence}，站 {Station}");
        text.AppendLine("整体（四轴位置/速度完整样本，任一项超限去重）：" + Any.Text);
        foreach (var axis in Axes)
            text.AppendLine($"轴 {axis.Axis}：位置 {axis.Position.Text}；速度 {axis.Speed.Text}；任一项 {axis.Any.Text}");
        text.AppendLine("实际角加速度：未评估；输出扭矩：未评估（未接入，不按0计入整体）。");
        text.AppendLine("目标100 ms瞬时读取，仅统计本软件本次轨迹 Running 阶段；位置/速度均为 PLC/NC 原始单位。");
        text.AppendLine("该比例为有效采样点占比，不能证明采样间隔内没有短峰，也不代表已限制/修正生成时历。");
        text.AppendLine($"读取失败 {ReadFailures}，重复帧 {DuplicateFrames}，NC无效 {NcInvalidFrames}，无效数值 {InvalidValues}，跳过过期采样机会 {SkippedSlots}；最长读取 {MaxReadMilliseconds:F1} ms。");
        text.AppendLine($"采样任务开始：{StartedAt:O}；结束：{EndedAt?.ToString("O") ?? "--"}");
        text.AppendLine($"首个/末个有效样本：{FirstSampleAt?.ToString("O") ?? "--"} / {LastSampleAt?.ToString("O") ?? "--"}");
        if (Incomplete) text.AppendLine("统计不完整：存在缺测、无效数据或未确认完整起止范围；不能作为完整时历的超限时间比例。");
        if (EndReason is not null) text.AppendLine("结束原因：" + EndReason + "；实际停车状态仍以 PLC 反馈为准。");
        if (Error is not null) text.AppendLine("监测说明：" + Error);
        if (Thresholds is { } profile)
        {
            text.AppendLine($"监测阈值版本：{profile.Version}，保存时间：{profile.SavedAt:O}（运行开始锁存，非PLC运动限值）");
            for (int i = 0; i < profile.Axes.Length; i++)
            {
                var axis = profile.Axes[i];
                text.AppendLine(FormattableString.Invariant($"轴 {i + 1} 阈值：位置 [{axis.MinPosition:G17}, {axis.MaxPosition:G17}]，速度绝对值 <= {axis.MaxSpeed:G17}"));
            }
        }
        if (DirectoryPath is not null) text.AppendLine("记录目录：" + DirectoryPath);
        return text.ToString().TrimEnd();
    }
}

// 计数器只在服务锁内使用；Snapshot 返回独立结果，页面不能改写后台计数。
internal sealed class AxisMonitoringCounter
{
    // 数组第一维是轴下标，第二维区分位置、速度和两者合计。
    private const int POSITION = 0;
    private const int SPEED = 1;
    private const int EITHER = 2;
    private const int FIRST_SAMPLE_POINT_LIMIT = 50;

    private readonly Guid _id = Guid.NewGuid();
    private readonly uint _sequence;
    private readonly ushort _station;
    private readonly DateTimeOffset _started;
    private readonly AxisMonitoringProfile? _profile;
    private readonly long[,] _valid = new long[AxisMonitoringProfile.AXIS_COUNT, 3];
    private readonly long[,] _exceeded = new long[AxisMonitoringProfile.AXIS_COUNT, 3];
    private readonly bool?[,] _lastExceeded = new bool?[AxisMonitoringProfile.AXIS_COUNT, 2];
    private uint _lastHeartbeat;
    private bool _accepted;     // 已看到本次轨迹序号，后续换号即结束本次统计。
    private bool _seenRunning;  // 区分尚未开始与已经离开执行阶段。
    private long _globalValid, _globalExceeded;
    private long _failures, _duplicates, _ncInvalid, _invalidValues, _skipped;
    private double _maxRead;
    private bool _incomplete;
    private string _status = "等待轨迹执行", _error;
    private string? _endReason;
    private DateTimeOffset? _ended, _first, _last;
    internal bool Finished => _ended.HasValue;
    internal string? DirectoryPath { get; set; }

    internal AxisMonitoringCounter(uint sequence, ushort station, uint heartbeat, DateTimeOffset at,
        AxisMonitoringProfile? profile, string? error = null)
    {
        _sequence = sequence;
        _station = station;
        _lastHeartbeat = heartbeat;
        _started = at;
        _profile = profile?.Copy();
        _error = error ?? "";
        if (_profile is null)
        {
            _status = "未统计";
            _ended = at;
            _endReason = error ?? "监测阈值未配置";
        }
    }

    internal void Fail(string reason)
    {
        _failures++;
        _incomplete = true;
        _error = reason;
    }
    internal void Skip(long count)
    {
        _skipped += count;
        if (count > 0)
        {
            _incomplete = true;
        }
    }
    internal void NoteIncomplete(string reason)
    {
        _error = reason;
        _incomplete = true;
    }
    internal void NoteStorageFailure(string reason) => NoteIncomplete("记录保存失败：" + reason);
    internal void NoteReadTime(double milliseconds) => _maxRead = Math.Max(_maxRead, milliseconds);

    internal string Observe(PlcMachineMonitor frame, bool ncInvalid, DateTimeOffset at, double milliseconds,
        List<string> transitions, string? requestedReason)
    {
        NoteReadTime(milliseconds);
        // 先检查本次运行归属和帧有效性，排除的帧不能进入下面的超限计数。
        if (Finished)
        {
            return "已结束";
        }
        if (frame.ControlOwner != _station)
        {
            Finish(at, "所属站改变", true);
            return "所属站改变";
        }
        if (_accepted && frame.AcceptedSequence != _sequence)
        {
            Finish(at, "轨迹序号改变", true);
            return "轨迹序号改变";
        }
        if (frame.Heartbeat == _lastHeartbeat)
        {
            _duplicates++;
            _incomplete = true;
            return "重复心跳，未计数";
        }
        _lastHeartbeat = frame.Heartbeat;
        if (frame.AcceptedSequence != _sequence)
        {
            return "非本次轨迹，未计数";
        }
        _accepted = true;
        if (!frame.Running)
        {
            if (_seenRunning)
            {
                string end_reason = GetEndReason(frame, requestedReason);
                Finish(at, end_reason, false);
            }
            return "非执行阶段，未计数";
        }
        // 首次观察到 Running 时若已超过第 50 点，保留后续采样，但标明可能缺少开头。
        if (!_seenRunning && frame.CurrentPoint > FIRST_SAMPLE_POINT_LIMIT)
        {
            _incomplete = true;
        }
        _seenRunning = true;
        _status = "正在统计";
        if (ncInvalid)
        {
            _ncInvalid++;
            _incomplete = true;
            return "NC反馈无效，未计数";
        }
        return CountRunningSample(frame, at, transitions);
    }

    // 保持结束原因的优先级，停车请求不能掩盖 PLC 返回的故障。
    private static string GetEndReason(PlcMachineMonitor frame, string? requested_reason)
    {
        if (frame.Error) return $"故障退出（{frame.TrajectoryErrorId}）";
        if (requested_reason is not null) return requested_reason;
        if (frame.Done) return "轨迹正常完成";
        if (frame.Stopped) return "PLC已停止轨迹";
        return $"离开轨迹执行阶段（PLC状态{frame.TrajectoryState}）";
    }

    private string CountRunningSample(PlcMachineMonitor frame, DateTimeOffset at, List<string> transitions)
    {
        var axes = new[] { frame.Axis1, frame.Axis2, frame.Axis3, frame.Axis4 };
        bool is_complete = true;
        bool has_exceeded = false;
        bool has_valid_value = false;

        for (int i = 0; i < axes.Length; i++)
        {
            var threshold = _profile!.Axes[i];
            double position = axes[i].ActualPosition;
            double speed = axes[i].Speed;
            bool is_position_valid = double.IsFinite(position);
            bool is_speed_valid = double.IsFinite(speed);

            // 位置按上下限检查，速度按绝对值检查。恰好等于边界不计超限。
            bool is_position_exceeded = is_position_valid
                && (position < threshold.MinPosition || position > threshold.MaxPosition);
            bool is_speed_exceeded = is_speed_valid && Math.Abs(speed) > threshold.MaxSpeed;
            CountMetric(i, POSITION, is_position_valid, is_position_exceeded, transitions);
            CountMetric(i, SPEED, is_speed_valid, is_speed_exceeded, transitions);

            if (is_position_valid || is_speed_valid)
            {
                has_valid_value = true;
            }

            // 任一项无效时，上面有效的单项仍计数，但本轴合计和四轴整体都不计这一帧。
            if (!is_position_valid || !is_speed_valid)
            {
                is_complete = false;
                continue;
            }

            _valid[i, EITHER]++;
            if (is_position_exceeded || is_speed_exceeded)
            {
                _exceeded[i, EITHER]++;
                has_exceeded = true;
            }
        }

        // 首末时间沿用单项有效口径；整体比例的分母则要求四轴八个数全部有效。
        if (has_valid_value)
        {
            _first ??= at;
            _last = at;
        }
        if (!is_complete)
        {
            return "部分数值无效";
        }

        _globalValid++;
        if (has_exceeded)
        {
            // 多根轴同时超限也只算一个采样时刻。
            _globalExceeded++;
        }
        return "有效完整样本";
    }

    private void CountMetric(int axis, int metric, bool valid, bool exceeded, List<string> transitions)
    {
        if (!valid)
        {
            _invalidValues++;
            _incomplete = true;
            return;
        }
        _valid[axis, metric]++;
        if (exceeded)
        {
            _exceeded[axis, metric]++;
        }

        string metricName = metric == POSITION ? "位置" : "速度";
        // 只在进入超限或恢复时记录，持续超限不会每100 ms重复刷日志。
        if (exceeded && _lastExceeded[axis, metric] != true)
        {
            transitions.Add($"轴 {axis + 1} {metricName}监测超限（只记录，不发送运动命令）。");
        }
        else if (!exceeded && _lastExceeded[axis, metric] == true)
        {
            transitions.Add($"轴 {axis + 1} {metricName}监测恢复（只记录，不发送运动命令）。");
        }
        _lastExceeded[axis, metric] = exceeded;
    }

    internal void Finish(DateTimeOffset at, string reason, bool incomplete)
    {
        if (Finished)
        {
            return;
        }
        _ended = at;
        _endReason = reason;
        _status = "已结束";
        if (incomplete || !_seenRunning || _globalValid == 0)
        {
            _incomplete = true;
        }
    }

    internal AxisMonitoringReport Snapshot()
    {
        var axes = new AxisMonitoringAxisReport[AxisMonitoringProfile.AXIS_COUNT];
        for (int i = 0; i < axes.Length; i++)
        {
            var position = new AxisMonitoringCount(_valid[i, POSITION], _exceeded[i, POSITION]);
            var speed = new AxisMonitoringCount(_valid[i, SPEED], _exceeded[i, SPEED]);
            var either = new AxisMonitoringCount(_valid[i, EITHER], _exceeded[i, EITHER]);
            axes[i] = new AxisMonitoringAxisReport(i + 1, position, speed, either);
        }

        return new AxisMonitoringReport(
            RunId: _id,
            Sequence: _sequence,
            Station: _station,
            Status: _status,
            EndReason: _endReason,
            StartedAt: _started,
            EndedAt: _ended,
            FirstSampleAt: _first,
            LastSampleAt: _last,
            Thresholds: _profile?.Copy(),
            Axes: axes,
            Any: new AxisMonitoringCount(_globalValid, _globalExceeded),
            ReadFailures: _failures,
            DuplicateFrames: _duplicates,
            NcInvalidFrames: _ncInvalid,
            InvalidValues: _invalidValues,
            SkippedSlots: _skipped,
            MaxReadMilliseconds: _maxRead,
            Incomplete: _incomplete,
            Error: string.IsNullOrEmpty(_error) ? null : _error,
            DirectoryPath: DirectoryPath);
    }
}
