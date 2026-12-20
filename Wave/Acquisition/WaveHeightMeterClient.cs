using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Page_switching;

public sealed class WaveHeightSampleEventArgs(DateTimeOffset timestamp, int channel, int rawCount) : EventArgs
{
    public DateTimeOffset Timestamp { get; } = timestamp;
    public int Channel { get; } = channel;
    public int RawCount { get; } = rawCount;
}

public sealed class WaveHeightConnectionLostEventArgs(Exception? error) : EventArgs
{
    public Exception? Error { get; } = error;
}

/// <summary>接收浪高仪 TCP 字节流，按协议拆帧后发布原始采样点。</summary>
public sealed class WaveHeightMeterClient : IDisposable
{
    private const int CONNECT_AND_START_TIMEOUT_SECONDS = 5;
    private const int STOP_TIMEOUT_MS = 500;
    private const int DISPOSE_SEND_TIMEOUT_MS = 250;
    private const int RECEIVE_BUFFER_BYTES = 4096;
    private const int MAX_PROTOCOL_DIAGNOSTICS = 20;
    private const string STOP_COMMAND = "{\"cmd\":\"stop\"}";

    private readonly IWaveHeightProtocol _protocol;
    private readonly object _sync = new();
    // 连接和主动断开串行执行，_sync 只保护当前连接及接收任务的交接。
    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);
    private Socket? _socket;
    private Task? _receiveTask;
    private int _connected;
    private int _disposed;
    private int _diagnosticCount;

    public bool IsConnected => Volatile.Read(ref _connected) != 0;

    public event EventHandler<WaveHeightSampleEventArgs>? SampleReceived;
    public event EventHandler<WaveHeightConnectionLostEventArgs>? ConnectionLost;
    public event EventHandler<string>? ProtocolDiagnostic;

    public WaveHeightMeterClient(IWaveHeightProtocol? protocol = null)
    {
        _protocol = protocol ?? new LegacyChannelOneProtocol();
    }

    /// <summary>校验采集参数，关闭旧连接，依次发送启动命令后开始接收。</summary>
    public async Task ConnectAsync(
        string ipAddress,
        int port,
        int sampleRateHz,
        IReadOnlyCollection<int> channels,
        CancellationToken cancellationToken)
    {
        ThrowIfDisposed();
        IPAddress address = ValidateConnectionParameters(
            ipAddress, port, sampleRateHz, channels);
        IReadOnlyList<byte[]> start_commands =
            _protocol.StartCommands(channels, sampleRateHz);

        await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ThrowIfDisposed();
            await DisconnectCoreAsync(cancellationToken).ConfigureAwait(false);

            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp)
            {
                NoDelay = true
            };

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(CONNECT_AND_START_TIMEOUT_SECONDS));

            try
            {
                await socket.ConnectAsync(new IPEndPoint(address, port), timeout.Token).ConfigureAwait(false);
                foreach (byte[] command in start_commands)
                {
                    await SendAllAsync(socket, command, timeout.Token).ConfigureAwait(false);
                }

                ThrowIfDisposed();
                lock (_sync)
                {
                    ThrowIfDisposed();
                    _socket = socket;
                    Volatile.Write(ref _connected, 1);
                    _receiveTask = Task.Run(() => ReceiveLoopAsync(socket));
                }
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    private static IPAddress ValidateConnectionParameters(
        string ip_address, int port, int sample_rate_hz,
        IReadOnlyCollection<int> channels)
    {
        if (!IPAddress.TryParse(ip_address, out IPAddress? address))
        {
            throw new InvalidOperationException(
                "请输入有效的 IPv4 或 IPv6 地址。");
        }

        if (port is < 1 or > 65535)
        {
            throw new InvalidOperationException(
                "设备端口必须在 1 到 65535 之间。");
        }

        return address;
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(
            Volatile.Read(ref _disposed) != 0, this);
    }

    /// <summary>尝试发送停止命令，关闭连接并等待接收任务退出。</summary>
    public async Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        await _lifecycleGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await DisconnectCoreAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    private async Task DisconnectCoreAsync(CancellationToken cancellationToken)
    {
        Socket? socket;
        Task? receiveTask;
        lock (_sync)
        {
            socket = _socket;
            _socket = null;
            receiveTask = _receiveTask;
            _receiveTask = null;
            Volatile.Write(ref _connected, 0);
        }

        if (socket is null)
        {
            return;
        }

        try
        {
            using var stopTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            stopTimeout.CancelAfter(TimeSpan.FromMilliseconds(STOP_TIMEOUT_MS));
            await SendAllAsync(socket, Encoding.ASCII.GetBytes(STOP_COMMAND), stopTimeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Debug.WriteLine("浪高仪停止发送已取消，继续关闭本地连接。");
        }
        catch (Exception ex)
        {
            // 停止命令可能已经送达，保留错误信息，不重复发送。
            Debug.WriteLine("浪高仪停止命令发送未确认：" + ex);
        }

        CloseSocket(socket);
        if (receiveTask is not null)
        {
            try
            {
                await receiveTask.ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("等待浪高仪接收任务退出失败：" + ex);
            }
        }
    }

    private async Task ReceiveLoopAsync(Socket socket)
    {
        Exception? failure = null;
        // receiveBuffer 只存本次收到的字节。pending 跨多次接收保留尚未拼完整的帧。
        var receiveBuffer = new byte[RECEIVE_BUFFER_BYTES];
        var pending = new List<byte>(RECEIVE_BUFFER_BYTES);

        try
        {
            while (true)
            {
                var bytesRead = await socket.ReceiveAsync(
                    receiveBuffer.AsMemory(),
                    SocketFlags.None,
                    CancellationToken.None).ConfigureAwait(false);

                if (bytesRead == 0)
                {
                    throw new IOException("浪高仪已关闭 TCP 连接。");
                }

                AppendReceivedBytes(
                    pending, receiveBuffer, bytesRead);
                ExtractFrames(pending);
            }
        }
        catch (Exception ex)
        {
            failure = ex;
        }
        finally
        {
            var notify = false;
            lock (_sync)
            {
                // 主动断开已清空 _socket，旧任务退出也不能把新连接标为断线。
                if (ReferenceEquals(_socket, socket))
                {
                    _socket = null;
                    _receiveTask = null;
                    Volatile.Write(ref _connected, 0);
                    notify = true;
                }
            }

            CloseSocket(socket);
            if (notify)
            {
                RaiseConnectionLost(failure);
            }
        }
    }

    private static void AppendReceivedBytes(
        List<byte> pending, byte[] receive_buffer, int bytes_read)
    {
        for (int index = 0; index < bytes_read; index++)
        {
            pending.Add(receive_buffer[index]);
        }
    }

    private void ExtractFrames(List<byte> pending)
    {
        var frameHeader = _protocol.FrameHeader.Span;
        while (true)
        {
            var headerIndex = FindHeader(pending, frameHeader);
            if (headerIndex < 0)
            {
                // 帧头可能横跨两次接收。例如 4 字节帧头最多需要保留末尾 3 字节。
                int bytes_to_keep = frameHeader.Length - 1;
                int discarded = pending.Count - bytes_to_keep;
                if (discarded > 0)
                {
                    pending.RemoveRange(0, discarded);
                    RaiseDiagnostic($"忽略 {discarded} 个未识别字节。");
                }

                return;
            }

            if (headerIndex > 0)
            {
                pending.RemoveRange(0, headerIndex);
                RaiseDiagnostic($"跳过 {headerIndex} 个帧前字节。");
            }

            // 已找到帧头但数据不足时整段保留，等下一次接收补齐。
            if (pending.Count < _protocol.FrameLength)
            {
                return;
            }

            var frame = pending.GetRange(0, _protocol.FrameLength).ToArray();
            pending.RemoveRange(0, _protocol.FrameLength);
            bool is_decoded = _protocol.TryDecodeFrame(frame, out int channel, out int raw_count);
            if (!is_decoded || !_protocol.SupportedChannels.Contains(channel))
            {
                RaiseDiagnostic("忽略通道未知或格式错误的设备帧。");
                continue;
            }

            // 一次接收可能包含多帧，发布当前采样点后继续检查剩余字节。
            var sample = new WaveHeightSampleEventArgs(DateTimeOffset.Now, channel, raw_count);
            RaiseSampleReceived(sample);
        }
    }

    private static int FindHeader(IReadOnlyList<byte> bytes, ReadOnlySpan<byte> header)
    {
        for (int index = 0;
             index <= bytes.Count - header.Length;
             index++)
        {
            bool matches = true;
            for (var headerIndex = 0; headerIndex < header.Length; headerIndex++)
            {
                if (bytes[index + headerIndex] != header[headerIndex])
                {
                    matches = false;
                    break;
                }
            }

            if (matches)
            {
                return index;
            }
        }

        return -1;
    }

    private static async Task SendAllAsync(Socket socket, byte[] payload, CancellationToken cancellationToken)
    {
        // SendAsync 可能只发送部分字节，下一次只发送剩余部分。
        int offset = 0;
        while (offset < payload.Length)
        {
            int sent = await socket.SendAsync(
                payload.AsMemory(offset),
                SocketFlags.None,
                cancellationToken).ConfigureAwait(false);

            if (sent <= 0)
            {
                throw new IOException("无法向浪高仪发送命令。");
            }

            offset += sent;
        }
    }

    private void RaiseDiagnostic(string message)
    {
        // 沿用每个客户端最多报告 20 次协议异常的限制。
        if (Interlocked.Increment(ref _diagnosticCount) > MAX_PROTOCOL_DIAGNOSTICS)
        {
            return;
        }

        try
        {
            ProtocolDiagnostic?.Invoke(this, message);
        }
        catch (Exception ex)
        {
            Debug.WriteLine("浪高仪协议诊断回调失败：" + ex);
        }
    }

    private static void CloseSocket(Socket socket)
    {
        try
        {
            socket.Shutdown(SocketShutdown.Both);
        }
        catch (Exception ex)
        {
            Debug.WriteLine("浪高仪连接已关闭或无法关闭收发：" + ex);
        }

        socket.Dispose();
    }

    private void RaiseSampleReceived(WaveHeightSampleEventArgs args) =>
        NotifySubscribers(SampleReceived, args);

    private void RaiseConnectionLost(Exception? error) =>
        NotifySubscribers(ConnectionLost, new WaveHeightConnectionLostEventArgs(error));

    private void NotifySubscribers<T>(EventHandler<T>? handlers, T args)
    {
        if (handlers is null)
        {
            return;
        }

        foreach (EventHandler<T> handler in handlers.GetInvocationList())
        {
            try
            {
                handler(this, args);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("浪高仪事件处理失败，继续通知其他订阅者：" + ex);
            }
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        Socket? socket;
        lock (_sync)
        {
            socket = _socket;
            _socket = null;
            _receiveTask = null;
            Volatile.Write(ref _connected, 0);
        }

        if (socket is null)
        {
            return;
        }

        try
        {
            socket.SendTimeout = DISPOSE_SEND_TIMEOUT_MS;
            var stopCommand = Encoding.ASCII.GetBytes(STOP_COMMAND);
            socket.Send(stopCommand, SocketFlags.None);
        }
        catch (Exception ex)
        {
            Debug.WriteLine("释放浪高仪时停止命令发送未确认：" + ex);
        }

        CloseSocket(socket);
    }
}
