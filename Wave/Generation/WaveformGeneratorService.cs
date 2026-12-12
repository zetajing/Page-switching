using System.Globalization;

namespace Page_switching;

// 保存一次规则波生成所需的全部参数。
public sealed record RegularWaveParameters(
    double WaterDepth,
    double Period,
    double WaveHeight,
    double TimeStep,
    int SampleCount,
    double CharacteristicFrequency,
    double CharacteristicPeriod,
    int TheoryCode,
    int SideCode);

// 保存一次不规则波生成所需的全部参数。
public sealed record IrregularWaveParameters(
    double WaterDepth,
    double SignificantPeriod,
    double SignificantHeight,
    double TimeStep,
    int SampleCount,
    double CharacteristicFrequency,
    double CharacteristicPeriod,
    double PeakFactor,
    int RandomSeed,
    double MinimumPeriod,
    double MaximumPeriod,
    double NegativeDirection,
    double PositiveDirection,
    int WaveModeCode,
    int SpectrumCode,
    int TheoryCode,
    int SideCode);

// 只使用旧工程的非吸收分支。DAT 按行号读取，固定字段不能省略。
internal static class WaveformGeneratorService
{
    internal const int MAX_POINTS = 131072;

    internal static Task GenerateRegularAsync(RegularWaveParameters wave, string destination,
        CancellationToken token)
    {
        // 第 18 行对应微幅、流函数、椭圆余弦、孤立波的编号 1 至 4。
        string[] parameters =
        {
            Format(wave.WaterDepth), Format(wave.Period), Format(wave.WaveHeight),
            "90", "0.1", "10", "0", "0", "1", "0", "0", "0", "0",
            Format(wave.TimeStep), Format(wave.SampleCount),
            Format(wave.CharacteristicFrequency), Format(wave.CharacteristicPeriod),
            Format(wave.TheoryCode), "1", Format(wave.SideCode), "W3"
        };
        return RunGeneratorAsync(parameters, wave.SampleCount, destination, token);
    }

    internal static Task GenerateIrregularAsync(IrregularWaveParameters wave, string destination,
        CancellationToken token)
    {
        // 第 13 行用 2 标记不规则波，第 18 行不使用规则波理论。
        string[] parameters =
        {
            Format(wave.WaterDepth), Format(wave.SignificantPeriod),
            Format(wave.SignificantHeight), "90",
            Format(wave.MinimumPeriod), Format(wave.MaximumPeriod),
            Format(wave.NegativeDirection), Format(wave.PositiveDirection),
            Format(wave.WaveModeCode), Format(wave.SpectrumCode),
            Format(wave.PeakFactor), Format(wave.RandomSeed), "2",
            Format(wave.TimeStep), Format(wave.SampleCount),
            Format(wave.CharacteristicFrequency), Format(wave.CharacteristicPeriod),
            "0", Format(wave.TheoryCode), Format(wave.SideCode), "W3"
        };
        return RunGeneratorAsync(parameters, wave.SampleCount, destination, token);
    }

    private static Task RunGeneratorAsync(string[] parameters, int count, string destination,
        CancellationToken token)
    {
        CheckPointCount(count);
        return LegacyProgramRunner.RunAsync("WP-5-6.exe", "BasicParameters.dat",
            work => [.. parameters, Path.Combine(work, "output.csv")], destination, token);
    }

    internal static Task GenerateCustomSpectrumAsync(double depth, double step, int count,
        double angle, double frequency, double period, int seed, int side, string source,
        string destination, CancellationToken token)
    {
        CheckPointCount(count);
        // WP-7 依次读取输出路径和输入谱路径。副本隔离不同任务的同名文件。
        string[] PrepareSpectrum(string work)
        {
            string input = Path.Combine(work, "InputSpectra.dat");
            File.Copy(source, input, true);
            return new string[]
            {
                Format(depth), "90", "0", "0", Format(step), Format(count),
                Format(angle), Format(frequency), Format(period), "2", Format(seed),
                "1", Format(side), Path.Combine(work, "output.csv"), input
            };
        }

        return LegacyProgramRunner.RunAsync("WP-7.exe", "BasicParameters_user.dat",
            PrepareSpectrum, destination, token);
    }

    private static void CheckPointCount(int count)
    {
        if (count < 2 || count > MAX_POINTS)
        {
            throw new ArgumentOutOfRangeException(nameof(count), "非吸收模式支持 2 至 131072 点。");
        }
    }

    // 外部程序使用小数点，不随 Windows 区域设置切换。
    private static string Format(double value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}
