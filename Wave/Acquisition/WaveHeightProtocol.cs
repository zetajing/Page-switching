using System.Text;

namespace Page_switching;

/// <summary>定义浪高仪启动命令和完整帧解析规则。TCP 分包和粘包由客户端处理。</summary>
public interface IWaveHeightProtocol
{
    IReadOnlyCollection<int> SupportedChannels { get; }
    int FrameLength { get; }
    ReadOnlyMemory<byte> FrameHeader { get; }
    /// <summary>校验通道和采样率，按发送顺序生成启动命令。</summary>
    IReadOnlyList<byte[]> StartCommands(IReadOnlyCollection<int> channels, int sampleRateHz);
    /// <summary>从一帧数据读取通道和原始计数，失败时不产生采样点。</summary>
    bool TryDecodeFrame(ReadOnlySpan<byte> frame, out int channel, out int rawCount);
}

public sealed class LegacyChannelOneProtocol : IWaveHeightProtocol
{
    // 旧协议只确认了 CH1 的位置，不能据此推断 CH2～6 的数据格式。
    private const int FRAME_LENGTH_BYTES = 15;
    private const int RAW_COUNT_OFFSET = 13;
    private const int MIN_SAMPLE_RATE_HZ = 2;
    private const int MAX_SAMPLE_RATE_HZ = 50;
    private static readonly byte[] Header = [0xAA, 0x55, 0x55, 0xAA];
    public IReadOnlyCollection<int> SupportedChannels => [1];
    public int FrameLength => FRAME_LENGTH_BYTES;
    public ReadOnlyMemory<byte> FrameHeader => Header;

    public IReadOnlyList<byte[]> StartCommands(IReadOnlyCollection<int> channels, int sampleRateHz)
    {
        if (channels.Count != 1 || !channels.Contains(1))
        {
            throw new NotSupportedException("尚无通道 2–6 的设备协议，不能启动真实采集。");
        }

        if (sampleRateHz < MIN_SAMPLE_RATE_HZ || sampleRateHz > MAX_SAMPLE_RATE_HZ)
        {
            throw new ArgumentOutOfRangeException(nameof(sampleRateHz));
        }

        // 先设置 CH1 类型，再按设定频率开始采集。保留设备要求的 ASCII 命令顺序。
        return
        [
            Encoding.ASCII.GetBytes("{\"ch\":1,\"type\":2}"),
            Encoding.ASCII.GetBytes($"{{\"cmd\":\"start\",\"Hz\":{sampleRateHz},\"enable\":\"00000001\"}}")
        ];
    }

    public bool TryDecodeFrame(ReadOnlySpan<byte> frame, out int channel, out int rawCount)
    {
        channel = 0;
        rawCount = 0;
        if (frame.Length != FrameLength)
        {
            return false;
        }

        if (!frame.StartsWith(Header))
        {
            return false;
        }

        // 数组从 0 开始。第 14 字节为高位，第 15 字节为低位，合并为 0～65535 的原始计数。
        int high_byte = frame[RAW_COUNT_OFFSET];
        int low_byte = frame[RAW_COUNT_OFFSET + 1];
        channel = 1;
        rawCount = (high_byte << 8) | low_byte;
        return true;
    }
}
