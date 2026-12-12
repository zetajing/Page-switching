namespace Page_switching.panel
{
    public partial class CustomSpectrumPage : UserControl
    {
        // Designer 重载可能重复释放页面，先解除事件，取消和释放只执行一次。
        private void DisposeLifetime(object? sender, EventArgs e)
        {
            Disposed -= DisposeLifetime;
            _lifetime.Cancel();
            _lifetime.Dispose();
        }
        private readonly CancellationTokenSource _lifetime = new();
        private bool _busy;

        public CustomSpectrumPage()
        {
            InitializeComponent();
            // 设计预览和运行时均保留原默认选项，不依赖设计器序列化。
            sideInput.SelectedIndex = 0;
            if (System.ComponentModel.LicenseManager.UsageMode == System.ComponentModel.LicenseUsageMode.Designtime) return;
            spectrumBrowse.Click += (_, _) => Browse(false);
            outputBrowse.Click += (_, _) => Browse(true);
            previewButton.Click += (_, _) => Preview();
            runButton.Click += async (_, _) => await RunAsync();
            Disposed += DisposeLifetime;
        }

        private void Browse(bool save)
        {
            using FileDialog dialog = save ? new SaveFileDialog { Filter = "造波信号 (*.csv)|*.csv", DefaultExt = "csv", AddExtension = true }
                : new OpenFileDialog { Filter = "自定义波谱 (*.dat)|*.dat|所有文件 (*.*)|*.*" };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            if (save) outputPath.Text = dialog.FileName;
            else { spectrumPath.Text = dialog.FileName; Preview(); }
        }

        private (double[] Frequency, double[] Density) ReadSpectrum()
        {
            // WP-7 从首行开始读数值。跳过文字表头会让预览成功、实际计算失败。
            var frequencies = new List<double>();
            var densities = new List<double>();
            foreach (string line in File.ReadLines(spectrumPath.Text))
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }
                string[] fields = WaveSeriesFile.Fields(line);
                if (fields.Length < 2)
                {
                    throw new InvalidDataException("输入谱每行需要频率和谱密度两列，不带文字表头。");
                }
                double frequency = WaveSeriesFile.Number(fields[0]);
                double density = WaveSeriesFile.Number(fields[1]);
                if (frequency < 0 || density < 0)
                {
                    throw new InvalidDataException("频率和谱密度应为非负数。");
                }
                if (frequencies.Count > 0 && frequency <= frequencies[frequencies.Count - 1])
                {
                    throw new InvalidDataException("频率必须严格递增。");
                }
                frequencies.Add(frequency);
                densities.Add(density);
            }
            if (frequencies.Count < 2)
            {
                throw new InvalidDataException("输入谱至少需要两个频率点。");
            }
            return (frequencies.ToArray(), densities.ToArray());
        }

        private void Preview()
        {
            try
            {
                var spectrum = ReadSpectrum();
                plot.HorizontalCaption = "Frequency (Hz)";
                plot.VerticalCaption = "S(f) (m²·s)";
                plot.FirstCaption = "输入谱";
                plot.SetSeries(spectrum.Frequency, spectrum.Density, []);
                status.Text = $"已读取 {spectrum.Frequency.Length} 个频率点。";
                OperationJournal.Record("自定义谱", spectrumPath.Text + "；" + status.Text);
            }
            catch (Exception ex) { status.Text = "波谱读取失败：" + ex.Message; OperationJournal.Record("自定义谱", status.Text); }
        }

        private async Task RunAsync()
        {
            if (_busy) return;
            _busy = true;
            options.Enabled = false;
            try
            {
                ReadSpectrum();
                var source = Path.GetFullPath(spectrumPath.Text);
                var destination = Path.GetFullPath(outputPath.Text);
                if (string.Equals(source, destination, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("输出路径不能覆盖输入谱。");
                // 旧工程非吸收模式直接使用页面周期，频谱和输出路径不能互相覆盖。
                status.Text = "正在调用 WP-7.exe……";
                await WaveformGeneratorService.GenerateCustomSpectrumAsync(
                    (double)depthInput.Value, (double)stepInput.Value, (int)countInput.Value,
                    (double)angleInput.Value, (double)frequencyInput.Value, (double)periodInput.Value,
                    (int)seedInput.Value, sideInput.SelectedIndex + 1, source, destination,
                    _lifetime.Token);
                if (IsDisposed) return;
                var result = LegacyWaveSignal.Read(destination);
                plot.HorizontalCaption = "Time (s)";
                plot.VerticalCaption = "造波板位移(mm)";
                plot.FirstCaption = "生成信号";
                double[] times = new double[result.Displacement.Length];
                for (int i = 0; i < times.Length; i++)
                {
                    times[i] = i * result.Interval;
                }
                plot.SetSeries(times, result.Displacement, []);
                status.Text = $"生成完成：{result.Displacement.Length:N0}点；{destination}";
                OperationJournal.Record("自定义谱", status.Text);
            }
            catch (Exception ex) { if (!IsDisposed) status.Text = "生成失败：" + ex.Message; OperationJournal.Record("自定义谱", ex.Message); }
            finally { _busy = false; if (!IsDisposed) options.Enabled = true; }
        }
    }
}
