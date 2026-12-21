namespace Page_switching;

internal static class LegacyWaveAnalysis
{
    private const int REQUIRED_ELEMENT_LINES = 14;
    private const int ELEMENT_GROUP_COUNT = 6;

    internal static WaveAnalysisResult Read(string spectrumPath, string elementsPath)
    {
        string[][] rows = File.ReadAllLines(spectrumPath)
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .Skip(1)
            .Select(WaveSeriesFile.Fields).ToArray();
        if (rows.Length < 2 || rows.Any(x => x.Length < 3))
            throw new InvalidDataException("旧频谱文件需要表头及频率、理论谱、实测谱三列。");
        double[] frequencies = rows.Select(row => WaveSeriesFile.Number(row[0])).ToArray();
        double[] theoretical = rows.Select(row => WaveSeriesFile.Number(row[1])).ToArray();
        double[] measured = rows.Select(row => WaveSeriesFile.Number(row[2])).ToArray();
        if (frequencies.Any(value => value < 0)
            || measured.Any(value => value < 0)
            || theoretical.Any(value => value < 0)
            || frequencies.Zip(frequencies.Skip(1), (first, next) => next <= first).Any(x => x))
            throw new InvalidDataException("旧分析结果频率或谱密度无效。");
        var stats = new Dictionary<string, double>();
        string[] lines = File.ReadAllLines(elementsPath)
            .Where(line => !string.IsNullOrWhiteSpace(line)).ToArray();
        if (lines.Length < REQUIRED_ELEMENT_LINES)
            throw new InvalidDataException("旧波浪要素文件需要两组标题及12个数值。");
        string[] names = { "max", "1/100", "1/10", "1/3", "_ave", "min" };
        var unit = lines[0].Contains("(m)", StringComparison.OrdinalIgnoreCase) ? "m" : "旧单位";
        for (int index = 0; index < ELEMENT_GROUP_COUNT; index++)
        {
            stats["H" + names[index] + " (" + unit + ")"] = WaveSeriesFile.Number(lines[index + 1]);
            stats["TH" + names[index] + " (s)"] = WaveSeriesFile.Number(lines[index + 8]);
        }
        return new WaveAnalysisResult(frequencies, measured, theoretical, stats, 0, 0);
    }

    internal static async Task<WaveAnalysisResult> AnalyzeAsync(WaveSeries series, double height, double period,
        double depth, double gamma, int spectrum, int passes, int points, CancellationToken token)
    {
        if ((series.Values.Length & (series.Values.Length - 1)) != 0 || series.Values.Length < 64)
            throw new InvalidOperationException("旧分析程序要求至少64点，且样本数为2的幂。");
        WaveAnalysisResult? result = null;
        string? elements = null;
        var destination = Path.Combine(WaveProgramSettings.WorkDirectory, "analysis", Guid.NewGuid().ToString("N"), "Spectra.dat");
        await LegacyProgramRunner.RunAsync("WaveTJU-6m-11.exe", "SpecAnaParamaters.dat", work =>
        {
            var capture = Path.Combine(work, "measured.txt");
            WaveSeriesFile.WriteLegacy(capture, [series with { Channel = 1 }]);
            elements = Path.Combine(work, "WaveParameters.dat");
            if (File.Exists(elements)) File.Delete(elements);
            return [WaveSeriesFile.Format(height), WaveSeriesFile.Format(period), WaveSeriesFile.Format(depth),
                WaveSeriesFile.Format(gamma), spectrum.ToString(), passes.ToString(), points.ToString(), "1", "1",
                capture, Path.Combine(work, "output.csv"), elements];
        }, destination, token, spectrumFile => result = Read(spectrumFile, elements!));
        File.Copy(elements!, Path.Combine(Path.GetDirectoryName(destination)!, "WaveParameters.dat"));
        return result ?? throw new InvalidDataException("旧分析程序没有有效结果。");
    }
}
