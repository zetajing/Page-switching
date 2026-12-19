using InduLink.Abstractions;
using InduLink.Protocols.Ads;

namespace Page_switching;

public sealed record ControlAuthorityStatus(
    bool Available, bool Granted, bool Locked, ushort Owner,
    uint AckSequence, ushort Result, long ReadAt, string? Error, bool FeedbackInvalid = false)
{
    // 授权按本机最近一次读取时间判断，独立于四轴位置反馈的有效期。
    private const int AUTHORITY_VALID_MS = 1500;
    public bool IsFresh => Available && Environment.TickCount64 - ReadAt < AUTHORITY_VALID_MS;
    public bool CanRelease => IsFresh && Granted && !Locked;
    public static ControlAuthorityStatus Unavailable(string? error) => new(false, false, true, 0, 0, 0, 0, error);
}

public sealed partial class AxisService
{
    private const int AUTHORITY_HEARTBEAT_DELAY_MS = 250;
    private const int AUTHORITY_ACK_TIMEOUT_MS = 5000;
    private const int AUTHORITY_ACK_POLL_MS = 50;
    private const ushort ACTION_REQUEST = 1;
    private const ushort ACTION_RELEASE = 2;
    private const ushort AUTHORITY_SUCCESS = 1;

    private CancellationTokenSource _authorityCancellation = new();
    private Task _authorityTask = Task.CompletedTask;
    private readonly SemaphoreSlim _authorityRequestGate = new(1, 1);
    private volatile ControlAuthorityStatus _authorityStatus = ControlAuthorityStatus.Unavailable("等待控制权反馈");
    private uint _authorityHeartbeat;
    private uint? _lastAuthoritySequence;

    public ushort ControlStationCode => _options.ControlStationCode;
    public ControlAuthorityStatus AuthorityStatus => _authorityStatus;

    public bool HasControlAuthority
    {
        get
        {
            if (_waveFailSafe || ControlStationCode is < 1 or > 3)
            {
                return false;
            }

            // 心跳任务会整份替换反馈。一次判断只读取同一份授权状态。
            var status = AuthorityStatus;
            return status.IsFresh && status.Granted && status.Owner == ControlStationCode;
        }
    }

    private string StationPrefix => $"GVL_control.aStation[{ControlStationCode}]";

    // 连接成功后始终维护本站心跳，不随手动页面隐藏而停止；未配置身份只允许监控。
    private void StartAuthorityLoop()
    {
        if (ControlStationCode is < 1 or > 3 || !_authorityTask.IsCompleted) return;
        if (_authorityCancellation.IsCancellationRequested)
        {
            _authorityCancellation.Dispose();
            _authorityCancellation = new CancellationTokenSource();
        }
        _authorityTask = RunAuthorityLoopAsync(_authorityCancellation.Token);
    }

    private async Task StopAuthorityLoopAsync()
    {
        _authorityCancellation.Cancel();
        try
        {
            await _authorityTask.ConfigureAwait(false);
        }
        catch (OperationCanceledException ex)
        {
            System.Diagnostics.Debug.WriteLine("控制站心跳任务已取消：" + ex.Message);
        }
        _authorityStatus = ControlAuthorityStatus.Unavailable("ADS 已断开");
    }

    private async Task RunAuthorityLoopAsync(CancellationToken token)
    {
        // 日志阈值与限频只用于诊断，不参与 PLC 心跳和授权判断。
        const int slowTimingMilliseconds = 500;
        const int repeatLogMilliseconds = 5000;
        long? lastHeartbeatTick = null;
        DateTimeOffset? lastHeartbeatAt = null;
        long? lastTimingLog = null;
        while (!token.IsCancellationRequested)
        {
            DateTimeOffset? previousHeartbeat = lastHeartbeatAt;
            DateTimeOffset? sentHeartbeat = null;
            long? heartbeatInterval = null;
            long heartbeatWriteMilliseconds = 0;
            long heartbeatHeldMilliseconds = 0;
            AdsOperationGate.HeartbeatTiming timing = default;
            string? failure = null;
            try
            {
                await Task.Delay(AUTHORITY_HEARTBEAT_DELAY_MS, token).ConfigureAwait(false);
                if (_waveFailSafe)
                {
                    _authorityStatus = ControlAuthorityStatus.Unavailable("停止未确认，本站心跳已暂停，等待 PLC 停车；确认停稳后重启上位机。");
                    continue;
                }
                timing = await _operationGate.WaitForHeartbeatAsync(token).ConfigureAwait(false);
                long acquiredAt = Environment.TickCount64;
                try
                {
                    var client = GetConnectedClient() ?? throw new InvalidOperationException("ADS 未连接");
                    _authorityHeartbeat = unchecked(_authorityHeartbeat + 1);
                    long writeStartedAt = Environment.TickCount64;
                    try
                    {
                        var heartbeat_request = new WriteRequest(client.DeviceId, StationPrefix + ".udiHeartbeat",
                            DataType.UInt32, _authorityHeartbeat);
                        await client.WriteAsync(heartbeat_request, token).ConfigureAwait(false);
                    }
                    finally
                    {
                        heartbeatWriteMilliseconds = Environment.TickCount64 - writeStartedAt;
                    }
                    // 只在 ADS 确认写入之后更新，不把定时器唤醒或写入失败算作发送成功。
                    long sentAt = Environment.TickCount64;
                    heartbeatInterval = sentAt - lastHeartbeatTick;
                    lastHeartbeatTick = sentAt;
                    sentHeartbeat = DateTimeOffset.Now;
                    lastHeartbeatAt = sentHeartbeat;

                    // 本站心跳用于控制权仲裁。造波心跳只在原会话有效且本站持权时提交。
                    if (_waveActive && HasControlAuthority)
                    {
                        _waveHeartbeat = unchecked(_waveHeartbeat + 1);
                        await client.WriteAsync(new WriteRequest(client.DeviceId, "GVL_motion.udiHeartbeat",
                            DataType.UInt32, _waveHeartbeat), token).ConfigureAwait(false);
                    }

                    // 在同一把 ADS 锁内完成心跳和授权读取，全部字段有效才发布新状态。
                    _authorityStatus = await ReadAuthorityStatusAsync(client, token).ConfigureAwait(false);
                }
                finally
                {
                    heartbeatHeldMilliseconds = Environment.TickCount64 - acquiredAt;
                    _operationGate.Release();
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                // 失败立即撤销本地操作许可；PLC 独立检测心跳并停车，应用不自行切换 Owner。
                _authorityStatus = ControlAuthorityStatus.Unavailable(ex.Message);
                failure = ex.Message;
            }

            // 日志放到门锁外，普通的 250 ms 心跳不会逐条写日志。
            long now = Environment.TickCount64;
            bool is_slow = heartbeatInterval >= slowTimingMilliseconds
                || timing.WaitMilliseconds >= slowTimingMilliseconds
                || heartbeatHeldMilliseconds >= slowTimingMilliseconds;
            bool can_log = !lastTimingLog.HasValue || now - lastTimingLog.Value >= repeatLogMilliseconds;
            if ((failure is not null || is_slow) && can_log)
            {
                lastTimingLog = now;
                string blocker = timing.BlockingOperation is null ? "无"
                    : $"{timing.BlockingOperation}（排队 {timing.BlockingWaitMilliseconds} ms，" +
                      $"持锁 {timing.BlockingHeldMilliseconds} ms，与心跳等待重叠 {timing.BlockingOverlapMilliseconds} ms）";
                string outcome = failure is null ? string.Empty : $"，本轮处理失败={failure}";
                try
                {
                    OperationJournal.Record("ADS 时序",
                        $"站点 {ControlStationCode}，上次心跳成功={FormatHeartbeatTime(previousHeartbeat)}，" +
                        $"本次心跳成功={FormatHeartbeatTime(sentHeartbeat)}，心跳间隔={heartbeatInterval?.ToString() ?? "--"} ms，" +
                        $"心跳排队={timing.WaitMilliseconds} ms，排队期间占用最长={blocker}，" +
                        $"写心跳={heartbeatWriteMilliseconds} ms，本轮持锁={heartbeatHeldMilliseconds} ms{outcome}。");
                }
                catch (Exception ex)
                {
                    // 日志故障不应中断控制站心跳。
                    System.Diagnostics.Debug.WriteLine("记录 ADS 时序失败：" + ex.Message);
                }
            }
        }
    }

    private async Task<ControlAuthorityStatus> ReadAuthorityStatusAsync(AdsClient client, CancellationToken token)
    {
        // nOwner 和 xLocked 是所有站共用的状态。授权位、应答序号和结果只读本站邮箱。
        ReadRequest[] requests =
        [
            new ReadRequest(client.DeviceId, "GVL_control.nOwner", DataType.UInt16),
            new ReadRequest(client.DeviceId, "GVL_control.xLocked", DataType.Bool),
            new ReadRequest(client.DeviceId, StationPrefix + ".xGranted", DataType.Bool),
            new ReadRequest(client.DeviceId, StationPrefix + ".udiAckSequence", DataType.UInt32),
            new ReadRequest(client.DeviceId, StationPrefix + ".nResult", DataType.UInt16),
            new ReadRequest(client.DeviceId, "GVL_control.xFeedbackInvalid", DataType.Bool)
        ];
        var result = await client.ReadManyAsync(requests, token).ConfigureAwait(false);
        var values = result.Values;
        const string READ_ERROR = "PLC 控制权反馈读取失败，请核对配套 PLC 是否部署。";
        if (values.Count != requests.Length)
        {
            throw new InvalidOperationException(READ_ERROR);
        }

        foreach (var item in values)
        {
            if (item.Quality != QualityStatus.Good || item.Value is null)
            {
                throw new InvalidOperationException(READ_ERROR);
            }
        }

        // 按请求顺序取值，显式标出类型，便于逐项核对 PLC 反馈。
        ushort owner = (ushort)values[0].Value!;
        bool is_locked = (bool)values[1].Value!;
        bool is_granted = (bool)values[2].Value!;
        uint ack_sequence = (uint)values[3].Value!;
        ushort result_code = (ushort)values[4].Value!;
        bool is_feedback_invalid = (bool)values[5].Value!;

        return new ControlAuthorityStatus(
            Available: true,
            Granted: is_granted,
            Locked: is_locked,
            Owner: owner,
            AckSequence: ack_sequence,
            Result: result_code,
            ReadAt: Environment.TickCount64,
            Error: null,
            FeedbackInvalid: is_feedback_invalid);
    }

    private static string FormatHeartbeatTime(DateTimeOffset? sentAt) => sentAt?.ToString("HH:mm:ss.fff") ?? "--";

    private void RequireControlAuthority()
    {
        if (!HasControlAuthority)
            throw new InvalidOperationException("本站尚未取得有效 PLC 控制权，请先申请；连接成功不等于已授权。");
    }

    /// <summary>向 PLC 提交本站控制权操作，等待同序号应答及实际持有站确认。</summary>
    /// <param name="release">false 申请控制权，true 释放控制权。</param>
    /// <param name="cancellationToken">取消本地等待，不能撤销已提交给 PLC 的请求。</param>
    public async Task ChangeControlAuthorityAsync(bool release, CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        if (ControlStationCode is < 1 or > 3)
        {
            throw new InvalidOperationException("请先设置本站身份并重启程序。");
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _authorityCancellation.Token);
        var token = linked.Token;

        // 请求锁覆盖整个交接过程，防止下一次操作覆盖尚未应答的本站邮箱。
        await _authorityRequestGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var initial = AuthorityStatus;
            if (!initial.IsFresh)
            {
                throw new InvalidOperationException(initial.Error ?? "控制权反馈不可用");
            }

            // 申请和释放都受同一交接锁限制，PLC 受理时仍会独立复查。
            if (initial.Locked)
            {
                throw new InvalidOperationException("设备忙碌或故障下轴仍使能，暂不能交接控制权。");
            }

            bool is_owner = initial.Granted && initial.Owner == ControlStationCode;
            if (release && !is_owner)
            {
                throw new InvalidOperationException("本站未持有有效控制权，不能释放。");
            }

            // 首次从 PLC 应答号接续，之后使用本地上次请求号。无符号计数回绕时跳过 0。
            uint previous_sequence = _lastAuthoritySequence ?? initial.AckSequence;
            uint sequence = unchecked(previous_sequence + 1);
            if (sequence == 0)
            {
                sequence = 1;
            }
            _lastAuthoritySequence = sequence;

            ushort action = release ? ACTION_RELEASE : ACTION_REQUEST;
            await WriteAuthorityRequestAsync(action, sequence, token).ConfigureAwait(false);
            await WaitForAuthorityAckAsync(release, sequence, token).ConfigureAwait(false);
        }
        finally
        {
            _authorityRequestGate.Release();
        }
    }

    private async Task WriteAuthorityRequestAsync(ushort action, uint sequence, CancellationToken token)
    {
        await _operationGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var client = GetConnectedClient() ?? throw new InvalidOperationException("ADS 未连接");

            // PLC 以新序号受理请求。必须先写动作，最后写序号，写入异常时不自动重发。
            var action_request = new WriteRequest(client.DeviceId, StationPrefix + ".nAction", DataType.UInt16, action);
            await client.WriteAsync(action_request, token).ConfigureAwait(false);

            var sequence_request = new WriteRequest(client.DeviceId, StationPrefix + ".udiRequestSequence",
                DataType.UInt32, sequence);
            await client.WriteAsync(sequence_request, token).ConfigureAwait(false);
        }
        finally
        {
            _operationGate.Release();
        }
    }

    private async Task WaitForAuthorityAckAsync(bool release, uint sequence, CancellationToken token)
    {
        // 两次写入完成后才开始计时。等待期间不占 ADS 锁，由心跳任务继续刷新反馈。
        long started = Environment.TickCount64;
        while (Environment.TickCount64 - started < AUTHORITY_ACK_TIMEOUT_MS)
        {
            token.ThrowIfCancellationRequested();
            var status = AuthorityStatus;
            bool is_current_reply = status.IsFresh && status.AckSequence == sequence;
            if (is_current_reply)
            {
                if (status.Result != AUTHORITY_SUCCESS)
                {
                    throw new InvalidOperationException(DescribeAuthorityResult(status.Result));
                }

                // 释放只要求持有站已变更；申请还需要本站的授权位同时有效。
                bool is_released = release && status.Owner != ControlStationCode;
                bool is_granted = !release && status.Granted && status.Owner == ControlStationCode;
                if (is_released || is_granted)
                {
                    return;
                }
            }

            await Task.Delay(AUTHORITY_ACK_POLL_MS, token).ConfigureAwait(false);
        }

        throw new TimeoutException("未在 5 秒内收到同序号的 PLC 授权确认，请以实际反馈为准，勿视为交接成功。");
    }

    public static string DescribeAuthorityResult(ushort result) => result switch
    {
        1 => "操作成功",
        2 => "PLC 拒绝控制权操作，请检查运动、待执行命令、NC I/O 和轴使能状态。",
        3 => "PLC 返回旧版现场授权拒绝，请更新配套 PLC 程序。",
        4 => "本站心跳未建立或已超时。",
        5 => "本站不是当前控制权持有者，不能释放。",
        6 => "当前由更高优先级站点持有控制权。",
        _ => "PLC 拒绝无效的控制权操作。"
    };
}
