using InduLink.Abstractions;
using System.Runtime.CompilerServices;
using InduLink.Protocols.Ads;

namespace Page_switching;

// 共享连接与生命周期入口；读取、手动、控制权、点位下发各在对应目录。
// 分部文件共用本连接和串行锁，避免各功能重复建立写连接。
// 各目录中的 partial AxisService 是同一个类，不是多个服务；页面共用 Mainpage 传入的实例。
public sealed partial class AxisService : IDisposable
{
    private readonly AxisServiceOptions _options;
    // 手动读写和控制权维护共用此门闩；不要为了简化调用而改成并发写命令。
    private readonly AdsOperationGate _operationGate = new();
    private readonly object _stateSync = new();
    // 连接成功后才持有客户端，连接状态直接取 ADS 客户端的反馈。
    private AdsClient? _adsClient;
    private string? _lastError;
    private bool _disposed;

    // 保存配置，并确认已经提供四根轴的变量映射。
    public AxisService(AxisServiceOptions options)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        if (string.IsNullOrWhiteSpace(options.SnapshotSymbol))
            throw new ArgumentException("监控结构体地址不能为空。", nameof(options));
        if (_options.AxisSymbols.Count != 4)
        {
            throw new ArgumentException("必须提供四个造波板轴的 ADS 符号映射。", nameof(options));
        }

        // 每根轴只创建一个对象；页面取得的是同一组对象，通信仍由本服务统一管理。
        Axis[] axes = new Axis[4];
        for (int index = 0; index < axes.Length; index++)
        {
            axes[index] = new Axis(this, index + 1);
        }
        Axes = Array.AsReadOnly(axes);
    }

    public IReadOnlyList<Axis> Axes { get; }

    // 离线验证可传入不联网的统计服务；生产入口仍使用上面的原构造函数。
    internal AxisService(AxisServiceOptions options, AxisRuntimeMonitoringService monitoring) : this(options)
    {
        _runtimeMonitoring = monitoring;
    }

    // 外部使用 1～4 的轴号，内部集合下标从 0 开始。
    public Axis GetAxis(int axisNumber)
    {
        ValidateAxisNumber(axisNumber);
        return Axes[axisNumber - 1];
    }

    public int RefreshIntervalMilliseconds => _options.RefreshIntervalMilliseconds;
    public string Unit => _options.Unit;
    public double MinimumPosition => _options.MinimumPosition;
    public double MaximumPosition => _options.MaximumPosition;
    public string? LastError
    {
        get { lock (_stateSync) return _lastError; }
    }

    public bool IsConnected => GetConnectedClient() is not null;

    public string ConnectionStateText
    {
        get
        {
            // ADS 连接成功仍可能读不到反馈；保留具体变量和底层错误，方便直接查问题。
            string? error = LastError;
            if (IsConnected)
            {
                if (!string.IsNullOrWhiteSpace(error)) return "ADS 已连接；" + error;
                if (ControlStationCode == 0) return "ADS 已连接，未配置本站身份";
                return HasControlAuthority ? "ADS 已连接，本站已授权" : "ADS 已连接，本站未授权";
            }

            return string.IsNullOrWhiteSpace(error) ? "ADS 未连接" : "ADS 未连接；" + error;
        }
    }

    // 仅启动阶段重试连接；首次成功即退出，不重放命令或重新申请控制权。
    internal async Task ConnectAtStartupAsync(Action<string> log, CancellationToken cancellationToken)
    {
        string? lastError = null;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await ConnectAsync(cancellationToken).ConfigureAwait(false);
                log("手动 ADS 连接成功");
                return;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // 同一种故障只记录一次；PLC 稍后上线时无需重启上位机。
                string error = AdsDiagnostics.DescribeException(ex);
                if (error != lastError)
                {
                    lastError = error;
                    log("手动 ADS 连接失败，3 秒后重试：" + error);
                    AdsDiagnostics.RecordException("手动 ADS 连接失败", ex);
                }
            }
            await Task.Delay(3000, cancellationToken).ConfigureAwait(false);
        }
    }

    // 根据配置的 AMS Net ID 和 ADS 端口连接 Beckhoff PLC。
    public async Task ConnectAsync(CancellationToken cancellationToken)
    {
        ThrowIfDisposed();

        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (IsConnected)
            {
                return;
            }

            ReleaseDisconnectedClient();
            await ConnectControlClientAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _operationGate.Release();
        }
    }

    private AdsClient? DetachControlClient()
    {
        lock (_stateSync)
        {
            var client = _adsClient;
            _adsClient = null;
            return client;
        }
    }

    private void ReleaseDisconnectedClient()
    {
        // 重连前先释放旧端口和句柄，避免界面继续显示失效反馈。
        var previous_client = DetachControlClient();
        _authorityStatus = ControlAuthorityStatus.Unavailable("ADS 正在连接");
        UpdateAxisSnapshots(CreateUnavailableSnapshots("ADS 正在连接"));
        previous_client?.Dispose();
    }

    private async Task ConnectControlClientAsync(CancellationToken cancellationToken)
    {
        var client = new AdsClient(new AdsClientOptions
        {
            DeviceId = "beckhoff-plc",
            AmsNetId = _options.AmsNetId,
            Port = _options.AdsPort,
            ConnectTimeoutMilliseconds = _options.ConnectTimeoutMilliseconds,
            OperationTimeoutMilliseconds = _options.OperationTimeoutMilliseconds,
            ValidateTargetStateOnConnect = true,
            EnableSumCommands = true
        });

        try
        {
            await client.ConnectAsync(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            lock (_stateSync)
            {
                _adsClient = client;
                _lastError = null;
            }
            StartAuthorityLoop();
        }
        catch (Exception ex)
        {
            lock (_stateSync)
            {
                _adsClient = null;
                _lastError = AdsDiagnostics.DescribeException(ex);
            }
            client.Dispose();

            throw;
        }
    }

    // 调用方持有操作锁并检查权限。排故时在此查看实际符号、类型和值。
    private static Task WriteAdsValueAsync(AdsClient client, string symbol, DataType type,
        object value, CancellationToken token)
    {
        var request = new WriteRequest(client.DeviceId, symbol, type, value);
        return client.WriteAsync(request, token);
    }

    // 断开 ADS 连接并释放客户端。
    public async Task DisconnectAsync(CancellationToken cancellationToken)
    {
        if (_disposed)
        {
            return;
        }

        await ShutdownWaveAsync().ConfigureAwait(false);
        await StopAuthorityLoopAsync().ConfigureAwait(false);
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var client = DetachControlClient();
            UpdateAxisSnapshots(CreateUnavailableSnapshots("ADS 未连接"));

            if (client is not null)
            {
                try
                {
                    if (client.IsConnected)
                    {
                        await client.DisconnectAsync(cancellationToken).ConfigureAwait(false);
                    }
                }
                finally
                {
                    client.Dispose();
                }
            }
        }
        finally
        {
            _operationGate.Release();
        }
    }

    // 界面状态和读写共用这一处判断，避免额外维护一份连接标志。
    private AdsClient? GetConnectedClient()
    {
        lock (_stateSync)
        {
            return _adsClient?.IsConnected == true ? _adsClient : null;
        }
    }

    // 检查轴号必须处于 1 到 4 之间。
    private static void ValidateAxisNumber(int axisNumber)
    {
        if (axisNumber is < 1 or > 4)
        {
            throw new ArgumentOutOfRangeException(nameof(axisNumber), "轴号必须为 1 到 4。");
        }
    }

    // 服务释放后继续调用时，立即抛出明确异常。
    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    // 关闭 ADS 连接并释放服务内部资源。
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            DisconnectAsync(CancellationToken.None).GetAwaiter().GetResult();
        }
        catch
        {
            // 窗体关闭阶段不再向用户抛出通信清理异常。
        }

        _disposed = true;
        EndRuntimeMonitoring("轴服务释放");
        _waveCancellation?.Dispose();
        _waveStopGate.Dispose();
        _operationGate.Dispose();
    }

    // 保留同一把串行门锁。通过调用方法名记录心跳排队时，实际占用门锁最久的操作。
    private sealed class AdsOperationGate : IDisposable
    {
        private readonly SemaphoreSlim _gate = new(1, 1);
        private readonly object _timingSync = new();
        private string? _operation;
        private long _acquiredAt;
        private long _operationWaitMilliseconds;
        private long? _heartbeatQueuedAt;
        private string? _longestOperation;
        private long _longestWaitMilliseconds;
        private long _longestHeldMilliseconds;
        private long _longestOverlapMilliseconds;

        internal readonly record struct HeartbeatTiming(
            long WaitMilliseconds, string? BlockingOperation,
            long BlockingWaitMilliseconds, long BlockingHeldMilliseconds, long BlockingOverlapMilliseconds);

        internal async Task WaitAsync(CancellationToken token, [CallerMemberName] string operation = "")
        {
            long queuedAt = Environment.TickCount64;
            await _gate.WaitAsync(token).ConfigureAwait(false);
            lock (_timingSync)
            {
                _operation = operation;
                _acquiredAt = Environment.TickCount64;
                _operationWaitMilliseconds = _acquiredAt - queuedAt;
            }
        }

        internal async Task<HeartbeatTiming> WaitForHeartbeatAsync(CancellationToken token)
        {
            long queuedAt = Environment.TickCount64;
            lock (_timingSync)
            {
                _heartbeatQueuedAt = queuedAt;
                _longestOperation = null;
                _longestWaitMilliseconds = 0;
                _longestHeldMilliseconds = 0;
                _longestOverlapMilliseconds = 0;
            }
            try
            {
                await WaitAsync(token, "控制站心跳及反馈").ConfigureAwait(false);
                lock (_timingSync)
                {
                    return new(_acquiredAt - queuedAt, _longestOperation,
                        _longestWaitMilliseconds, _longestHeldMilliseconds, _longestOverlapMilliseconds);
                }
            }
            finally
            {
                lock (_timingSync)
                    _heartbeatQueuedAt = null;
            }
        }

        internal void Release()
        {
            lock (_timingSync)
            {
                if (_heartbeatQueuedAt.HasValue)
                {
                    long now = Environment.TickCount64;
                    // 用实际重叠时间比较各操作，排在心跳前面的多次操作都能被记录。
                    long overlap = now - Math.Max(_heartbeatQueuedAt.Value, _acquiredAt);
                    if (overlap > _longestOverlapMilliseconds)
                    {
                        _longestOperation = _operation;
                        _longestWaitMilliseconds = _operationWaitMilliseconds;
                        _longestOverlapMilliseconds = overlap;
                        _longestHeldMilliseconds = now - _acquiredAt;
                    }
                }
                _operation = null;
            }
            _gate.Release();
        }

        public void Dispose() => _gate.Dispose();
    }
}
