using System.Runtime.CompilerServices;
using InduLink.Protocols.Ads;

namespace Page_switching;

// 共享连接与生命周期入口；读取、手动、控制权、点位下发各在对应目录。
// 分部文件共用本连接和串行锁，避免各功能重复建立写连接。
// 各目录中的 partial AxisService 是同一个类，不是多个服务；页面共用 Mainpage 传入的实例。
public sealed partial class AxisService : IDisposable
{
    private const int AXIS_COUNT = 4;
    private const int STARTUP_RETRY_SECONDS = 3;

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
        {
            throw new ArgumentException("监控结构体地址不能为空。", nameof(options));
        }

        if (_options.AxisSymbols.Count != AXIS_COUNT)
        {
            throw new ArgumentException("必须提供四个造波板轴的 ADS 符号映射。", nameof(options));
        }

        // 每根轴只创建一个对象；页面取得的是同一组对象，通信仍由本服务统一管理。
        Axis[] axes = new Axis[AXIS_COUNT];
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
        get
        {
            lock (_stateSync)
            {
                return _lastError;
            }
        }
    }

    public bool IsConnected => GetConnectedClient() is not null;

    public string ConnectionStateText
    {
        get
        {
            // ADS 连接成功仍可能读不到反馈；保留具体变量和底层错误，方便直接查问题。
            string? error = LastError;
            if (!IsConnected)
            {
                return string.IsNullOrWhiteSpace(error) ? "ADS 未连接" : "ADS 未连接；" + error;
            }

            // 先显示通信错误，再区分本站身份和 PLC 授权。
            if (!string.IsNullOrWhiteSpace(error))
            {
                return "ADS 已连接；" + error;
            }

            if (ControlStationCode == 0)
            {
                return "ADS 已连接，未配置本站身份";
            }

            return HasControlAuthority ? "ADS 已连接，本站已授权" : "ADS 已连接，本站未授权";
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
                    log($"手动 ADS 连接失败，{STARTUP_RETRY_SECONDS} 秒后重试：" + error);
                    AdsDiagnostics.RecordException("手动 ADS 连接失败", ex);
                }
            }
            await Task.Delay(TimeSpan.FromSeconds(STARTUP_RETRY_SECONDS), cancellationToken).ConfigureAwait(false);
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

            // 失联客户端仍持有本机 ADS 端口和符号句柄，替换前必须释放。
            AdsClient? previous_client = DetachClient();
            _authorityStatus = ControlAuthorityStatus.Unavailable("ADS 正在连接");
            UpdateAxisSnapshots(CreateUnavailableSnapshots("ADS 正在连接"));
            previous_client?.Dispose();

            var client = new AdsClient(CreateClientOptions());
            try
            {
                await client.ConnectAsync(cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                // 连接期间可能已关闭窗口，取消检查通过后才能共享客户端并启动心跳。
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
        finally
        {
            _operationGate.Release();
        }
    }

    private AdsClientOptions CreateClientOptions()
    {
        return new AdsClientOptions
        {
            DeviceId = "beckhoff-plc",
            AmsNetId = _options.AmsNetId,
            Port = _options.AdsPort,
            ConnectTimeoutMilliseconds = _options.ConnectTimeoutMilliseconds,
            OperationTimeoutMilliseconds = _options.OperationTimeoutMilliseconds,
            ValidateTargetStateOnConnect = true,
            EnableSumCommands = true
        };
    }

    // 锁内只摘下共享引用。调用方在锁外断开和释放，避免状态查询等待网络操作。
    private AdsClient? DetachClient()
    {
        lock (_stateSync)
        {
            AdsClient? client = _adsClient;
            _adsClient = null;
            return client;
        }
    }

    // 先等造波和控制权任务退出，再取得串行锁，避免后台任务也在等待同一把锁。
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
            AdsClient? client = DetachClient();
            UpdateAxisSnapshots(CreateUnavailableSnapshots("ADS 未连接"));
            if (client is null)
            {
                return;
            }

            try
            {
                if (client.IsConnected)
                {
                    await client.DisconnectAsync(cancellationToken).ConfigureAwait(false);
                }
            }
            finally
            {
                // 即使 PLC 已掉线或断开操作被取消，也要释放本机资源。
                client.Dispose();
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
        if (axisNumber is < 1 or > AXIS_COUNT)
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
        catch (Exception ex)
        {
            // 关闭窗口时继续释放其余资源，保留断开失败的堆栈供调试。
            System.Diagnostics.Debug.WriteLine("轴服务断开 ADS 失败：" + ex);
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
                {
                    _heartbeatQueuedAt = null;
                }
            }
        }

        internal void Release()
        {
            lock (_timingSync)
            {
                if (_heartbeatQueuedAt.HasValue)
                {
                    RecordHeartbeatOverlap(_heartbeatQueuedAt.Value);
                }
                _operation = null;
            }
            _gate.Release();
        }

        // 在 _timingSync 锁内调用。心跳开始排队之前占用的时间不计入阻塞时间。
        private void RecordHeartbeatOverlap(long heartbeat_queued_at)
        {
            long now = Environment.TickCount64;
            long overlap_start = Math.Max(heartbeat_queued_at, _acquiredAt);
            long overlap_ms = now - overlap_start;
            if (overlap_ms <= _longestOverlapMilliseconds)
            {
                return;
            }

            _longestOperation = _operation;
            _longestWaitMilliseconds = _operationWaitMilliseconds;
            _longestOverlapMilliseconds = overlap_ms;
            _longestHeldMilliseconds = now - _acquiredAt;
        }

        public void Dispose() => _gate.Dispose();
    }
}
