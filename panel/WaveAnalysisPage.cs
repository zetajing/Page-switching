using System.Text;

namespace Page_switching.panel
{
    public partial class WaveAnalysisPage : UserControl
    {
        private readonly System.Data.DataTable elementsRows = new();
        private WaveAnalysisResult? _result;
        private bool _busy;
        private readonly CancellationTokenSource _lifetime = new();
        private string _metadata = "{}";

        private static readonly int[] BuiltInSpectrumCodes = { 1, 6, 4, 9, 0, 0, 0, 0 };
        private static readonly int[] LegacySpectrumCodes = { 1, 2, 4, 6, 3, 7, 8, 9 };

        public WaveAnalysisPage()
        {
            InitializeComponent();
            InitializeTables();
            // 仅运行时监听参数变化，参数改变后清除旧分析结果。
            if (System.ComponentModel.LicenseManager.UsageMode == System.ComponentModel.LicenseUsageMode.Designtime) return;
            Disposed += DisposeLifetime;
            inputPath.TextChanged += (_, _) => ClearResult();
            AntdUI.InputNumber[] number_inputs =
            {
                channelInput, rateInput, heightInput, periodInput,
                gammaInput, passesInput, pointsInput, depthInput
            };
            foreach (AntdUI.InputNumber number in number_inputs)
            {
                number.ValueChanged += (_, _) => ClearResult();
            }

            AntdUI.Select[] selectors =
            {
                unitInput, spectrumInput, methodInput
            };
            foreach (AntdUI.Select selector in selectors)
            {
                selector.SelectedIndexChanged += (_, _) => ClearResult();
            }
        }

        private void ExportSpectrumButton_Click(object? sender, EventArgs e) =>
            Export(statistics: false);

        private void ExportElementsButton_Click(object? sender, EventArgs e) =>
            Export(statistics: true);

        private void InitializeTables()
        {
            TableColumns.Initialize(elements, elementsRows, false,
                "要素", "值");
        }

        private void BrowseButton_Click(object? sender, EventArgs e)
        {
            using var dialog = new OpenFileDialog { Filter = "采集文件 (*.csv;*.txt;*.dat)|*.csv;*.txt;*.dat" };
            if (dialog.ShowDialog(this) == DialogResult.OK) inputPath.Text = dialog.FileName;
        }

        private async void AnalyzeButton_Click(object? sender, EventArgs e)
        {
            if (_busy)
            {
                return;
            }

            ClearResult();
            _busy = true;
            analyzeButton.Enabled = false;
            options.Enabled = false;
            exportSpectrumButton.Enabled = exportElementsButton.Enabled = false;
            try
            {
                string path = inputPath.Text.Trim();
                int channel = (int)channelInput.Value;
                bool input_is_millimetres = unitInput.SelectedIndex == 0;
                double theoretical_height = (double)heightInput.Value;
                double theoretical_period = (double)periodInput.Value;
                double gamma = (double)gammaInput.Value;
                int smooth_passes = (int)passesInput.Value;
                int smooth_points = (int)pointsInput.Value;
                int spectrum_index = spectrumInput.SelectedIndex;
                int built_in_spectrum = BuiltInSpectrumCodes[spectrum_index];
                double sample_rate = (double)rateInput.Value;
                double water_depth = (double)depthInput.Value;
                bool use_legacy_analysis = methodInput.SelectedIndex == 1;
                var metadata = System.Text.Json.JsonSerializer.Serialize(new
                {
                    Source = path,
                    Channel = channel,
                    LegacyUnit = unitInput.Text,
                    CsvSampleRate = sample_rate,
                    Height = theoretical_height,
                    Period = theoretical_period,
                    Depth = water_depth,
                    Gamma = gamma,
                    Spectrum = spectrumInput.Text,
                    Passes = smooth_passes,
                    Points = smooth_points,
                    Method = use_legacy_analysis ? "Legacy-WaveTJU-6m-11" : "MeanRemoved-Hann-OneSidedFFT-UpCrossing"
                });
                if (!use_legacy_analysis && built_in_spectrum == 0)
                {
                    throw new InvalidOperationException(
                        "内置分析支持JONSWAP、P-M、B谱、ITTC；其他谱请选择旧分析程序，并提供对应EXE。");
                }

                status.Text = "正在读取和计算……";
                WaveSeries series = await Task.Run(() =>
                    WaveSeriesFile.Read(path, channel, input_is_millimetres, sample_rate));

                WaveAnalysisResult result;
                if (use_legacy_analysis)
                {
                    result = await LegacyWaveAnalysis.AnalyzeAsync(
                        series, theoretical_height, theoretical_period,
                        water_depth, gamma, LegacySpectrumCodes[spectrum_index],
                        smooth_passes, smooth_points, _lifetime.Token);
                }
                else
                {
                    result = await Task.Run(() =>
                        WaveAnalysisService.Analyze(
                            series, theoretical_height, theoretical_period,
                            gamma, built_in_spectrum,
                            smooth_passes, smooth_points));
                }
                if (IsDisposed) return;
                _result = result;
                var information = System.Text.Json.Nodes.JsonNode.Parse(metadata)!.AsObject();
                information["SampleIntervalSeconds"] = series.Interval;
                information["UsedSamples"] = result.UsedSamples;
                information["WaveCount"] = result.WaveCount;
                _metadata = information.ToJsonString();
                ShowAnalysisResult(result, use_legacy_analysis, channel, path);
            }
            catch (Exception ex)
            {
                if (!IsDisposed) status.Text = "分析失败：" + ex.Message;
                OperationJournal.Record("波浪分析", ex.Message);
            }
            finally
            {
                _busy = false;
                if (!IsDisposed)
                {
                    analyzeButton.Enabled = true;
                    options.Enabled = true;
                }
            }
        }

        // 分析完成后统一更新表格、曲线和结果提示；只展示已有计算结果。
        private void ShowAnalysisResult(WaveAnalysisResult result, bool legacy, int channel, string path)
        {
            foreach (var item in result.Statistics)
                elementsRows.Rows.Add(item.Key, double.IsFinite(item.Value) ? item.Value.ToString("0.######") : "无完整波");
            elements.Refresh();
            plot.SetSeries(result.Frequencies, result.Theoretical, result.Measured);
            plot.VerticalCaption = legacy ? "S(f)（旧文件单位）" : "S(f) (m²·s)";
            status.Text = legacy ? "旧程序结果已读取；波高保留旧程序单位，须用实测样例确认。"
                : $"CH{channel}：使用前 {result.UsedSamples:N0} 点，{result.WaveCount} 个完整上跨零波；去均值、Hann窗、单边FFT谱。理论谱为深水模型，水深只记录，未做浅水修正；旧EXE等价性待验收。";
            OperationJournal.Record("波浪分析", path + "；" + status.Text);
            exportSpectrumButton.Enabled = exportElementsButton.Enabled = true;
        }

        private void Export(bool statistics)
        {
            if (_result is null) return;
            using var dialog = new SaveFileDialog
            {
                Filter = "分析文件 (*.dat)|*.dat|CSV文件 (*.csv)|*.csv",
                DefaultExt = "dat",
                AddExtension = true,
                FileName = statistics ? "WaveParameters.dat" : "Spectra.dat"
            };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            var temporary = dialog.FileName + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                if (!string.IsNullOrWhiteSpace(inputPath.Text) && string.Equals(Path.GetFullPath(inputPath.Text),
                        Path.GetFullPath(dialog.FileName), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("分析输出不能覆盖原采集文件。");
                using var writer = new StreamWriter(temporary, false, new UTF8Encoding(false));
                var separator = Path.GetExtension(dialog.FileName).Equals(".csv", StringComparison.OrdinalIgnoreCase) ? "," : "\t";
                if (!statistics)
                {
                    WriteSpectrum(writer, _result, separator);
                }
                else if (separator == ",")
                {
                    writer.WriteLine("Element,Value");
                    foreach (var item in _result.Statistics)
                    {
                        writer.WriteLine(item.Key + "," + WaveSeriesFile.Format(item.Value));
                    }
                }
                else
                {
                    WriteLegacyElements(writer, _result.Statistics);
                }
                writer.Flush();
                writer.Dispose();
                File.Move(temporary, dialog.FileName, true);
                File.WriteAllText(dialog.FileName + ".json", _metadata);
                status.Text = "已导出：" + dialog.FileName;
                OperationJournal.Record("波浪分析", status.Text);
            }
            catch (Exception ex)
            {
                status.Text = "导出失败：" + ex.Message;
                OperationJournal.Record("波浪分析", status.Text);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        private static void WriteSpectrum(StreamWriter writer, WaveAnalysisResult result, string separator)
        {
            writer.WriteLine(string.Join(separator, "Frequency", "Theoretical", "Measured"));
            for (int i = 0; i < result.Frequencies.Length; i++)
            {
                string frequency = WaveSeriesFile.Format(result.Frequencies[i]);
                string theoretical = WaveSeriesFile.Format(result.Theoretical[i]);
                string measured = WaveSeriesFile.Format(result.Measured[i]);
                writer.WriteLine(string.Join(separator, frequency, theoretical, measured));
            }
        }

        private static void WriteLegacyElements(StreamWriter writer, IReadOnlyDictionary<string, double> statistics)
        {
            // 旧 DAT 按固定顺序保存六组波高和对应周期，缺少完整波时不能写出。
            string[] names = { "max", "1/100", "1/10", "1/3", "_ave", "min" };
            double[] heights = new double[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                string prefix = "H" + names[i] + " (";
                heights[i] = statistics.First(item => item.Key.StartsWith(prefix, StringComparison.Ordinal)).Value;
                if (!double.IsFinite(heights[i]))
                    throw new InvalidOperationException("没有完整波，不能导出旧格式波浪要素；可导出CSV查看频谱统计。");
            }

            bool has_legacy_unit = statistics.Keys.Any(key => key.Contains("旧单位"));
            writer.WriteLine(has_legacy_unit ? "Wave Height (legacy unit)" : "Wave Height (m)");
            foreach (double height in heights)
            {
                writer.WriteLine(WaveSeriesFile.Format(height));
            }

            writer.WriteLine("Wave Period (s)");
            foreach (string name in names)
            {
                string prefix = "TH" + name + " (";
                double period = statistics.First(item => item.Key.StartsWith(prefix, StringComparison.Ordinal)).Value;
                writer.WriteLine(WaveSeriesFile.Format(period));
            }
        }

        private void ImportResultsButton_Click(object? sender, EventArgs e)
        {
            if (_busy) return;
            using var spectrum = new OpenFileDialog { Filter = "旧频谱结果 (*.dat)|*.dat", Title = "选择旧频谱结果" };
            if (spectrum.ShowDialog(this) != DialogResult.OK) return;
            using var elementsFile = new OpenFileDialog { Filter = "旧波浪要素 (*.dat)|*.dat", Title = "选择旧波浪要素结果" };
            if (elementsFile.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                var result = LegacyWaveAnalysis.Read(spectrum.FileName, elementsFile.FileName);
                _result = result;
                _metadata = System.Text.Json.JsonSerializer.Serialize(new { Method = "ImportedLegacyResult", Spectrum = spectrum.FileName, Elements = elementsFile.FileName });
                elementsRows.Rows.Clear();
                foreach (var item in result.Statistics) elementsRows.Rows.Add(item.Key, item.Value.ToString("0.######"));
                elements.Refresh();
                plot.SetSeries(result.Frequencies, result.Theoretical, result.Measured);
                plot.VerticalCaption = "S(f)（旧文件单位）";
                exportSpectrumButton.Enabled = exportElementsButton.Enabled = true;
                status.Text = "已导入旧结果；波高保留旧程序单位，未重新计算。";
                OperationJournal.Record("波浪分析", status.Text + spectrum.FileName);
            }
            catch (Exception ex)
            {
                status.Text = "旧结果导入失败：" + ex.Message;
                OperationJournal.Record("波浪分析", status.Text);
            }
        }

        internal void OpenSession(WaveCaptureManifest manifest, int? channel)
        {
            inputPath.Text = manifest.CsvPath;
            channelInput.Value = channel ?? manifest.Channels.FirstOrDefault(1);
            rateInput.Value = Math.Clamp(manifest.SampleRateHz, 1, 1000);
            ClearResult();
        }

        // Designer 重载可能重复释放页面，先解除事件，取消和释放只执行一次。
        private void DisposeLifetime(object? sender, EventArgs e)
        {
            Disposed -= DisposeLifetime;
            _lifetime.Cancel();
            _lifetime.Dispose();
        }

        private void ClearResult()
        {
            if (_busy) return;
            _result = null;
            elementsRows.Rows.Clear();
            elements.Refresh();
            plot.SetSeries([], [], []);
            exportSpectrumButton.Enabled = exportElementsButton.Enabled = false;
        }
    }
}
