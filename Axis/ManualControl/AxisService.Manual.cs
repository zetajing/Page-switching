using InduLink.Abstractions;
using InduLink.Protocols.Ads;

namespace Page_switching;

// 手动控制：只提交使能、复位、回零、停止和点动命令；执行结果由反馈读取。
public sealed partial class AxisService
{
    // 保留手动页原有速度上限；各轴还受 PLC 实际配置约束。
    public const int ManualJogSpeedCeiling = 180;
    private const int FEEDBACK_TIMEOUT_SECONDS = 5;
    private const int FEEDBACK_POLL_INTERVAL_MS = 100;
    private const int MANUAL_PULSE_MILLISECONDS = 50;
    private const int HOME_PREPARATION_TIMEOUT_MILLISECONDS = 1000;

    // 单轴和全轴使用同一份设备许可，按钮只额外核对各自所需的地址。
    private bool can_control_manually => !WaveOperationActive && IsConnected && HasControlAuthority;

    public bool CanControlAll
    {
        get
        {
            // 先检查公共条件，再逐轴检查符号；任意一项缺失都不能开放全轴操作。
            if (!can_control_manually)
            {
                return false;
            }

            foreach (var map in _options.AxisSymbols)
            {
                if (string.IsNullOrWhiteSpace(map.EnableCommand) ||
                    string.IsNullOrWhiteSpace(map.ResetAlarmCommand) ||
                    string.IsNullOrWhiteSpace(map.HomeCommand) ||
                    string.IsNullOrWhiteSpace(map.StopCommand))
                {
                    return false;
                }
            }
            return true;
        }
    }

    // 判断指定轴是否已连接，并且已经配置回零、停止和点动变量。
    public bool CanControlAxis(int axisNumber)
    {
        ValidateAxisNumber(axisNumber);
        var map = _options.AxisSymbols[axisNumber - 1];
        if (!can_control_manually)
        {
            return false;
        }
        if (string.IsNullOrWhiteSpace(map.HomeCommand) ||
            string.IsNullOrWhiteSpace(map.StopCommand) ||
            string.IsNullOrWhiteSpace(map.JogSpeedCommand) ||
            string.IsNullOrWhiteSpace(map.JogPositiveCommand) ||
            string.IsNullOrWhiteSpace(map.JogNegativeCommand))
        {
            return false;
        }
        return true;
    }

    // 将四根轴的 EnableCommand 全部写为 true。
    public Task EnableAllAsync(CancellationToken cancellationToken) => SetAllEnabledAsync(true, cancellationToken);

    // 将四根轴的 EnableCommand 全部写为 false。
    public Task DisableAllAsync(CancellationToken cancellationToken) => SetAllEnabledAsync(false, cancellationToken);

    // 使能和撤使能使用同一组地址，按轴号顺序提交。
    private Task SetAllEnabledAsync(bool enabled, CancellationToken cancellationToken)
    {
        var command_symbols = _options.AxisSymbols
            .Select(static axis => axis.EnableCommand).ToArray();
        return WriteAllAsync(command_symbols, enabled, cancellationToken);
    }

    // 单轴使能沿用批量写入的门锁、控制权和造波互锁，只提交本轴符号。
    public Task SetAxisEnabledAsync(int axisNumber, bool enabled, CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        ValidateAxisNumber(axisNumber);
        string symbol = _options.AxisSymbols[axisNumber - 1].EnableCommand;
        if (string.IsNullOrWhiteSpace(symbol))
        {
            throw new InvalidOperationException($"轴 {axisNumber} 尚未配置 ADS 控制符号。");
        }
        return WriteAllAsync(new string[] { symbol }, enabled, cancellationToken);
    }

    // 写入成功只说明命令已送达。等待期间只读反馈，绝不重复写使能位。
    internal async Task WaitForEnabledFeedbackAsync(int axisNumber, bool enabled, CancellationToken cancellationToken)
    {
        ValidateAxisNumber(axisNumber);
        var client = GetConnectedClient() ?? throw new InvalidOperationException("ADS 尚未连接。");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(FEEDBACK_TIMEOUT_SECONDS));
        var token = timeout.Token;
        uint? firstHeartbeat = null;
        try
        {
            while (true)
            {
                await _operationGate.WaitAsync(token).ConfigureAwait(false);
                try
                {
                    if (!ReferenceEquals(client, GetConnectedClient()))
                        throw new InvalidOperationException("ADS 连接已改变，不能沿用上次命令的反馈。");

                    var frame = await client.ReadAnyAsync<PlcMachineMonitor>(
                        _options.SnapshotSymbol, cancellationToken: token).ConfigureAwait(false);
                    frame.ValidateLayout();
                    firstHeartbeat ??= frame.Heartbeat;

                    // 写入后的第一帧只作基线。撤使能尤其不能把无效反馈的默认 false 当成成功。
                    var axis = GetAxisFeedback(frame, axisNumber);
                    if (frame.Heartbeat != firstHeartbeat && axis.Enabled == enabled)
                    {
                        bool valid = await ReadEnableFeedbackValidAsync(client, axisNumber, frame.Heartbeat, token)
                            .ConfigureAwait(false);
                        token.ThrowIfCancellationRequested();
                        if (valid) return;
                    }
                }
                finally
                {
                    _operationGate.Release();
                }

                // 间隔等待时不能占住 ADS，停车和心跳仍能正常提交。
                await Task.Delay(FEEDBACK_POLL_INTERVAL_MS, token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"{FEEDBACK_TIMEOUT_SECONDS} 秒内未收到符合请求的有效使能反馈。");
        }
    }

    // 使能位来自基础帧，NC 反馈有效位来自同一心跳的诊断帧。
    private static async Task<bool> ReadEnableFeedbackValidAsync(
        AdsClient client, int axisNumber, uint heartbeat, CancellationToken token)
    {
        var diagnostics = await client.ReadAnyAsync<PlcManualDiagnostics>(
            PlcManualDiagnostics.Symbol, cancellationToken: token).ConfigureAwait(false);
        if (diagnostics.Version != PlcManualDiagnostics.LayoutVersion ||
            diagnostics.Size != PlcManualDiagnostics.ByteSize)
            throw new InvalidDataException("手动诊断布局不匹配。");

        if (diagnostics.Heartbeat != heartbeat) return false;

        return axisNumber switch
        {
            1 => diagnostics.Axis1.FeedbackValid,
            2 => diagnostics.Axis2.FeedbackValid,
            3 => diagnostics.Axis3.FeedbackValid,
            4 => diagnostics.Axis4.FeedbackValid,
            _ => throw new ArgumentOutOfRangeException(nameof(axisNumber))
        };
    }

    private static PlcAxisMonitor GetAxisFeedback(PlcMachineMonitor frame, int axisNumber)
    {
        return axisNumber switch
        {
            1 => frame.Axis1,
            2 => frame.Axis2,
            3 => frame.Axis3,
            4 => frame.Axis4,
            _ => throw new ArgumentOutOfRangeException(nameof(axisNumber))
        };
    }

    // 将一组布尔变量批量写成指定值。
    private async Task WriteAllAsync(
        IReadOnlyList<string> symbols,
        bool value,
        CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var client = GetConnectedClient() ?? throw new InvalidOperationException("ADS 尚未连接。");
            RequireControlAuthority();
            if (WaveOperationActive)
            {
                throw new InvalidOperationException("造波会话进行中，请先停止造波再手动操作。");
            }
            await client.WriteManyAsync(CreateWriteRequests(client, symbols, value), cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            _operationGate.Release();
        }
    }

    // 将四根轴的 ResetAlarmCommand 置位 50 毫秒后复位。
    public Task ResetAlarmsAsync(CancellationToken cancellationToken)
    {
        var command_symbols = _options.AxisSymbols
            .Select(static axis => axis.ResetAlarmCommand).ToArray();
        return PulseAllAsync(command_symbols, cancellationToken);
    }

    // 本轴报警复位复用原有 50 ms 脉冲，取消时仍尝试清零。
    public Task ResetAxisAlarmAsync(int axisNumber, CancellationToken cancellationToken)
    {
        ValidateAxisNumber(axisNumber);
        string symbol = _options.AxisSymbols[axisNumber - 1].ResetAlarmCommand;
        return PulseAxisAsync(axisNumber, symbol, cancellationToken);
    }

    // 将四根轴的 HomeCommand 置位 50 毫秒后复位。
    public Task HomeAllAsync(CancellationToken cancellationToken)
    {
        var command_symbols = _options.AxisSymbols
            .Select(static axis => axis.HomeCommand).ToArray();
        return PulseAllAsync(command_symbols, cancellationToken);
    }

    internal Task HomeAllAsync(IReadOnlyList<double> home_offsets, CancellationToken token)
    {
        if (home_offsets.Count != _options.AxisSymbols.Count)
            throw new ArgumentException("原点偏移数量必须与轴数一致。", nameof(home_offsets));
        // 任一轴需要偏移时，按轴顺序准备整组参数。全为零时无需访问偏移变量。
        foreach (double offset in home_offsets)
        {
            if (offset != 0)
            {
                return PulseHomeAsync(1, home_offsets, token);
            }
        }

        return HomeAllAsync(token);
    }

    // 将四根轴的 StopCommand 置位 50 毫秒后复位。
    public Task StopAllAsync(CancellationToken cancellationToken)
    {
        var command_symbols = _options.AxisSymbols
            .Select(static axis => axis.StopCommand).ToArray();
        return PulseAllAsync(command_symbols, cancellationToken);
    }

    // 触发指定轴的 HomeCommand，使该轴开始回零。
    public Task HomeAxisAsync(int axisNumber, CancellationToken cancellationToken)
    {
        ValidateAxisNumber(axisNumber);
        return PulseAxisAsync(axisNumber, _options.AxisSymbols[axisNumber - 1].HomeCommand, cancellationToken);
    }

    internal Task HomeAxisAsync(int axis_number, double home_offset, CancellationToken token)
    {
        ValidateAxisNumber(axis_number);
        if (home_offset == 0)
        {
            return HomeAxisAsync(axis_number, token);
        }

        double[] home_offsets = { home_offset };
        return PulseHomeAsync(axis_number, home_offsets, token);
    }

    private async Task PulseHomeAsync(int first_axis, IReadOnlyList<double> home_offsets,
        CancellationToken token)
    {
        ThrowIfDisposed();
        await _operationGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var client = GetManualCommandClient();
            string[] symbols;
            // 回原准备限时，避免参数读取长时间占住停止和心跳共用的 ADS 锁。
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                deadline.CancelAfter(HOME_PREPARATION_TIMEOUT_MILLISECONDS);
                try
                {
                    symbols = await StageHomeOffsetsAsync(client, first_axis, home_offsets,
                        deadline.Token).ConfigureAwait(false);
                    deadline.Token.ThrowIfCancellationRequested();
                }
                catch (OperationCanceledException) when (deadline.IsCancellationRequested
                    && !token.IsCancellationRequested)
                {
                    throw new TimeoutException("原点偏移准备超时，回原命令尚未发送。");
                }
            }
            // 读参期间可能已失去控制权，提交运动请求前再核对一次。
            await SendManualPulseAsync(GetManualCommandClient(), symbols, token)
                .ConfigureAwait(false);
        }
        finally
        {
            _operationGate.Release();
        }
    }

    private async Task<string[]> StageHomeOffsetsAsync(AdsClient client, int first_axis,
        IReadOnlyList<double> home_offsets, CancellationToken token)
    {
        var symbols = new string[home_offsets.Count];
        var writes = new List<WriteRequest>();
        for (int index = 0; index < symbols.Length; index++)
        {
            int axis_number = first_axis + index;
            double home_offset = home_offsets[index];
            if (!double.IsFinite(home_offset))
                throw new ArgumentException($"轴 {axis_number} 的原点偏移必须是有限数值。");

            string home_symbol = _options.AxisSymbols[axis_number - 1].HomeCommand;
            symbols[index] = home_symbol;
            string mode_symbol = $"GVL_motion.aSensorHome[{axis_number}].is_enabled";
            if (home_offset == 0 || !await client.ReadAnyAsync<bool>(mode_symbol,
                    cancellationToken: token).ConfigureAwait(false)) continue;

            string mailbox = $"{StationPrefix}.aAxis[{axis_number}]";
            // 仅使用确认属于本站、本轴的邮箱，不能绕过自定义回原地址误发另一轴。
            if (!string.Equals(home_symbol, mailbox + ".gohome",
                    StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"轴 {axis_number} 的回原地址不支持带偏移请求。");

            string offset_command = mailbox + ".xHomeWithOffset";
            if (await client.ReadAnyAsync<bool>(offset_command, cancellationToken: token)
                    .ConfigureAwait(false))
                throw new InvalidOperationException($"轴 {axis_number} 的带偏移回原请求尚未清除。");

            symbols[index] = offset_command;
            writes.Add(new WriteRequest(client.DeviceId, mailbox + ".lrHomeOffset",
                DataType.Double, home_offset));
        }

        // 先写完所有偏移再发回原脉冲，读参或写参失败时没有新的运动请求。
        if (writes.Count > 0)
            await client.WriteManyAsync(writes, token).ConfigureAwait(false);
        return symbols;
    }

    // 触发指定轴的 StopCommand，使该轴停止运动。
    public Task StopAxisAsync(int axisNumber, CancellationToken cancellationToken)
    {
        ValidateAxisNumber(axisNumber);
        return PulseAxisAsync(axisNumber, _options.AxisSymbols[axisNumber - 1].StopCommand, cancellationToken);
    }

    // 输入框按选中轴取限值；读取设备参数无需占有控制权。
    public async Task<double> ReadJogSpeedLimitAsync(int axisNumber, CancellationToken token)
    {
        ThrowIfDisposed();
        ValidateAxisNumber(axisNumber);
        await _operationGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var client = GetConnectedClient() ?? throw new InvalidOperationException("ADS 尚未连接。");
            return await ReadJogSpeedLimitAsync(client, axisNumber, token).ConfigureAwait(false);
        }
        finally
        {
            _operationGate.Release();
        }
    }

    // 调用方已取得 ADS 门锁，只读本轴速度；PLC 使用相同的有效参数范围。
    private static async Task<double> ReadJogSpeedLimitAsync(AdsClient client, int axisNumber, CancellationToken token)
    {
        var symbol = $"GVL_motion.aConfig[{axisNumber}].lrMaxVelocity";
        var limit = await client.ReadAnyAsync<double>(symbol, cancellationToken: token).ConfigureAwait(false);
        if (!(limit > 0 && limit < 1.0E12))
            throw new InvalidDataException($"轴 {axisNumber} 的点动速度上限无效，请检查 {symbol}。");
        return Math.Min(ManualJogSpeedCeiling, limit);
    }

    // 写入点动速度和方向变量；按下时写 true，松开时写 false。
    public async Task JogAsync(
        int axisNumber,
        bool positive,
        bool start,
        double speed,
        CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        ValidateAxisNumber(axisNumber);

        var map = _options.AxisSymbols[axisNumber - 1];
        var commandSymbol = positive ? map.JogPositiveCommand : map.JogNegativeCommand;
        if (string.IsNullOrWhiteSpace(commandSymbol) || (start && string.IsNullOrWhiteSpace(map.JogSpeedCommand)))
        {
            throw new InvalidOperationException($"轴 {axisNumber} 尚未完整配置 ADS 点动速度和方向符号。");
        }

        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var client = GetConnectedClient() ?? throw new InvalidOperationException("ADS 尚未连接。");
            if (start)
            {
                RequireControlAuthority();
                if (WaveOperationActive)
                {
                    throw new InvalidOperationException("造波会话进行中，禁止点动。");
                }
                double magnitude = Math.Abs(speed);
                if (!double.IsFinite(magnitude) || magnitude == 0)
                    throw new InvalidOperationException($"轴 {axisNumber} 的点动速度必须是大于零的有限幅值。");

                // 按下时重新取限值，防止输入框仍显示旧配置。松开仅清方向，无需读参。
                double limit = await ReadJogSpeedLimitAsync(client, axisNumber, cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (magnitude > limit)
                    throw new InvalidOperationException($"轴 {axisNumber} 的点动速度 {magnitude} 超过当前上限 {limit}。");
                RequireControlAuthority();
                await client.WriteAsync(
                    new WriteRequest(client.DeviceId, map.JogSpeedCommand, DataType.Double, magnitude),
                    cancellationToken).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            await client.WriteAsync(
                new WriteRequest(client.DeviceId, commandSymbol, DataType.Bool, start),
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _operationGate.Release();
        }
    }

    // 松开后确认的是本次点动实际写入的方向位，以及 PLC 计算的停稳状态。
    internal Task<double?> WaitForJogStoppedAsync(int axisNumber, bool positive, CancellationToken cancellationToken)
    {
        ValidateAxisNumber(axisNumber);
        var map = _options.AxisSymbols[axisNumber - 1];
        string direction = positive ? map.JogPositiveCommand : map.JogNegativeCommand;
        return WaitForStoppedAsync(axisNumber, direction, cancellationToken);
    }

    // 单轴停车只看目标轴。全停传入空轴号，必须等 PLC 确认四轴都停稳。
    internal Task WaitForStopFeedbackAsync(int? axisNumber, CancellationToken cancellationToken)
    {
        if (axisNumber.HasValue) ValidateAxisNumber(axisNumber.Value);
        return WaitForStoppedAsync(axisNumber, null, cancellationToken);
    }

    private async Task<double?> WaitForStoppedAsync(int? axisNumber, string? direction, CancellationToken cancellationToken)
    {
        string stopped = axisNumber.HasValue ? $"GVL_axis.Axis{axisNumber}.xStopped" : _options.SnapshotSymbol;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(FEEDBACK_TIMEOUT_SECONDS));
        var token = timeout.Token;
        AdsClient? previousClient = null;
        uint? previousHeartbeat = null;
        try
        {
            while (true)
            {
                await _operationGate.WaitAsync(token).ConfigureAwait(false);
                string symbol = _options.SnapshotSymbol;
                try
                {
                    var client = GetConnectedClient() ?? throw new InvalidOperationException("ADS 尚未连接。");
                    var frame = await client.ReadAnyAsync<PlcMachineMonitor>(symbol, cancellationToken: token).ConfigureAwait(false);
                    frame.ValidateLayout();
                    // 命令结束后的首帧只作基线，同一连接的心跳更新后才判断停稳。
                    bool is_same_client = ReferenceEquals(previousClient, client);
                    bool has_heartbeat_changed = previousHeartbeat.HasValue
                        && previousHeartbeat.Value != frame.Heartbeat;
                    bool is_new_feedback = is_same_client && has_heartbeat_changed;

                    previousClient = client;
                    previousHeartbeat = frame.Heartbeat;
                    if (is_new_feedback)
                    {
                        // 松开点动还要核实原方向已清零，主动停车本身不写方向位。
                        bool directionOn = false;
                        if (direction is not null)
                        {
                            symbol = direction;
                            directionOn = await client.ReadAnyAsync<bool>(symbol, cancellationToken: token)
                                .ConfigureAwait(false);
                        }

                        bool stoppedConfirmed = frame.AxesStopped;
                        if (!directionOn && !stoppedConfirmed && axisNumber.HasValue)
                        {
                            symbol = stopped;
                            stoppedConfirmed = await client.ReadAnyAsync<bool>(symbol, cancellationToken: token)
                                .ConfigureAwait(false);
                        }

                        token.ThrowIfCancellationRequested();
                        if (!directionOn && stoppedConfirmed)
                        {
                            // 短点动可能发生在两次界面刷新之间。复用确认帧的位置，不增加 ADS 读取。
                            if (direction is null || !axisNumber.HasValue) return null;
                            double position = GetAxisFeedback(frame, axisNumber.Value).ActualPosition;
                            return double.IsFinite(position) ? position : null;
                        }
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    throw new InvalidOperationException($"读取 {symbol} 失败：{AdsDiagnostics.DescribeException(ex)}", ex);
                }
                finally
                {
                    _operationGate.Release();
                }

                // 等待下一轮时释放 ADS 门锁，停止按钮和控制站心跳仍可按原方式提交。
                await Task.Delay(FEEDBACK_POLL_INTERVAL_MS, token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            string symbols = direction is null ? stopped : $"{direction} 和 {stopped}";
            throw new TimeoutException($"{FEEDBACK_TIMEOUT_SECONDS} 秒内未收到有效停稳确认，请检查 {symbols}。");
        }
    }

    // 将四根轴的命令变量置位 50 毫秒，再全部复位。
    private async Task PulseAllAsync(
        IReadOnlyList<string> symbols,
        CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await SendManualPulseAsync(GetManualCommandClient(), symbols, cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            _operationGate.Release();
        }
    }

    // 调用者持有 ADS 锁，状态检查和写入使用同一条控制连接。
    private AdsClient GetManualCommandClient()
    {
        var client = GetConnectedClient() ?? throw new InvalidOperationException("ADS 尚未连接。");
        RequireControlAuthority();
        if (WaveOperationActive)
            throw new InvalidOperationException("造波会话进行中，请先停止造波再手动操作。");
        return client;
    }

    private static async Task SendManualPulseAsync(AdsClient client, IReadOnlyList<string> symbols,
        CancellationToken token)
    {
        var set_requests = CreateWriteRequests(client, symbols, true);
        var reset_requests = CreateWriteRequests(client, symbols, false);
        string addresses = string.Join(", ", symbols);
        Exception? command_error = null;
        try
        {
            await client.WriteManyAsync(set_requests, token).ConfigureAwait(false);
            await Task.Delay(MANUAL_PULSE_MILLISECONDS, token).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            command_error = ex;
            if (ex is OperationCanceledException) throw;
            command_error = new InvalidOperationException(
                $"手动命令提交失败（{addresses}）：{AdsDiagnostics.DescribeException(ex)}", ex);
            throw command_error;
        }
        finally
        {
            // 置位可能部分成功，即使取消也用原地址尝试清零。
            try
            {
                await client.WriteManyAsync(reset_requests, CancellationToken.None)
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                var reset_error = new InvalidOperationException(
                    $"撤销手动命令失败（{addresses}）：{AdsDiagnostics.DescribeException(ex)}；" +
                    "请核对 PLC 请求位和轴状态。", ex);
                if (command_error is not null)
                    throw new AggregateException(command_error.Message + "；" + reset_error.Message,
                        command_error, reset_error);
                throw reset_error;
            }
        }
    }

    // 单轴只提交一个符号，其余置位、50 ms 等待、取消和撤销流程与全轴共用。
    private Task PulseAxisAsync(
        int axisNumber,
        string symbol,
        CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        if (string.IsNullOrWhiteSpace(symbol))
        {
            throw new InvalidOperationException($"轴 {axisNumber} 尚未配置 ADS 控制符号。");
        }
        // PulseAllAsync 只操作传入的地址。单轴请求只传一个地址，共用置位和复位流程。
        return PulseAllAsync(new[] { symbol }, cancellationToken);
    }

    // 把变量地址和值转换成 ADS 批量写请求。
    private static IReadOnlyCollection<WriteRequest> CreateWriteRequests(
        AdsClient client,
        IReadOnlyList<string> symbols,
        bool value)
    {
        var requests = new List<WriteRequest>(symbols.Count);
        for (var index = 0; index < symbols.Count; index++)
        {
            var symbol = symbols[index];
            if (string.IsNullOrWhiteSpace(symbol))
            {
                throw new InvalidOperationException($"轴 {index + 1} 尚未配置 ADS 控制符号。");
            }

            requests.Add(new WriteRequest(client.DeviceId, symbol, DataType.Bool, value));
        }

        return requests;
    }
}
