using InduLink.Abstractions;
using InduLink.Protocols.Ads;

namespace Page_switching;

internal sealed record AxisMonitoringReading(PlcMachineMonitor Frame, bool FeedbackInvalid);

internal interface IAxisMonitoringSource : IDisposable
{
    Task<AxisMonitoringReading> ReadAsync(CancellationToken token);
}

// 单调时钟安排采样节拍，UTC 时间用于报告和 CSV。
internal interface IAxisMonitoringClock
{
    long Milliseconds { get; }
    DateTimeOffset UtcNow { get; }
    Task DelayAsync(int milliseconds, CancellationToken token);
}

internal sealed class AxisMonitoringClock : IAxisMonitoringClock
{
    public long Milliseconds => Environment.TickCount64;
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
    public Task DelayAsync(int milliseconds, CancellationToken token) => Task.Delay(milliseconds, token);
}

// 只有读取接口；独立客户端不持有运动命令锁，也不申请控制权或写心跳。
internal sealed class AdsAxisMonitoringSource(AxisServiceOptions options) : IAxisMonitoringSource
{
    private const int CONNECT_TIMEOUT_MS = 1000;
    private const int READ_TIMEOUT_MS = 500;
    private const string FEEDBACK_INVALID_SYMBOL = "GVL_control.xFeedbackInvalid";

    private AdsClient? _client;

    public async Task<AxisMonitoringReading> ReadAsync(CancellationToken token)
    {
        try
        {
            _client ??= new AdsClient(new AdsClientOptions
            {
                DeviceId = "axis-runtime-monitor",
                AmsNetId = options.AmsNetId,
                Port = options.AdsPort,
                ConnectTimeoutMilliseconds = CONNECT_TIMEOUT_MS,
                OperationTimeoutMilliseconds = READ_TIMEOUT_MS,
                ValidateTargetStateOnConnect = true
            });

            if (!_client.IsConnected)
            {
                using var connect = CancellationTokenSource.CreateLinkedTokenSource(token);
                connect.CancelAfter(CONNECT_TIMEOUT_MS);
                await _client.ConnectAsync(connect.Token).ConfigureAwait(false);
            }

            // 基础帧和 NC 反馈标志分两次读取，共用一次读取超时。两次读取可能跨 PLC 扫描周期。
            using var read = CancellationTokenSource.CreateLinkedTokenSource(token);
            read.CancelAfter(READ_TIMEOUT_MS);
            var frame = await _client.ReadAnyAsync<PlcMachineMonitor>(
                options.SnapshotSymbol, cancellationToken: read.Token).ConfigureAwait(false);
            frame.ValidateLayout();

            var request = new ReadRequest(_client.DeviceId, FEEDBACK_INVALID_SYMBOL, DataType.Bool);
            var result = await _client.ReadManyAsync(new[] { request }, read.Token).ConfigureAwait(false);
            read.Token.ThrowIfCancellationRequested();

            // 读取失败与 PLC 明确返回 TRUE 要分别统计，不能把缺失的标志当作 FALSE。
            if (result.Values.Count != 1)
            {
                throw new InvalidDataException($"{FEEDBACK_INVALID_SYMBOL} 反馈无效。");
            }

            var feedback = result.Values[0];
            if (feedback.Quality != QualityStatus.Good || feedback.Value is not bool is_feedback_invalid)
            {
                throw new InvalidDataException($"{FEEDBACK_INVALID_SYMBOL} 反馈无效。");
            }

            return new AxisMonitoringReading(frame, is_feedback_invalid);
        }
        catch
        {
            // 本次失败后丢弃旧连接，下一次尝试的时间由采样循环控制。
            Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        _client?.Dispose();
        _client = null;
    }
}
