namespace Page_switching;

// 标定、采样和会话的持久化数据类型。
// 属性名称对应已有 JSON 和 CSV 字段，修改名称会影响历史文件读取。
public sealed record WaveCalibrationPoint(double RawCount, double WaterLevel);

public sealed class WaveCalibrationProfile
{
    public int Channel { get; set; }
    public double ZeroRawCount { get; set; }
    public double Slope { get; set; } = 1;
    public double Intercept { get; set; }
    public string Version { get; set; } = Guid.NewGuid().ToString("N");
    public List<WaveCalibrationPoint> Points { get; set; } = [];

    // 先扣除零点，再应用已保存的线性系数；保持现有标定单位。
    public double Convert(int rawCount)
    {
        double centered_raw_count = rawCount - ZeroRawCount;
        return centered_raw_count * Slope + Intercept;
    }

    public void Fit()
    {
        // 使用中心化最小二乘拟合，将扣除零点后的原始值换算成标定水位。
        if (Points.Count < 2)
        {
            throw new InvalidOperationException("至少需要两个标定点。");
        }

        double mean_raw_count = Points.Average(
            point => point.RawCount - ZeroRawCount);
        double mean_water_level = Points.Average(
            point => point.WaterLevel);

        double denominator = Points.Sum(point =>
            Math.Pow(
                point.RawCount - ZeroRawCount - mean_raw_count,
                2));

        if (denominator < 1e-12)
        {
            throw new InvalidOperationException(
                "标定点的原始值不能全部相同。");
        }

        double numerator = Points.Sum(point =>
            (point.RawCount - ZeroRawCount - mean_raw_count)
            * (point.WaterLevel - mean_water_level));

        Slope = numerator / denominator;
        Intercept = mean_water_level - Slope * mean_raw_count;
        Version = Guid.NewGuid().ToString("N");
    }
}

public sealed record WaveSample(
    Guid SessionId, int Channel, DateTimeOffset Timestamp, int? RawCount,
    double? CalibratedValue, string CalibrationVersion);

/// <summary>一次采集任务的索引信息，保存于会话目录下的 session.json。</summary>
public sealed class WaveCaptureManifest
{
    // 开始采集时的本机造波任务，独立采集时为空。
    public Guid? RunId { get; set; }
    // 旧版只同步索引为0，本版逐点数据成功后为1。
    public int DatabaseDetailVersion { get; set; }
    public string DatabaseTarget { get; set; } = "";
    public Guid SessionId { get; set; }
    public string DeviceAddress { get; set; } = "";
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
    public int SampleRateHz { get; set; }
    public int[] Channels { get; set; } = [];
    public long SampleCount { get; set; }
    public string CalibrationVersion { get; set; } = "";
    public string CsvPath { get; set; } = "";
    // 数据库同步状态只描述本地归档结果，不表示设备连接状态。
    public string SyncStatus { get; set; } = "待同步";
    public string? SyncError { get; set; }
    public bool IsLegacyImport { get; set; }
}
