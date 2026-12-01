using InduLink.Abstractions;
using InduLink.Protocols.Ads;

namespace Page_switching;

// 手动控制：只提交使能、复位、回零、停止和点动命令；执行结果由反馈读取。
public sealed partial class AxisService
{
    // 保留手动页原有速度上限；各轴还受 PLC 实际配置约束。
    public const int ManualJogSpeedCeiling = 180;

    public bool CanControlAll
    {
        get
        {
            // 先检查公共条件，再逐轴检查符号；任意一项缺失都不能开放全轴操作。
            if (WaveOperationActive || !IsConnected || !HasControlAuthority)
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
        if (WaveOperationActive || !IsConnected || !HasControlAuthority)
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
        var symbols = new string[_options.AxisSymbols.Count];
        for (int i = 0; i < symbols.Length; i++)
        {
            symbols[i] = _options.AxisSymbols[i].EnableCommand;
        }
        return WriteAllAsync(symbols, enabled, cancellationToken);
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
        var symbols = new string[_options.AxisSymbols.Count];
        for (int i = 0; i < symbols.Length; i++)
        {
            symbols[i] = _options.AxisSymbols[i].ResetAlarmCommand;
        }
        return PulseAllAsync(symbols, cancellationToken);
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
        var symbols = new string[_options.AxisSymbols.Count];
        for (int i = 0; i < symbols.Length; i++)
        {
            symbols[i] = _options.AxisSymbols[i].HomeCommand;
        }
        return PulseAllAsync(symbols, cancellationToken);
    }

    // 将四根轴的 StopCommand 置位 50 毫秒后复位。
    public Task StopAllAsync(CancellationToken cancellationToken)
    {
        var symbols = new string[_options.AxisSymbols.Count];
        for (int i = 0; i < symbols.Length; i++)
        {
            symbols[i] = _options.AxisSymbols[i].StopCommand;
        }
        return PulseAllAsync(symbols, cancellationToken);
    }

    // 触发指定轴的 HomeCommand，使该轴开始回零。
    public Task HomeAxisAsync(int axisNumber, CancellationToken cancellationToken)
    {
        ValidateAxisNumber(axisNumber);
        return PulseAxisAsync(axisNumber, _options.AxisSymbols[axisNumber - 1].HomeCommand, cancellationToken);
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
    internal async Task WaitForJogStoppedAsync(int axisNumber, bool positive, CancellationToken cancellationToken)
    {
        ValidateAxisNumber(axisNumber);
        var map = _options.AxisSymbols[axisNumber - 1];
        string direction = positive ? map.JogPositiveCommand : map.JogNegativeCommand;
        string stopped = $"GVL_axis.Axis{axisNumber}.xStopped";
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(5000);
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
                    // 清方向后首帧只作基线；PLC 必须刷新心跳，防止使用点动前的停稳值。
                    bool fresh = ReferenceEquals(previousClient, client) && previousHeartbeat.HasValue
                        && previousHeartbeat.Value != frame.Heartbeat;
                    previousClient = client;
                    previousHeartbeat = frame.Heartbeat;
                    if (fresh)
                    {
                        symbol = direction;
                        bool directionOn = await client.ReadAnyAsync<bool>(symbol, cancellationToken: token).ConfigureAwait(false);
                        if (!directionOn)
                        {
                            // 全部停稳时基础帧足够；其他轴在动时读取本轴停稳位。
                            symbol = stopped;
                            bool axisStopped = frame.AxesStopped ||
                                await client.ReadAnyAsync<bool>(symbol, cancellationToken: token).ConfigureAwait(false);
                            token.ThrowIfCancellationRequested();
                            if (axisStopped) return;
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
                await Task.Delay(100, token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"5 秒内未收到有效停稳确认，请检查 {direction} 和 {stopped}。");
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
            var client = GetConnectedClient() ?? throw new InvalidOperationException("ADS 尚未连接。");
            RequireControlAuthority();
            if (WaveOperationActive)
            {
                throw new InvalidOperationException("造波会话进行中，请先停止造波再手动操作。");
            }
            var setRequests = CreateWriteRequests(client, symbols, true);
            var resetRequests = CreateWriteRequests(client, symbols, false);
            Exception? commandError = null; // 撤销也失败时，仍须保留最初的提交或取消原因。
            try
            {
                await client.WriteManyAsync(setRequests, cancellationToken).ConfigureAwait(false);
                await Task.Delay(50, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                commandError = ex;
                if (ex is OperationCanceledException)
                {
                    throw;
                }
                commandError = new InvalidOperationException(
                    $"手动命令提交失败（{string.Join(", ", symbols)}）：{AdsDiagnostics.DescribeException(ex)}", ex);
                throw commandError;
            }
            finally
            {
                // 置位可能部分成功；即使取消，也按原轴顺序尝试复位，超时由 ADS 客户端控制。
                try
                {
                    await client.WriteManyAsync(resetRequests, CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    var resetError = new InvalidOperationException(
                        $"撤销手动命令失败（{string.Join(", ", symbols)}）：{AdsDiagnostics.DescribeException(ex)}；请核对 PLC 请求位和轴状态。", ex);
                    if (commandError is not null)
                    {
                        throw new AggregateException(commandError.Message + "；" + resetError.Message, commandError, resetError);
                    }
                    throw resetError;
                }
            }
        }
        finally
        {
            _operationGate.Release();
        }
    }

    // 单轴只提交一个符号，其余置位、50 ms 等待、取消和撤销流程与全轴共用。
    private Task PulseAxisAsync(
        int axisNumber,
        string symbol,
        CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        ValidateAxisNumber(axisNumber);
        if (string.IsNullOrWhiteSpace(symbol))
        {
            throw new InvalidOperationException($"轴 {axisNumber} 尚未配置 ADS 控制符号。");
        }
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
