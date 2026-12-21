using System.Numerics;

namespace Page_switching;

internal sealed record WaveAnalysisResult(double[] Frequencies, double[] Measured, double[] Theoretical,
    IReadOnlyDictionary<string, double> Statistics, int UsedSamples, int WaveCount);

// 内置频谱分析：去均值、Hann 窗、单边 FFT、谱平滑和上跨零波统计。
internal static class WaveAnalysisService
{
    private const int MIN_ANALYSIS_SAMPLES = 64;
    private const int MAX_ANALYSIS_SAMPLES = 4_194_304;

    internal static WaveAnalysisResult Analyze(WaveSeries series, double height, double period, double gamma,
        int spectrum, int smoothPasses, int smoothPoints)
    {
        ValidateInputs(series, height, period, gamma);
        int sample_count = GetTransformLength(series.Values.Length);
        double[] centered = series.Values.Take(sample_count).ToArray();
        double mean = centered.Average();
        if (!double.IsFinite(mean))
        {
            throw new InvalidDataException("采样幅值过大，均值计算溢出。");
        }
        for (int index = 0; index < sample_count; index++)
        {
            centered[index] -= mean;
        }

        Complex[] input = ApplyHannWindow(centered, out double window_energy);
        Transform(input);

        double frequency_step = 1.0 / (sample_count * series.Interval);
        double[] frequencies = CreateFrequencyAxis(input.Length, frequency_step);
        double[] measured = CreateMeasuredSpectrum(
            input, series.Interval, window_energy);

        measured = Smooth(
            measured, smoothPasses, smoothPoints);
        var parameters = new IrregularWaveParameters(
            1, period, height, 0, series.Interval, sample_count,
            0, 0, gamma, 0, 0.1, 10, 0, 0, 0, 0, 2, spectrum, 1, 1);
        var density = WaveMakerWaveGenerator.CreateSpectrum(parameters);
        double[] theoretical = frequencies.Select(density).ToArray();

        List<(double Height, double Period)> waves =
            GetWaves(centered, series.Interval);
        Dictionary<string, double> statistics = GetStatistics(waves);
        AddSpectrumStatistics(
            statistics, measured, frequencies, frequency_step);

        return new WaveAnalysisResult(
            frequencies, measured, theoretical, statistics,
            sample_count, waves.Count);
    }

    private static void ValidateInputs(WaveSeries series, double height, double period, double gamma)
    {
        if (series.Values.Length < MIN_ANALYSIS_SAMPLES)
        {
            throw new InvalidOperationException("频谱分析至少需要64个样本。");
        }

        if (series.Values.Length > MAX_ANALYSIS_SAMPLES)
        {
            throw new InvalidOperationException("单次分析最多支持4194304个样本。");
        }

        if (height <= 0 || period <= 0 || gamma <= 0)
        {
            throw new InvalidOperationException("理论波高、周期和谱峰因子必须大于0。");
        }

    }

    private static int GetTransformLength(int sample_count)
    {
        int transform_length = 1;
        while (transform_length * 2 <= sample_count)
        {
            transform_length *= 2;
        }

        return transform_length;
    }

    private static Complex[] ApplyHannWindow(double[] values, out double window_energy)
    {
        Complex[] input = new Complex[values.Length];
        window_energy = 0;

        for (int index = 0; index < values.Length; index++)
        {
            double window = 0.5 - 0.5
                * Math.Cos(2 * Math.PI * index / (values.Length - 1));

            input[index] = values[index] * window;
            window_energy += window * window;
        }

        return input;
    }

    private static double[] CreateFrequencyAxis(int sample_count, double frequency_step)
    {
        int half_length = sample_count / 2 + 1;
        double[] frequencies = new double[half_length];

        for (int index = 0; index < frequencies.Length; index++)
        {
            frequencies[index] = index * frequency_step;
        }

        return frequencies;
    }

    private static double[] CreateMeasuredSpectrum(
        Complex[] input, double interval, double window_energy)
    {
        int half_length = input.Length / 2 + 1;
        double[] measured = new double[half_length];

        for (int index = 0; index < measured.Length; index++)
        {
            double density = input[index].Magnitude
                * input[index].Magnitude
                * interval / window_energy;

            // 单边谱除直流和 Nyquist 点外，正频率能量乘 2。
            if (index > 0 && index < input.Length / 2)
            {
                density *= 2;
            }

            measured[index] = density;
        }

        measured[0] = 0;
        if (measured.Any(value => !double.IsFinite(value)))
        {
            throw new InvalidDataException("采样幅值过大，谱密度计算溢出。");
        }

        return measured;
    }

    private static void AddSpectrumStatistics(
        Dictionary<string, double> statistics,
        double[] measured, double[] frequencies, double frequency_step)
    {
        double Moment(int order)
        {
            double sum = 0;
            for (int index = 0; index < measured.Length; index++)
            {
                sum += measured[index]
                    * Math.Pow(frequencies[index], order)
                    * frequency_step;
            }

            return sum;
        }

        double moment_zero = Moment(0);
        double moment_one = Moment(1);
        double moment_two = Moment(2);
        int peak_index = Array.IndexOf(measured, measured.Max());

        statistics["Hm0 (m)"] = 4 * Math.Sqrt(moment_zero);
        statistics["Tp (s)"] = peak_index > 0
            ? 1 / frequencies[peak_index] : 0;
        statistics["Tm01 (s)"] = moment_one > 0
            ? moment_zero / moment_one : 0;
        statistics["Tm02 (s)"] = moment_two > 0
            ? Math.Sqrt(moment_zero / moment_two) : 0;
    }

    // 基2 FFT，输入长度必须为2的幂。
    internal static void Transform(Complex[] values)
    {
        int length = values.Length;
        for (int index = 1, bit_reversed_index = 0; index < length; index++)
        {
            int bit = length >> 1;
            for (; (bit_reversed_index & bit) != 0; bit >>= 1)
            {
                bit_reversed_index ^= bit;
            }
            bit_reversed_index ^= bit;
            if (index < bit_reversed_index)
            {
                (values[index], values[bit_reversed_index]) =
                    (values[bit_reversed_index], values[index]);
            }
        }
        for (int transform_length = 2; transform_length <= length; transform_length <<= 1)
        {
            Complex step = Complex.FromPolarCoordinates(
                1,
                -2 * Math.PI / transform_length);
            for (int start = 0; start < length; start += transform_length)
            {
                Complex factor = Complex.One;
                for (int offset = 0; offset < transform_length / 2; offset++)
                {
                    Complex even = values[start + offset];
                    Complex odd = values[start + offset + transform_length / 2] * factor;
                    values[start + offset] = even + odd;
                    values[start + offset + transform_length / 2] = even - odd;
                    factor *= step;
                }
            }
        }
    }

    private static double[] Smooth(double[] values, int passes, int points)
    {
        if (passes is < 0 or > 20 || points is < 1 or > 101 || points % 2 == 0)
            throw new InvalidOperationException("光滑次数为0–20，点数为1–101的奇数。");
        for (int pass = 0; pass < passes; pass++)
        {
            double[] prefix = new double[values.Length + 1];
            for (int index = 0; index < values.Length; index++)
            {
                prefix[index + 1] = prefix[index] + values[index];
            }
            var next = new double[values.Length];
            for (int index = 1; index < values.Length; index++)
            {
                int left = Math.Max(1, index - points / 2);
                int right = Math.Min(values.Length, index + points / 2 + 1);
                next[index] = (prefix[right] - prefix[left]) / (right - left);
            }
            // 光滑前后保持离散谱的总能量。
            var sum = next.Sum();
            var scale = sum > 0 ? values.Sum() / sum : 1;
            values = next.Select(x => x * scale).ToArray();
        }
        return values;
    }

    private static List<(double Height, double Period)> GetWaves(double[] values, double dt)
    {
        var crossings = new List<(int Index, double Time)>();
        for (var i = 1; i < values.Length; i++)
            if (values[i - 1] <= 0 && values[i] > 0)
                crossings.Add((i, (i - 1 - values[i - 1] / (values[i] - values[i - 1])) * dt));
        var waves = new List<(double, double)>();
        for (var i = 1; i < crossings.Count; i++)
        {
            var segment = values.AsSpan(crossings[i - 1].Index, crossings[i].Index - crossings[i - 1].Index);
            double low = 0, high = 0;
            foreach (var value in segment) { low = Math.Min(low, value); high = Math.Max(high, value); }
            waves.Add((high - low, crossings[i].Time - crossings[i - 1].Time));
        }
        return waves.OrderByDescending(x => x.Item1).ToList();
    }

    private static Dictionary<string, double> GetStatistics(List<(double Height, double Period)> waves)
    {
        var stats = new Dictionary<string, double>();
        foreach (var (name, divisor) in new[] { ("max", 0), ("1/100", 100), ("1/10", 10), ("1/3", 3), ("_ave", 1), ("min", -1) })
        {
            var selected = divisor == -1 ? waves.TakeLast(1).ToArray()
                : waves.Take(divisor == 0 ? 1 : Math.Max(1, (int)Math.Ceiling(waves.Count / (double)divisor))).ToArray();
            stats["H" + name + " (m)"] = selected.Length > 0 ? selected.Average(x => x.Height) : double.NaN;
            stats["TH" + name + " (s)"] = selected.Length > 0 ? selected.Average(x => x.Period) : double.NaN;
        }
        return stats;
    }
}
