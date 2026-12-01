using InduLink.Protocols.Ads;

namespace Page_switching;

// 手动页反馈读取：读取并校验整帧，更新四轴快照；不申请控制权，不写操作命令。
public sealed partial class AxisService
{
    // 与手动反馈读取共用 ADS 门锁，基线只确认当前连接的 PLC 心跳。
    private AdsClient? _manualFeedbackClient;
    private uint? _lastManualHeartbeat;
    private bool _manualHeartbeatConfirmed;
    private long _manualHeartbeatChangedTick;
    private long _nextManualDiagnosticsRead;
    private string? _manualDiagnosticsError;

    // 读取四根轴的当前位置、速度和状态，供手动页面刷新显示。
    public async Task<IReadOnlyList<AxisSnapshot>> ReadSnapshotAsync(CancellationToken cancellationToken)
    {
        ThrowIfDisposed();

        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var client = GetConnectedClient();
            IReadOnlyList<AxisSnapshot> snapshots;
            if (client is null)
            {
                ResetManualHeartbeat();
                snapshots = CreateUnavailableSnapshots("ADS 未连接");
            }
            else
            {
                // 四轴一次整帧读取，ToAxisSnapshots 校验布局后再转换实际反馈。
                var frame = await client.ReadAnyAsync<PlcMachineMonitor>(
                    _options.SnapshotSymbol, cancellationToken: cancellationToken).ConfigureAwait(false);
                var axisFeedback = frame.ToAxisSnapshots();
                var feedbackError = CheckManualHeartbeat(client, frame.Heartbeat);
                if (feedbackError is not null)
                {
                    snapshots = CreateUnavailableSnapshots(feedbackError);
                    SetFeedbackError(feedbackError);
                }
                else
                {
                    await ReadManualDiagnosticsAsync(client, frame.Heartbeat, axisFeedback, cancellationToken)
                        .ConfigureAwait(false);
                    foreach (var axis in axisFeedback)
                        axis.FeedbackValidUntilTick = _manualHeartbeatChangedTick + PlcMachineMonitor.FeedbackStaleMilliseconds;
                    snapshots = axisFeedback;
                    SetFeedbackError(null);
                }
            }
            UpdateAxisSnapshots(snapshots);
            return snapshots;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            ResetManualHeartbeat();
            SetFeedbackError($"读取 {_options.SnapshotSymbol} 失败：{AdsDiagnostics.DescribeException(ex)}", ex);

            var snapshots = CreateUnavailableSnapshots("读取失败");
            UpdateAxisSnapshots(snapshots);
            return snapshots;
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
        timeout.CancelAfter(250);
        try
        {
            var frame = await client.ReadAnyAsync<PlcManualDiagnostics>(PlcManualDiagnostics.Symbol,
                cancellationToken: timeout.Token).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (frame.Version != PlcManualDiagnostics.LayoutVersion || frame.Size != PlcManualDiagnostics.ByteSize)
                throw new InvalidDataException($"手动诊断布局不匹配：{frame.Version}/{frame.Size}。");
            // 两次读取跨越 PLC 心跳更新时，本轮只显示基础反馈。
            if (frame.Heartbeat == heartbeat)
                frame.Apply(axes);
            _manualDiagnosticsError = null;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            // 旧 PLC 可能没有该符号，隔一段时间重试，基础状态照常更新。
            _nextManualDiagnosticsRead = Environment.TickCount64 + 5000;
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
            _manualHeartbeatChangedTick = now;
        }
        else if (_lastManualHeartbeat.Value != heartbeat)
        {
            // 计数回绕或 PLC 重启后，变化仍能证明收到新一帧。
            _manualHeartbeatChangedTick = now;
            _manualHeartbeatConfirmed = true;
        }
        _lastManualHeartbeat = heartbeat;

        if (now - _manualHeartbeatChangedTick >= PlcMachineMonitor.FeedbackStaleMilliseconds)
            return AxisSnapshot.FeedbackExpiredText;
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

    // 在未连接或读取失败时，生成四根轴的占位状态。
    private IReadOnlyList<AxisSnapshot> CreateUnavailableSnapshots(string status)
    {
        return Enumerable.Range(1, 4)
            .Select(index =>
            {
                var snapshot = new AxisSnapshot(index) { StatusText = status };
                return snapshot;
            })
            .ToArray();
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
