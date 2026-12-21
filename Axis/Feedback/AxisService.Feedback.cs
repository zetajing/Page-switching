using InduLink.Protocols.Ads;

namespace Page_switching;

// 手动页反馈读取：读取并校验整帧，更新四轴快照；不申请控制权，不写操作命令。
public sealed partial class AxisService
{
    private const int MANUAL_DIAGNOSTICS_TIMEOUT_MS = 250;
    private const int MANUAL_DIAGNOSTICS_RETRY_MS = 5000;

    // 与手动反馈读取共用 ADS 门锁，基线只确认当前连接的 PLC 心跳。
    private AdsClient? _manualFeedbackClient;
    private uint? _lastManualHeartbeat;
    private bool _manualHeartbeatConfirmed;
    private long _manualHeartbeatChangedTick;
    private long _nextManualDiagnosticsRead;
    private string? _manualDiagnosticsError;

    /// <summary>一次读取四轴基础反馈，确认心跳后补充可用的手动诊断，并更新各轴缓存。</summary>
    public async Task<IReadOnlyList<AxisSnapshot>> ReadSnapshotAsync(CancellationToken cancellationToken)
    {
        ThrowIfDisposed();

        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            AdsClient? client = GetConnectedClient();
            if (client is null)
            {
                ResetManualHeartbeat();
                return PublishUnavailableFeedback("ADS 未连接");
            }

            // 四轴共用一次基础读取，先核对整帧布局，再判断是否收到当前连接的新心跳。
            PlcMachineMonitor frame = await client.ReadAnyAsync<PlcMachineMonitor>(
                _options.SnapshotSymbol, cancellationToken: cancellationToken).ConfigureAwait(false);
            AxisSnapshot[] snapshots = frame.ToAxisSnapshots();
            string? feedback_error = CheckManualHeartbeat(client, frame.Heartbeat);
            if (feedback_error is not null)
            {
                SetFeedbackError(feedback_error);
                return PublishUnavailableFeedback(feedback_error);
            }

            await ReadManualDiagnosticsAsync(client, frame.Heartbeat, snapshots, cancellationToken)
                .ConfigureAwait(false);

            // 重复读到同一帧不能延长有效期，四根轴都从最近一次心跳变化开始计时。
            long valid_until = _manualHeartbeatChangedTick + PlcMachineMonitor.FeedbackStaleMilliseconds;
            foreach (var axis in snapshots)
            {
                axis.FeedbackValidUntilTick = valid_until;
            }

            SetFeedbackError(null);
            UpdateAxisSnapshots(snapshots);
            return snapshots;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ResetManualHeartbeat();
            SetFeedbackError($"读取 {_options.SnapshotSymbol} 失败：{AdsDiagnostics.DescribeException(ex)}", ex);

            return PublishUnavailableFeedback("读取失败");
        }
        finally
        {
            _operationGate.Release();
        }
    }

    private async Task ReadManualDiagnosticsAsync(AdsClient client, uint heartbeat, AxisSnapshot[] axes,
        CancellationToken cancellationToken)
    {
        if (Environment.TickCount64 < _nextManualDiagnosticsRead)
            return;

        // 扩展诊断只读一小帧，独立限制读取时间，避免拖慢控制站心跳和停止请求。
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(MANUAL_DIAGNOSTICS_TIMEOUT_MS);
        try
        {
            PlcManualDiagnostics frame = await client.ReadAnyAsync<PlcManualDiagnostics>(PlcManualDiagnostics.Symbol,
                cancellationToken: timeout.Token).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            bool is_expected_version = frame.Version == PlcManualDiagnostics.LayoutVersion;
            bool is_expected_size = frame.Size == PlcManualDiagnostics.ByteSize;
            if (!is_expected_version || !is_expected_size)
            {
                throw new InvalidDataException($"手动诊断布局不匹配：{frame.Version}/{frame.Size}。");
            }

            // 两次读取跨越 PLC 心跳更新时，本轮只显示基础反馈。
            if (frame.Heartbeat == heartbeat)
            {
                frame.Apply(axes);
            }
            _manualDiagnosticsError = null;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            // 旧 PLC 可能没有该符号，隔一段时间重试，基础状态照常更新。
            _nextManualDiagnosticsRead = Environment.TickCount64 + MANUAL_DIAGNOSTICS_RETRY_MS;
            string error = timeout.IsCancellationRequested ? "读取超时" : AdsDiagnostics.DescribeException(ex);
            if (_manualDiagnosticsError != error)
            {
                _manualDiagnosticsError = error;
                OperationJournal.Record("手动反馈", $"读取 {PlcManualDiagnostics.Symbol} 失败：{error}");
            }
        }
    }

    private string? CheckManualHeartbeat(AdsClient client, uint heartbeat)
    {
        if (!ReferenceEquals(_manualFeedbackClient, client))
        {
            ResetManualHeartbeat();
            _manualFeedbackClient = client;
        }

        long now = Environment.TickCount64;
        if (!_lastManualHeartbeat.HasValue)
        {
            // 第一帧只建立基准。即使 ADS 读取成功，也要等待心跳发生变化。
            _manualHeartbeatChangedTick = now;
        }
        else if (_lastManualHeartbeat.Value != heartbeat)
        {
            // 计数回绕或 PLC 重启后，变化仍能证明收到新一帧。
            _manualHeartbeatChangedTick = now;
            _manualHeartbeatConfirmed = true;
        }
        _lastManualHeartbeat = heartbeat;

        long unchanged_ms = now - _manualHeartbeatChangedTick;
        if (unchanged_ms >= PlcMachineMonitor.FeedbackStaleMilliseconds)
        {
            return AxisSnapshot.FeedbackExpiredText;
        }

        return _manualHeartbeatConfirmed ? null : "等待 PLC 心跳";
    }

    private void ResetManualHeartbeat()
    {
        _manualFeedbackClient = null;
        _lastManualHeartbeat = null;
        _manualHeartbeatConfirmed = false;
        _nextManualDiagnosticsRead = 0;
        _manualDiagnosticsError = null;
    }

    // 只在失败原因变化或恢复时记录一次；轮询同一故障不刷屏，原始异常和调用位置仍保留。
    private void SetFeedbackError(string? error, Exception? exception = null)
    {
        lock (_stateSync)
        {
            if (_lastError == error) return;
            _lastError = error;
        }
        if (exception is not null) AdsDiagnostics.RecordException(error!, exception);
        else if (error is not null) OperationJournal.Record("手动反馈", error);
        else OperationJournal.Record("手动反馈", "四轴反馈读取已恢复。");
    }

    // 同时更新轴对象和本次返回值，避免界面沿用上次成功读取的位置。
    private IReadOnlyList<AxisSnapshot> PublishUnavailableFeedback(string reason)
    {
        var snapshots = CreateUnavailableSnapshots(reason);
        UpdateAxisSnapshots(snapshots);
        return snapshots;
    }

    private IReadOnlyList<AxisSnapshot> CreateUnavailableSnapshots(string status)
    {
        AxisSnapshot[] snapshots = new AxisSnapshot[Axes.Count];
        for (int axis_index = 0; axis_index < snapshots.Length; axis_index++)
        {
            int axis_number = axis_index + 1;
            snapshots[axis_index] = new AxisSnapshot(axis_number) { StatusText = status };
        }
        return snapshots;
    }

    // 仍然整帧读取四轴，再把各轴结果交给固定对象，避免逐轴增加 ADS 请求。
    private void UpdateAxisSnapshots(IReadOnlyList<AxisSnapshot> snapshots)
    {
        for (int index = 0; index < Axes.Count; index++)
        {
            Axes[index].UpdateSnapshot(snapshots[index]);
        }
    }
}
