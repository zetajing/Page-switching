using InduLink.Protocols.Ads;

namespace Page_switching;

// 与轴服务统一使用 InduLink ADS 封装，本服务只提供反馈读取。
public sealed class MachineMonitorService : IDisposable, IAsyncDisposable
{
    private readonly MachineMonitorOptions _options;
    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private readonly CancellationTokenSource _lifetime = new();
    private readonly object _stateSync = new();
    // 刷新与清理都受 _refreshGate 保护；句柄的创建、缓存和释放交给 DLL。
    private AdsClient? _client;
    private bool _resetClient;
    private MachineMonitorSnapshot _snapshot = new();
    private long? _lastSuccessTick;
    private long? _lastHeartbeatTick;
    private long? _failureSinceTick;
    private uint? _lastHeartbeat;
    private bool _heartbeatConfirmed;
    private bool _disposed;
    private Task? _disposeTask;
    // RefreshAsync 不重入，保留当前读取步骤，超时时能直接定位变量。
    private string _readOperation = "连接";

    public MachineMonitorService(MachineMonitorOptions options)
    {
        ValidateOptions(options);
        _options = options;
    }

    private static void ValidateOptions(MachineMonitorOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(options.SnapshotSymbol))
        {
            throw new ArgumentException("监控结构体地址不能为空。", nameof(options));
        }

        bool has_invalid_timeout = options.ConnectTimeoutMilliseconds <= 0
            || options.OperationTimeoutMilliseconds <= 0
            || options.RefreshTimeoutMilliseconds <= 0
            || options.StaleAfterMilliseconds <= 0
            || options.ReconnectIntervalMilliseconds <= 0;
        if (has_invalid_timeout)
        {
            throw new ArgumentException("监控超时必须大于零。", nameof(options));
        }
    }

    // 显示前检查反馈时间与心跳，不能把历史数据当成实时状态。
    public MachineMonitorSnapshot LatestSnapshot
    {
        get
        {
            lock (_stateSync)
            {
                // 先看连接和整帧时效，再判断 PLC 是否仍在更新心跳。
                bool is_connected = !_disposed && _client?.IsConnected == true;
                var snapshot = _snapshot with { IsConnected = is_connected };
                if (!is_connected)
                {
                    string reason = _disposed ? "监控已停止" : snapshot.ErrorMessage ?? "监控未连接";
                    return snapshot.WithoutAvailability(MachineMonitorQuality.Disconnected, reason);
                }

                int stale_after_ms = _options.StaleAfterMilliseconds;
                decimal stale_after_seconds = stale_after_ms / 1000m;
                bool is_frame_stale = _lastSuccessTick.HasValue && HasElapsed(_lastSuccessTick.Value, stale_after_ms);
                if (is_frame_stale)
                {
                    return snapshot.WithoutAvailability(MachineMonitorQuality.Stale, $"超过 {stale_after_seconds} 秒未收到有效反馈");
                }

                if (!snapshot.Heartbeat.IsAvailable)
                {
                    string reason = snapshot.Heartbeat.ErrorMessage ?? "未读取";
                    return snapshot.WithoutMachineAvailability(snapshot.OverallQuality, "PLC 心跳不可用：" + reason);
                }

                bool is_heartbeat_stalled = _lastHeartbeatTick.HasValue
                    && HasElapsed(_lastHeartbeatTick.Value, stale_after_ms);
                if (is_heartbeat_stalled)
                {
                    return snapshot.WithoutMachineAvailability(
                        MachineMonitorQuality.HeartbeatStalled, $"PLC 心跳超过 {stale_after_seconds} 秒未变化");
                }

                if (!_heartbeatConfirmed)
                {
                    return snapshot.WithoutMachineAvailability(
                        MachineMonitorQuality.WaitingHeartbeat, "等待 PLC 心跳变化确认机器状态");
                }

                return snapshot;
            }
        }
    }

    // 调试入口：连接 → 读取监控结构体 → 保存结果。忙时跳过本轮，不排队。
    public async Task<MachineMonitorSnapshot> RefreshAsync(bool includeAxes, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_stateSync)
        {
            if (_disposed || !_refreshGate.Wait(0)) return LatestSnapshot;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token, cancellationToken);
        var startedAt = Environment.TickCount64;
        var timeoutMilliseconds = _options.ConnectTimeoutMilliseconds;
        _readOperation = "连接";
        try
        {
            bool needsClientReset;
            lock (_stateSync)
            {
                // 重试间隔从上次失败算起，等待期间不建立新连接。
                bool is_waiting_to_retry = _failureSinceTick.HasValue
                    && !HasElapsed(_failureSinceTick.Value, _options.ReconnectIntervalMilliseconds);
                if (is_waiting_to_retry)
                {
                    return LatestSnapshot;
                }

                bool has_previous_failure = _resetClient || _failureSinceTick.HasValue;
                needsClientReset = has_previous_failure || (_client is not null && !_client.IsConnected);
            }

            if (needsClientReset)
            {
                await CloseClientAsync().ConfigureAwait(false);
            }

            lock (_stateSync)
            {
                _client ??= new AdsClient(new AdsClientOptions
                {
                    DeviceId = "beckhoff-monitor",
                    AmsNetId = _options.AmsNetId,
                    Port = _options.AdsPort,
                    ConnectTimeoutMilliseconds = _options.ConnectTimeoutMilliseconds,
                    OperationTimeoutMilliseconds = _options.OperationTimeoutMilliseconds,
                    ValidateTargetStateOnConnect = true
                });
            }
            timeout.CancelAfter(_options.ConnectTimeoutMilliseconds);
            timeout.Token.ThrowIfCancellationRequested();
            if (!_client.IsConnected)
            {
                // DLL 建连时探测 PLC 状态，使用与轴服务相同的连接和超时机制。
                await _client.ConnectAsync(timeout.Token).ConfigureAwait(false);
                OperationJournal.Record("ADS 诊断",
                    $"监控 ADS 已通过 InduLink 连接并确认 PLC 状态，目标={_options.AmsNetId}:{_options.AdsPort}");
            }
            timeout.Token.ThrowIfCancellationRequested();

            // DLL 复用句柄；单次请求超时与整轮读取超时仍分开计算。
            timeoutMilliseconds = _options.RefreshTimeoutMilliseconds;
            timeout.CancelAfter(timeoutMilliseconds);
            // 每轮只读一个结构体，直接转换为页面快照，不再逐字段收集错误。
            var symbol = _options.SnapshotSymbol.Trim();
            _readOperation = $"读取变量 {symbol}";
            PlcMachineMonitor frame;
            try
            {
                frame = await _client.ReadAnyAsync<PlcMachineMonitor>(
                    symbol, cancellationToken: timeout.Token).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // 调用方取消或本轮超时交给外层处理，不能当作符号错误。
                timeout.Token.ThrowIfCancellationRequested();
                var error = AdsDiagnostics.DescribeException(ex);
                // 在线修改后的旧句柄需要重建；单纯缺少符号或类型不匹配不靠重连解决。
                bool has_invalid_version = error.Contains("DeviceSymbolVersionInvalid", StringComparison.OrdinalIgnoreCase);
                bool has_missing_read_symbol = error.Contains("ReadAny", StringComparison.OrdinalIgnoreCase)
                    && error.Contains("DeviceSymbolNotFound", StringComparison.OrdinalIgnoreCase);
                _resetClient = has_invalid_version || has_missing_read_symbol;

                var message = $"读取 {_options.SnapshotSymbol} 失败：{error}；请核对配套 PLC 结构体是否已部署。";
                SaveFrame(new MachineMonitorSnapshot { IsConnected = true }
                    .WithoutAvailability(MachineMonitorQuality.Unavailable, message));
                if (!IsContractError(error))
                {
                    RecordCommunicationFailure(message, startedAt);
                }
                return LatestSnapshot;
            }

            var snapshot = frame.ToSnapshot(includeAxes);
            timeout.Token.ThrowIfCancellationRequested();
            SaveFrame(snapshot);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested || _lifetime.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            RecordCommunicationFailure($"监控超时（上限 {timeoutMilliseconds} ms）：{_readOperation}", startedAt);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("监控结构体布局不匹配", StringComparison.Ordinal))
        {
            SaveFrame(new MachineMonitorSnapshot { IsConnected = true }
                .WithoutAvailability(MachineMonitorQuality.Unavailable, ex.Message));
        }
        catch (Exception ex)
        {
            RecordCommunicationFailure(AdsDiagnostics.DescribeException(ex), startedAt);
        }
        finally
        {
            _refreshGate.Release();
        }
        return LatestSnapshot;
    }

    private void SaveFrame(MachineMonitorSnapshot snapshot)
    {
        lock (_stateSync)
        {
            if (_disposed) return;
            snapshot = snapshot with
            {
                LastSuccessTimestamp = _snapshot.LastSuccessTimestamp,
                HeartbeatLastChangedAt = _snapshot.HeartbeatLastChangedAt
            };
            if (snapshot.OverallQuality is MachineMonitorQuality.Good or MachineMonitorQuality.Partial)
            {
                _lastSuccessTick = Environment.TickCount64;
                snapshot = snapshot with { LastSuccessTimestamp = DateTimeOffset.UtcNow };
            }
            if (snapshot.Heartbeat.IsAvailable && snapshot.Heartbeat.Value is uint heartbeat)
            {
                // 首帧建立基线，之后变化才确认运行，同时支持计数回绕与 PLC 重启。
                if (!_lastHeartbeat.HasValue)
                {
                    _lastHeartbeatTick = Environment.TickCount64;
                }
                else if (heartbeat != _lastHeartbeat.Value)
                {
                    _heartbeatConfirmed = true;
                    _lastHeartbeatTick = Environment.TickCount64;
                    snapshot = snapshot with { HeartbeatLastChangedAt = DateTimeOffset.UtcNow };
                }
                _lastHeartbeat = heartbeat;
            }
            _snapshot = snapshot;
            _failureSinceTick = null;
        }
    }

    private void RecordCommunicationFailure(string message, long startedAt)
    {
        lock (_stateSync)
        {
            if (_disposed) return;
            // 每次实际连接或读取失败后重新计时，持续断线时也保留完整重试间隔。
            _failureSinceTick = Environment.TickCount64;
            _snapshot = _snapshot.WithoutAvailability(MachineMonitorQuality.Unavailable, message);
        }
        // 保留实际错误和变量步骤，偶发故障也能从主窗体操作记录中定位。
        OperationJournal.Record("ADS 诊断", $"监控读取失败：{message}；当前步骤={_readOperation}；本轮耗时={Environment.TickCount64 - startedAt} ms");
    }

    private static bool IsContractError(string message) =>
        message.Contains("未配置符号", StringComparison.Ordinal) ||
        message.Contains("DeviceSymbolNotFound", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("DeviceInvalidSize", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("DeviceInvalidData", StringComparison.OrdinalIgnoreCase) ||
        message.Contains("Marshalling", StringComparison.OrdinalIgnoreCase);

    private static bool HasElapsed(long timestamp, int milliseconds) =>
        Environment.TickCount64 - timestamp >= milliseconds;

    private async Task CloseClientAsync()
    {
        AdsClient? client;
        lock (_stateSync)
        {
            client = _client;
            _client = null;
            _resetClient = false;
            _lastHeartbeat = null;
            _lastHeartbeatTick = null;
            _heartbeatConfirmed = false;
            _snapshot = _snapshot with { HeartbeatLastChangedAt = null };
        }
        try
        {
            if (client is not null)
            {
                // DLL 集中释放自己的句柄，应用不再管理官方 SDK 的句柄生命周期。
                using var cleanup = new CancellationTokenSource(_options.OperationTimeoutMilliseconds);
                await client.DisconnectAsync(cleanup.Token).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            OperationJournal.Record("ADS 诊断", "清理监控句柄：" + AdsDiagnostics.DescribeException(ex));
        }
        finally
        {
            client?.Dispose();
        }
    }

    // 同步 Dispose 不阻塞界面，异步关闭等待同一个清理任务完成。
    public void Dispose() => _ = DisposeAsync();

    public ValueTask DisposeAsync()
    {
        lock (_stateSync)
        {
            if (_disposeTask is not null) return new ValueTask(_disposeTask);
            _disposed = true;
            // 先登记任务，取消回调再次 Dispose 时不会重复清理。
            _disposeTask = Task.Run(DisposeCoreAsync);
            return new ValueTask(_disposeTask);
        }
    }

    private async Task DisposeCoreAsync()
    {
        try
        {
            _lifetime.Cancel();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("监控取消失败：" + ex);
        }

        // 取消请求发出后，等正在执行的读取释放锁，再断开客户端。
        await _refreshGate.WaitAsync().ConfigureAwait(false);
        try
        {
            await CloseClientAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("监控连接清理失败：" + ex);
        }
        finally
        {
            _refreshGate.Release();
            _refreshGate.Dispose();
            _lifetime.Dispose();
        }
    }
}
